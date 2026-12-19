using System.Collections.Concurrent;
using Dj1.Engine.Mixing;
using NAudio.Wave;
using SoundTouch;

namespace Dj1.Engine.Decks;

/// <summary>
/// デッキ 1 台（詳細設計書 3.2）。曲の読み込み・再生／一時停止・CUE・位置の移動・テンポ・キー固定・ループを受け持ち、
/// 音（48kHz・ステレオ・浮動小数）を <see cref="Read"/> で出す。止まっている・曲が無いときは無音を返し続ける。
/// <para>
/// 画面からの操作は命令キュー（ロックなし）に積み、音声スレッドが次の <see cref="Read"/> の頭で反映する。
/// 状態・再生位置は音声スレッドが書き、画面はそれを読むだけにする。
/// テンポ・キー固定・ジョグの揺らしは値を直接書き、音声スレッドが毎回読む。
/// </para>
/// </summary>
public sealed class DeckPlayer : ISampleProvider
{
    /// <summary>テンポの幅として選べる値（±%）</summary>
    public static readonly IReadOnlyList<int> TempoRanges = [6, 10, 16, 50];

    /// <summary>ジョグでテンポを一時的に揺らせる幅（±%）</summary>
    public const double MaxBendPercent = 20;

    /// <summary>SYNC が拍の位置を寄せるために速さを揺らせる幅（±%）</summary>
    public const double MaxSyncBendPercent = 10;

    /// <summary>ループの最短の長さ（秒）</summary>
    public const double MinLoopSeconds = 0.01;

    /// <summary>再生を始めた・飛んだ直後に音を少しずつ大きくするフレーム数（5ms。プツッという音を防ぐ）</summary>
    internal const int RampFrames = 240;

    /// <summary>キー固定のときに時間伸縮へ一度に渡すフレーム数</summary>
    internal const int FeedFrames = 1024;

    private const int Ch = TrackAudio.Channels;

    private readonly ITrackDecoder _decoder;
    private readonly ConcurrentQueue<Command> _commands = new();
    private readonly SoundTouchProcessor _stretch = new() { Channels = Ch, SampleRate = TrackAudio.SampleRate };
    private readonly float[] _feed = new float[FeedFrames * Ch];
    private readonly object _loadLock = new();
    private CancellationTokenSource? _loadCts;

    // 画面のスレッドが書き、音声スレッドが読む
    private double _tempoPercent;
    private double _bendPercent;
    private double _syncBendPercent;
    private volatile int _tempoRange = 10;
    private volatile bool _keyLock = true;
    private volatile int _keyShift;
    private volatile bool _loading;

    // 音声スレッドが書き、画面のスレッドが読む
    private volatile DeckState _state = DeckState.Empty;
    private volatile TrackAudio? _track;
    private double _positionFrames;
    private double _cueFrames;
    private double _loopInFrames;
    private double _loopOutFrames;
    private volatile bool _looping;

    // 音声スレッドだけが使う
    private double _readFrames;
    private bool _stretchActive;
    private bool _flushed;
    private int _rampPos = RampFrames;

    // ループで頭へ戻った直後のつなぎ目（音声スレッドだけが使う）。戻った先からこのフレーム数の間、戻る前の続きと混ぜる
    private bool _loopSeam;

    // キー固定オンで、渡す位置がループの頭へ戻ったことがあるか（聞こえている位置の折り返しに使う）
    private bool _feedWrapped;

    // パートごとの音量（F-22）。目標は画面のスレッドが書き、今の値は音声スレッドが 1 フレームごとに目標へ近づける（プツッという音を防ぐ）
    private readonly float[] _stemTarget = [1f, 1f, 1f, 1f];
    private readonly float[] _stemNow = [1f, 1f, 1f, 1f];

    /// <summary>作成する。</summary>
    /// <param name="number">デッキ番号（1〜4）</param>
    /// <param name="decoder">曲の読み込み</param>
    public DeckPlayer(int number, ITrackDecoder decoder)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 4);
        Number = number;
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
    }

    private enum CommandKind
    {
        Load,
        Eject,
        PlayPause,
        CueDown,
        CueUp,
        Seek,
        Nudge,
        SetLoop,
        ExitLoop,
    }

    /// <summary>デッキ番号（1〜4）</summary>
    public int Number { get; }

    /// <inheritdoc />
    public WaveFormat WaveFormat => DjEngine.MixFormat;

    /// <summary>今の状態（読み込み中は <see cref="DeckState.Loading"/>）</summary>
    public DeckState State => _loading ? DeckState.Loading : _state;

    /// <summary>載っている曲（無ければ null）</summary>
    public TrackAudio? Track => _track;

    /// <summary>曲の長さ（秒。曲が無ければ 0）</summary>
    public double DurationSeconds => _track?.DurationSeconds ?? 0;

    /// <summary>今聞こえている位置（秒）</summary>
    public double PositionSeconds => Volatile.Read(ref _positionFrames) / TrackAudio.SampleRate;

    /// <summary>CUE 点（秒）</summary>
    public double CuePointSeconds => Volatile.Read(ref _cueFrames) / TrackAudio.SampleRate;

    /// <summary>テンポの幅（±%。6・10・16・50 のどれか）。狭めたときは今のテンポも幅に収める。</summary>
    public int TempoRange
    {
        get => _tempoRange;
        set
        {
            if (!TempoRanges.Contains(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "テンポの幅は 6・10・16・50 のどれかです。");
            }

            _tempoRange = value;
            TempoPercent = TempoPercent;
        }
    }

    /// <summary>テンポ（%、0 で元の速さ）。幅の外は幅に収める。</summary>
    public double TempoPercent
    {
        get => Volatile.Read(ref _tempoPercent);
        set => Volatile.Write(ref _tempoPercent, Math.Clamp(value, -_tempoRange, _tempoRange));
    }

    /// <summary>ジョグでの一時的な揺らし（%、±<see cref="MaxBendPercent"/>）。ジョグを離したら 0 に戻す。</summary>
    public double BendPercent
    {
        get => Volatile.Read(ref _bendPercent);
        set => Volatile.Write(ref _bendPercent, Math.Clamp(value, -MaxBendPercent, MaxBendPercent));
    }

    /// <summary>
    /// SYNC が拍の位置を寄せるための一時的な揺らし（%、±<see cref="MaxSyncBendPercent"/>）。
    /// 画面の SYNC が毎回のずれから決めて書き、ずれが無くなれば 0 にする。
    /// </summary>
    public double SyncBendPercent
    {
        get => Volatile.Read(ref _syncBendPercent);
        set => Volatile.Write(ref _syncBendPercent, Math.Clamp(value, -MaxSyncBendPercent, MaxSyncBendPercent));
    }

    /// <summary>ループ中か（ループの範囲が決まっていて、範囲の終わりで頭へ戻る）</summary>
    public bool IsLooping => _looping;

    /// <summary>ループの始め（秒。ループ中でなければ意味を持たない）</summary>
    public double LoopInSeconds => Volatile.Read(ref _loopInFrames) / TrackAudio.SampleRate;

    /// <summary>ループの終わり（秒。ループ中でなければ意味を持たない）</summary>
    public double LoopOutSeconds => Volatile.Read(ref _loopOutFrames) / TrackAudio.SampleRate;

    /// <summary>移調できる幅（±半音）</summary>
    public const int MaxKeyShift = 12;

    /// <summary>
    /// 移調（半音、±<see cref="MaxKeyShift"/>。F-21）。0 でなければ時間伸縮を通して音程だけ変える
    /// （キー固定オフなら速さで変わる音程にさらに足す）。
    /// </summary>
    public int KeyShift
    {
        get => _keyShift;
        set => _keyShift = Math.Clamp(value, -MaxKeyShift, MaxKeyShift);
    }

    /// <summary>キー固定（オンならテンポを変えても音程を保つ）</summary>
    public bool KeyLock
    {
        get => _keyLock;
        set => _keyLock = value;
    }

    /// <summary>今の速さの倍率（1 が元の速さ）</summary>
    public double Rate => Math.Max(0.1, 1 + ((TempoPercent + BendPercent + SyncBendPercent) / 100.0));

    /// <summary>
    /// 曲を読み込む（裏の作業で全体を展開し、終わったら載せ替える。CUE 点は曲の頭）。
    /// 再生中（CUE で鳴らしている間を含む）は読み込まない。読み込み中にもう一度呼ぶと前の読み込みは取りやめる。
    /// </summary>
    /// <param name="path">ファイル</param>
    public Task<LoadOutcome> LoadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return StartLoad(token => _decoder.Decode(path, token));
    }

    private static void CheckPart(int part)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(part);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(part, StemAudio.PartCount);
    }

    private Task<LoadOutcome> StartLoad(Func<CancellationToken, TrackAudio> decode)
    {
        if (IsSounding(_state))
        {
            return Task.FromResult(new LoadOutcome(LoadStatus.Busy));
        }

        CancellationTokenSource cts;
        lock (_loadLock)
        {
            _loadCts?.Cancel();
            _loadCts = cts = new CancellationTokenSource();
            _loading = true;
        }

        return Task.Run(() => LoadCore(decode, cts));
    }

    /// <summary>
    /// パートのファイルを読み込んで、パートで鳴らす曲として載せる（F-22）。決まりは <see cref="LoadAsync"/> と同じ。
    /// </summary>
    /// <param name="parts">パートごとのファイル（ボーカル・ドラム・ベース・その他の 4 個。無いパートは null か空）</param>
    public Task<LoadOutcome> LoadStemsAsync(IReadOnlyList<IReadOnlyList<string>?> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return StartLoad(token => _decoder.DecodeStems(parts, token));
    }

    /// <summary>載っている曲をパートで鳴らしているか</summary>
    public bool HasStems => _track?.HasStems ?? false;

    /// <summary>パートの音量（0〜1）。</summary>
    /// <param name="part">パートの番号（0=ボーカル、1=ドラム、2=ベース、3=その他）</param>
    public float GetStemLevel(int part)
    {
        CheckPart(part);
        return Volatile.Read(ref _stemTarget[part]);
    }

    /// <summary>
    /// パートの音量を決める（0〜1 に収める。0 でミュート）。音は 5ms かけて変わる。次の曲にも引き継ぐ。
    /// </summary>
    /// <param name="part">パートの番号（0=ボーカル、1=ドラム、2=ベース、3=その他）</param>
    /// <param name="level">音量</param>
    public void SetStemLevel(int part, float level)
    {
        CheckPart(part);
        Volatile.Write(ref _stemTarget[part], float.IsNaN(level) ? 1f : Math.Clamp(level, 0f, 1f));
    }

    /// <summary>曲を下ろす（再生中は何もしない）。</summary>
    /// <returns>下ろしたか</returns>
    public bool Eject()
    {
        if (IsSounding(_state))
        {
            return false;
        }

        _commands.Enqueue(new Command(CommandKind.Eject));
        return true;
    }

    /// <summary>再生／一時停止を切り替える（CUE で鳴らしている間に押すとそのまま再生を続ける）。</summary>
    public void PlayPause() => _commands.Enqueue(new Command(CommandKind.PlayPause));

    /// <summary>
    /// CUE を押した。停止中ならその位置を CUE 点にして、押している間だけ鳴らす。再生中なら CUE 点へ戻って止まる。
    /// </summary>
    public void CueDown() => _commands.Enqueue(new Command(CommandKind.CueDown));

    /// <summary>CUE を離した。押している間だけ鳴らしていたなら CUE 点へ戻って止まる。</summary>
    public void CueUp() => _commands.Enqueue(new Command(CommandKind.CueUp));

    /// <summary>指定の位置へ移動する（全体波形のクリック）。曲の範囲に収める。</summary>
    /// <param name="seconds">位置（秒）</param>
    public void Seek(double seconds) => _commands.Enqueue(new Command(CommandKind.Seek, seconds));

    /// <summary>今の位置から前後に動かす（停止中のジョグ）。曲の範囲に収める。</summary>
    /// <param name="deltaSeconds">動かす量（秒、負で戻る）</param>
    public void Nudge(double deltaSeconds) => _commands.Enqueue(new Command(CommandKind.Nudge, deltaSeconds));

    /// <summary>
    /// ループを決めて始める（曲の範囲に収める。短すぎる・曲が無いときは何もしない）。
    /// 今の位置が終わりを過ぎていれば、ループの長さで折り返した位置へ移る（OUT を押した・ループを半分にした）。
    /// 始めより前なら、そこまで進んだところからループする。
    /// </summary>
    /// <param name="inSeconds">始め（秒）</param>
    /// <param name="outSeconds">終わり（秒）</param>
    public void SetLoop(double inSeconds, double outSeconds) =>
        _commands.Enqueue(new Command(CommandKind.SetLoop, inSeconds, null, outSeconds));

    /// <summary>ループをやめる（位置はそのまま続ける）。</summary>
    public void ExitLoop() => _commands.Enqueue(new Command(CommandKind.ExitLoop));

    /// <summary>音を出す（音声スレッドから呼ばれる。いつも要求どおりの数を返す）。</summary>
    /// <param name="buffer">書き込む先</param>
    public int Read(Span<float> buffer)
    {
        while (_commands.TryDequeue(out var command))
        {
            Apply(command);
        }

        var track = _track;
        if (track is null || !IsSounding(_state))
        {
            buffer.Clear();
            return buffer.Length;
        }

        int frames = buffer.Length / Ch;
        bool stretch = _keyLock || _keyShift != 0;
        int written = stretch ? ReadStretched(track, buffer, frames) : ReadVarispeed(track, buffer, frames);
        buffer[(written * Ch)..].Clear();
        ApplyRamp(buffer, written);
        if (written < frames)
        {
            // 曲の終わり。再生中なら終わりで止まる（自動で次は無し）。CUE で鳴らしている間は離すまで無音で待つ
            Volatile.Write(ref _positionFrames, track.FrameCount);
            _readFrames = track.FrameCount;
            if (_state == DeckState.Playing)
            {
                _state = DeckState.Paused;
            }
        }

        return buffer.Length;
    }

    /// <summary>鳴らしている状態か</summary>
    internal static bool IsSounding(DeckState state) => state is DeckState.Playing or DeckState.CuePreview;

    /// <summary>4 点のエルミート補間（キー固定オフで速さを変えるときの間の値）。</summary>
    internal static float Hermite(float xm1, float x0, float x1, float x2, float t)
    {
        float c1 = 0.5f * (x1 - xm1);
        float c2 = xm1 - (2.5f * x0) + (2f * x1) - (0.5f * x2);
        float c3 = (0.5f * (x2 - xm1)) + (1.5f * (x0 - x1));
        return (((((c3 * t) + c2) * t) + c1) * t) + x0;
    }

    private LoadOutcome LoadCore(Func<CancellationToken, TrackAudio> decode, CancellationTokenSource cts)
    {
        try
        {
            var audio = decode(cts.Token);
            lock (_loadLock)
            {
                if (cts.IsCancellationRequested)
                {
                    return new LoadOutcome(LoadStatus.Canceled);
                }

                // 読み込み中の印は、音声スレッドが曲を載せ替えたときに外す
                _commands.Enqueue(new Command(CommandKind.Load, 0, audio));
                return new LoadOutcome(LoadStatus.Loaded);
            }
        }
        catch (OperationCanceledException)
        {
            return new LoadOutcome(LoadStatus.Canceled);
        }
        catch (Exception ex)
        {
            lock (_loadLock)
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loading = false;
                }
            }

            return new LoadOutcome(LoadStatus.Failed, ex is TrackLoadException ? ex.Message : $"読み込めない形式です（{ex.Message}）");
        }
    }

    private void Apply(Command command)
    {
        var track = _track;
        switch (command.Kind)
        {
            case CommandKind.Load:
                _track = command.Track;
                for (int p = 0; p < StemAudio.PartCount; p++)
                {
                    // 載せた曲は今の音量から鳴らす（前の曲の途中の値から近づけない）
                    _stemNow[p] = Volatile.Read(ref _stemTarget[p]);
                }

                _looping = false;
                _state = DeckState.Paused;
                SetCue(0);
                JumpTo(0);
                _loading = false;
                break;
            case CommandKind.Eject:
                _track = null;
                _looping = false;
                _state = DeckState.Empty;
                SetCue(0);
                JumpTo(0);
                break;
            case CommandKind.PlayPause when track is not null:
                if (_state == DeckState.Playing)
                {
                    _state = DeckState.Paused;
                }
                else
                {
                    // 停止中なら再生を始める。CUE で鳴らしている間ならそのまま続ける
                    if (_state == DeckState.Paused)
                    {
                        StartRamp();
                    }

                    _state = DeckState.Playing;
                }

                break;
            case CommandKind.CueDown when track is not null:
                if (_state == DeckState.Paused)
                {
                    SetCue(Volatile.Read(ref _positionFrames));
                    _state = DeckState.CuePreview;
                    JumpTo(_cueFrames);
                }
                else if (_state == DeckState.Playing)
                {
                    _state = DeckState.Paused;
                    JumpOutside(_cueFrames);
                }

                break;
            case CommandKind.CueUp when _state == DeckState.CuePreview:
                _state = DeckState.Paused;
                JumpOutside(_cueFrames);
                break;
            case CommandKind.Seek when track is not null:
                JumpOutside(Math.Clamp(command.Value * TrackAudio.SampleRate, 0, track.FrameCount));
                break;
            case CommandKind.SetLoop when track is not null:
                ApplyLoop(track, command.Value, command.Value2);
                break;
            case CommandKind.ExitLoop:
                _looping = false;
                _feedWrapped = false;
                break;
            default:
                // 停止中のジョグ。曲が無いときの操作、CUE を押していないときに離した、などは何もしない
                if (command.Kind == CommandKind.Nudge && track is not null)
                {
                    JumpOutside(Math.Clamp(Volatile.Read(ref _positionFrames) + (command.Value * TrackAudio.SampleRate), 0, track.FrameCount));
                }

                break;
        }
    }

    private void SetCue(double frames) => Volatile.Write(ref _cueFrames, frames);

    /// <summary>ループを決める。今の位置が終わりを過ぎていれば折り返す。</summary>
    private void ApplyLoop(TrackAudio track, double inSeconds, double outSeconds)
    {
        double inFrames = Math.Clamp(inSeconds * TrackAudio.SampleRate, 0, track.FrameCount);
        double outFrames = Math.Clamp(outSeconds * TrackAudio.SampleRate, 0, track.FrameCount);
        double length = outFrames - inFrames;
        if (!(length >= MinLoopSeconds * TrackAudio.SampleRate))
        {
            // 短すぎる・逆向き（NaN を含む）は受け付けない
            return;
        }

        Volatile.Write(ref _loopInFrames, inFrames);
        Volatile.Write(ref _loopOutFrames, outFrames);
        _looping = true;
        double pos = Volatile.Read(ref _positionFrames);
        if (pos >= outFrames)
        {
            JumpTo(inFrames + ((pos - inFrames) % length));
        }
    }

    /// <summary>位置を飛ばす。ループの範囲の外へ飛んだらループをやめる。</summary>
    private void JumpOutside(double frames)
    {
        if (_looping && (frames < Volatile.Read(ref _loopInFrames) || frames >= Volatile.Read(ref _loopOutFrames)))
        {
            _looping = false;
        }

        JumpTo(frames);
    }

    private void JumpTo(double frames)
    {
        _readFrames = frames;
        Volatile.Write(ref _positionFrames, frames);
        _stretch.Clear();
        _flushed = false;
        _loopSeam = false;
        _feedWrapped = false;
        StartRamp();
    }

    private void StartRamp() => _rampPos = 0;

    private void ApplyRamp(Span<float> buffer, int frames)
    {
        for (int i = 0; i < frames && _rampPos < RampFrames; i++, _rampPos++)
        {
            float gain = (float)_rampPos / RampFrames;
            buffer[i * Ch] *= gain;
            buffer[(i * Ch) + 1] *= gain;
        }
    }

    /// <summary>キー固定オフ: 読む間隔を変えて、速さと音程を一緒に変える。</summary>
    private int ReadVarispeed(TrackAudio track, Span<float> buffer, int frames)
    {
        if (_stretchActive)
        {
            // キー固定から切り替えた。聞こえていた位置から続ける
            _stretchActive = false;
            _readFrames = Volatile.Read(ref _positionFrames);
            _stretch.Clear();
        }

        double rate = Rate;
        double pos = _readFrames;
        int last = track.FrameCount - 1;
        bool looping = _looping;
        double loopIn = Volatile.Read(ref _loopInFrames);
        double loopOut = Volatile.Read(ref _loopOutFrames);
        double loopLength = loopOut - loopIn;
        int n = 0;
        for (; n < frames; n++)
        {
            if (looping && pos >= loopOut)
            {
                // ループの終わりを越えた。越えた分を残して頭へ戻り、つなぎ目を混ぜ始める
                pos = loopIn + PositiveModulo(pos - loopIn, loopLength);
                _loopSeam = true;
            }

            if (pos > last)
            {
                break;
            }

            if (track.HasStems)
            {
                AdvanceStemGains();
            }

            float seam = SeamWeight(looping, pos, loopIn);
            for (int c = 0; c < Ch; c++)
            {
                float v = SampleAt(track, pos, c);
                if (seam < 1f)
                {
                    // 戻る前の続き（ループの終わりから先）から、戻った先へ少しずつ移す
                    v = (v * seam) + (SampleAt(track, pos + loopLength, c) * (1f - seam));
                }

                buffer[(n * Ch) + c] = v;
            }

            pos += rate;
        }

        _readFrames = pos;
        Volatile.Write(ref _positionFrames, Math.Min(pos, track.FrameCount));
        return n;
    }

    /// <summary>0 以上 length 未満に折り返す余り。</summary>
    internal static double PositiveModulo(double value, double length)
    {
        double r = value % length;
        return r < 0 ? r + length : r;
    }

    /// <summary>位置 pos（フレーム、小数あり）の音を補間で読む。曲の外は端の値。パートで鳴らす曲は今のパートの音量で足す。</summary>
    private float SampleAt(TrackAudio track, double pos, int c)
    {
        int last = track.FrameCount - 1;
        pos = Math.Min(pos, last);
        int i = (int)pos;
        float t = (float)(pos - i);
        int im1 = Math.Max(i - 1, 0);
        int i1 = Math.Min(i + 1, last);
        int i2 = Math.Min(i + 2, last);
        return Hermite(track.Sample(im1, c, _stemNow), track.Sample(i, c, _stemNow), track.Sample(i1, c, _stemNow), track.Sample(i2, c, _stemNow), t);
    }

    /// <summary>パートの今の音量を、目標へ 1 フレーム分（<see cref="RampFrames"/> で 0 から 1 まで動く速さ）近づける。</summary>
    private void AdvanceStemGains()
    {
        const float step = 1f / RampFrames;
        for (int p = 0; p < StemAudio.PartCount; p++)
        {
            float target = Volatile.Read(ref _stemTarget[p]);
            _stemNow[p] += Math.Clamp(target - _stemNow[p], -step, step);
        }
    }

    /// <summary>
    /// ループのつなぎ目の混ぜ具合（1 で戻った先の音だけ）。頭へ戻った直後の <see cref="RampFrames"/> の間は 0 から 1 へ上げる。
    /// それを過ぎたら、またはループをやめたら、つなぎ目を終える。
    /// </summary>
    private float SeamWeight(bool looping, double pos, double loopIn)
    {
        if (!_loopSeam)
        {
            return 1f;
        }

        double into = pos - loopIn;
        if (!looping || into >= RampFrames)
        {
            _loopSeam = false;
            return 1f;
        }

        return (float)(Math.Max(into, 0) / RampFrames);
    }

    /// <summary>キー固定オン: SoundTouch の時間伸縮で、音程を保ったまま速さだけ変える。</summary>
    private int ReadStretched(TrackAudio track, Span<float> buffer, int frames)
    {
        double rate = Rate;
        if (!_stretchActive)
        {
            // キー固定オフから切り替えた（または再生の始め）。聞こえていた位置から時間伸縮を始める
            _stretchActive = true;
            _readFrames = Volatile.Read(ref _positionFrames);
            _stretch.Clear();
            _flushed = false;
        }

        _stretch.Tempo = rate;

        // キー固定オフで移調しているときは、速さで変わる分の音程も足す（読む間隔を変えたときと同じ音程）
        _stretch.PitchSemiTones = _keyShift + (_keyLock ? 0 : 12 * Math.Log2(rate));
        int done = 0;
        while (done < frames)
        {
            var dest = buffer.Slice(done * Ch, (frames - done) * Ch);
            int got = _stretch.ReceiveSamples(dest, frames - done);
            done += got;
            if (done >= frames)
            {
                break;
            }

            int count = FeedLoop(track);
            if (count > 0)
            {
                _stretch.PutSamples(_feed, count);
            }
            else if (!_flushed)
            {
                // 曲の終わり。時間伸縮の中に残った音を出し切る
                _stretch.Flush();
                _flushed = true;
            }
            else
            {
                break;
            }
        }

        // 聞こえている位置 = 渡した位置 − まだ処理していない分 − 出す前の分（出力 1 フレームは入力 rate フレーム分）
        double heard = _readFrames - _stretch.UnprocessedSampleCount - (_stretch.AvailableSamples * rate);
        double loopIn = Volatile.Read(ref _loopInFrames);
        double loopOut = Volatile.Read(ref _loopOutFrames);
        if (_looping && (_feedWrapped || heard >= loopOut))
        {
            // 渡す位置は頭へ戻ったが、聞こえているのはまだ戻る前の終わりのあたり（または時間伸縮に残った分が終わりを越えている）。
            // ループの範囲へ折り返す
            heard = loopIn + PositiveModulo(heard - loopIn, loopOut - loopIn);
        }

        Volatile.Write(ref _positionFrames, Math.Clamp(heard, 0, track.FrameCount));
        return done;
    }

    /// <summary>
    /// 時間伸縮へ渡す分を <see cref="_feed"/> に入れて、そのフレーム数を返す（曲の終わりなら 0）。
    /// ループ中は終わりの手前で区切り、終わりに来たら頭へ戻ってつなぎ目を混ぜる。
    /// </summary>
    private int FeedLoop(TrackAudio track)
    {
        bool looping = _looping;
        double loopIn = Volatile.Read(ref _loopInFrames);
        int loopEnd = (int)Volatile.Read(ref _loopOutFrames);
        if (looping && _readFrames >= loopEnd)
        {
            // 渡す位置がループの終わりに来た（ループを決めた・縮めたときに既に越えていた分も折り返す）
            _readFrames = loopIn + PositiveModulo(_readFrames - loopEnd, loopEnd - loopIn);
            _loopSeam = true;
            _feedWrapped = true;
        }

        int start = (int)_readFrames;
        int end = looping ? loopEnd : track.FrameCount;
        int count = Math.Min(FeedFrames, end - start);
        if (count <= 0)
        {
            return 0;
        }

        if (track.HasStems)
        {
            for (int f = 0; f < count; f++)
            {
                AdvanceStemGains();
                for (int c = 0; c < Ch; c++)
                {
                    _feed[(f * Ch) + c] = track.Sample(start + f, c, _stemNow);
                }
            }
        }
        else
        {
            Array.Copy(track.Samples, start * Ch, _feed, 0, count * Ch);
        }

        if (_loopSeam)
        {
            int length = loopEnd - (int)loopIn;
            for (int f = 0; f < count; f++)
            {
                float seam = SeamWeight(looping, start + f, loopIn);
                if (seam >= 1f)
                {
                    break;
                }

                int other = start + f + length;
                for (int c = 0; c < Ch; c++)
                {
                    float tail = other < track.FrameCount ? track.Sample(other, c, _stemNow) : 0f;
                    _feed[(f * Ch) + c] = (_feed[(f * Ch) + c] * seam) + (tail * (1f - seam));
                }
            }
        }

        _readFrames = start + count;
        return count;
    }

    private readonly record struct Command(CommandKind Kind, double Value = 0, TrackAudio? Track = null, double Value2 = 0);
}
