using System.Collections.Concurrent;
using Dj1.Engine.Mixing;
using NAudio.Wave;
using SoundTouch;

namespace Dj1.Engine.Decks;

/// <summary>
/// デッキ 1 台（詳細設計書 3.2）。曲の読み込み・再生／一時停止・CUE・位置の移動・テンポ・キー固定を受け持ち、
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
    private volatile int _tempoRange = 10;
    private volatile bool _keyLock = true;
    private volatile bool _loading;

    // 音声スレッドが書き、画面のスレッドが読む
    private volatile DeckState _state = DeckState.Empty;
    private volatile TrackAudio? _track;
    private double _positionFrames;
    private double _cueFrames;

    // 音声スレッドだけが使う
    private double _readFrames;
    private bool _stretchActive;
    private bool _flushed;
    private int _rampPos = RampFrames;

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

    /// <summary>キー固定（オンならテンポを変えても音程を保つ）</summary>
    public bool KeyLock
    {
        get => _keyLock;
        set => _keyLock = value;
    }

    /// <summary>今の速さの倍率（1 が元の速さ）</summary>
    public double Rate => Math.Max(0.1, 1 + ((TempoPercent + BendPercent) / 100.0));

    /// <summary>
    /// 曲を読み込む（裏の作業で全体を展開し、終わったら載せ替える。CUE 点は曲の頭）。
    /// 再生中（CUE で鳴らしている間を含む）は読み込まない。読み込み中にもう一度呼ぶと前の読み込みは取りやめる。
    /// </summary>
    /// <param name="path">ファイル</param>
    public Task<LoadOutcome> LoadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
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

        return Task.Run(() => LoadCore(path, cts));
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
        int written = _keyLock ? ReadStretched(track, buffer, frames) : ReadVarispeed(track, buffer, frames);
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

    private LoadOutcome LoadCore(string path, CancellationTokenSource cts)
    {
        try
        {
            var audio = _decoder.Decode(path, cts.Token);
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
                _state = DeckState.Paused;
                SetCue(0);
                JumpTo(0);
                _loading = false;
                break;
            case CommandKind.Eject:
                _track = null;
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
                    JumpTo(_cueFrames);
                }

                break;
            case CommandKind.CueUp when _state == DeckState.CuePreview:
                _state = DeckState.Paused;
                JumpTo(_cueFrames);
                break;
            case CommandKind.Seek when track is not null:
                JumpTo(Math.Clamp(command.Value * TrackAudio.SampleRate, 0, track.FrameCount));
                break;
            default:
                // 停止中のジョグ。曲が無いときの操作、CUE を押していないときに離した、などは何もしない
                if (command.Kind == CommandKind.Nudge && track is not null)
                {
                    JumpTo(Math.Clamp(Volatile.Read(ref _positionFrames) + (command.Value * TrackAudio.SampleRate), 0, track.FrameCount));
                }

                break;
        }
    }

    private void SetCue(double frames) => Volatile.Write(ref _cueFrames, frames);

    private void JumpTo(double frames)
    {
        _readFrames = frames;
        Volatile.Write(ref _positionFrames, frames);
        _stretch.Clear();
        _flushed = false;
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
        var s = track.Samples;
        int n = 0;
        for (; n < frames; n++)
        {
            if (pos > last)
            {
                break;
            }

            int i = (int)pos;
            float t = (float)(pos - i);
            int im1 = Math.Max(i - 1, 0);
            int i1 = Math.Min(i + 1, last);
            int i2 = Math.Min(i + 2, last);
            for (int c = 0; c < Ch; c++)
            {
                buffer[(n * Ch) + c] = Hermite(s[(im1 * Ch) + c], s[(i * Ch) + c], s[(i1 * Ch) + c], s[(i2 * Ch) + c], t);
            }

            pos += rate;
        }

        _readFrames = pos;
        Volatile.Write(ref _positionFrames, Math.Min(pos, track.FrameCount));
        return n;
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

            int start = (int)_readFrames;
            int count = Math.Min(FeedFrames, track.FrameCount - start);
            if (count > 0)
            {
                Array.Copy(track.Samples, start * Ch, _feed, 0, count * Ch);
                _stretch.PutSamples(_feed, count);
                _readFrames = start + count;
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
        Volatile.Write(ref _positionFrames, Math.Clamp(heard, 0, track.FrameCount));
        return done;
    }

    private readonly record struct Command(CommandKind Kind, double Value = 0, TrackAudio? Track = null);
}
