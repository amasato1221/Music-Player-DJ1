namespace Dj1.Engine.Recording;

/// <summary>録音の結果。</summary>
/// <param name="Files">書いたファイル（書いた順。2 つ目からは「名前 (n).wav」）</param>
/// <param name="FileDurations">ファイルごとの長さ（<paramref name="Files"/> と同じ順）</param>
/// <param name="Duration">全体の長さ（ファイルに書けた分）</param>
/// <param name="DroppedFrames">書き込みが追いつかずに捨てた長さ（フレーム。0 なら欠けなし）</param>
/// <param name="Failure">途中で書けなくなった理由（書けたところまでは残る。無事なら null）</param>
public sealed record RecordingResult(
    IReadOnlyList<string> Files,
    IReadOnlyList<TimeSpan> FileDurations,
    TimeSpan Duration,
    long DroppedFrames,
    Exception? Failure);

/// <summary>
/// ミックス録音（詳細設計書 3.6、F-53）。マスターの音を <see cref="IMasterTap.Write"/>（音声スレッド）でリングバッファに入れ、
/// 裏の作業（一定間隔の <see cref="Pump"/>）で <see cref="MixWavWriter"/> に書く。
/// 書けなくなったら（空き容量の不足など）録音をやめて <see cref="Failed"/> を出す（書けたところまでは残す）。
/// 1 回の録音に 1 つ作る。
/// </summary>
public sealed class MixRecorder : IMasterTap, IDisposable
{
    /// <summary>リングバッファの長さの既定（秒）</summary>
    public const int DefaultBufferSeconds = 10;

    /// <summary>裏で書き込む間隔の既定</summary>
    public static readonly TimeSpan DefaultPumpInterval = TimeSpan.FromMilliseconds(100);

    private readonly object _gate = new();
    private readonly string _folder;
    private readonly string _baseName;
    private readonly long _maxDataBytes;
    private readonly TimeSpan _pumpInterval;
    private readonly RecordingRingBuffer _ring;
    private readonly Func<string, Stream>? _open;
    private readonly float[] _chunk;
    private MixWavWriter? _writer;
    private Timer? _timer;
    private volatile bool _accepting;
    private long _receivedFrames;
    private Exception? _failure;
    private RecordingResult? _result;
    private bool _started;

    /// <summary>作成する（まだ録音は始めない）。</summary>
    /// <param name="folder">保存するフォルダ</param>
    /// <param name="baseName">ファイル名（拡張子なし）</param>
    /// <param name="maxDataBytes">1 ファイルの音のバイト数の上限（<see cref="MixWavWriter"/>）</param>
    /// <param name="bufferSeconds">リングバッファの長さ（秒、1 以上）</param>
    /// <param name="pumpInterval">裏で書き込む間隔（0 以下なら自動では書かない＝テストで <see cref="Pump"/> を呼ぶ）</param>
    public MixRecorder(
        string folder,
        string baseName,
        long maxDataBytes = MixWavWriter.DefaultMaxDataBytes,
        int bufferSeconds = DefaultBufferSeconds,
        TimeSpan? pumpInterval = null)
        : this(folder, baseName, maxDataBytes, bufferSeconds, pumpInterval, null)
    {
    }

    /// <summary>作成する（ファイルの開き方を差し替える。テスト用）。</summary>
    internal MixRecorder(string folder, string baseName, long maxDataBytes, int bufferSeconds, TimeSpan? pumpInterval, Func<string, Stream>? open)
    {
        _open = open;
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseName);
        ArgumentOutOfRangeException.ThrowIfLessThan(bufferSeconds, 1);
        _folder = folder;
        _baseName = baseName;
        _maxDataBytes = maxDataBytes;
        _pumpInterval = pumpInterval ?? DefaultPumpInterval;
        _ring = new RecordingRingBuffer(MixWavWriter.SampleRate * bufferSeconds);
        _chunk = new float[MixWavWriter.SampleRate * MixWavWriter.ChannelCount / 10];
    }

    /// <summary>途中で書けなくなったとき（裏のスレッドから出る）。</summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>録音中か（音を受け付けているか）</summary>
    public bool IsRecording => _accepting;

    /// <summary>録音を始めてから受け取った長さ（録音の時刻。曲目の時刻に使う）</summary>
    public TimeSpan Elapsed => FramesToTime(Interlocked.Read(ref _receivedFrames));

    /// <summary>書き込みが追いつかずに捨てた長さ（フレーム）</summary>
    public long DroppedFrames => _ring.DroppedFrames;

    /// <summary>
    /// 録音を始める（最初のファイルを作る）。2 回目以降は何もしない。
    /// </summary>
    /// <exception cref="IOException">ファイルを作れないとき</exception>
    /// <exception cref="UnauthorizedAccessException">フォルダに書けないとき</exception>
    public void Start()
    {
        lock (_gate)
        {
            if (_started)
            {
                return;
            }

            _writer = new MixWavWriter(_folder, _baseName, _maxDataBytes, _open);
            _started = true;
            _accepting = true;
            if (_pumpInterval > TimeSpan.Zero)
            {
                _timer = new Timer(_ => Pump(), null, _pumpInterval, _pumpInterval);
            }
        }
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<float> samples)
    {
        if (!_accepting)
        {
            return;
        }

        _ring.Write(samples);
        Interlocked.Add(ref _receivedFrames, (samples.Length & ~1) / 2);
    }

    /// <summary>
    /// 溜まった音をファイルに書く（裏の作業。テストでは直接呼ぶ）。録音していないときは何もしない。
    /// </summary>
    public void Pump()
    {
        Exception? failed = null;
        lock (_gate)
        {
            if (_writer is null || _failure is not null)
            {
                return;
            }

            try
            {
                int count;
                bool any = false;
                while ((count = _ring.Read(_chunk)) > 0)
                {
                    _writer.Write(_chunk.AsSpan(0, count));
                    any = true;
                }

                if (any)
                {
                    _writer.Flush();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _failure = ex;
                _accepting = false;
                failed = ex;
                CloseQuietly(_writer);
            }
        }

        if (failed is not null)
        {
            Failed?.Invoke(this, failed);
        }
    }

    /// <summary>
    /// 録音をやめ、残りを書いてファイルを閉じる。2 回目以降は同じ結果を返す。
    /// </summary>
    /// <returns>録音の結果（始めていなければファイルなし）</returns>
    public RecordingResult Stop()
    {
        _accepting = false;
        _timer?.Dispose();
        Pump();
        lock (_gate)
        {
            if (_result is not null)
            {
                return _result;
            }

            var writer = _writer;
            if (writer is not null)
            {
                try
                {
                    writer.Dispose();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _failure ??= ex;
                }
            }

            _writer = null;
            _result = writer is null
                ? new RecordingResult([], [], TimeSpan.Zero, DroppedFrames, _failure)
                : new RecordingResult(
                    [.. writer.Files],
                    [.. writer.FileFrames.Select(FramesToTime)],
                    FramesToTime(writer.TotalFrames),
                    DroppedFrames,
                    _failure);
            return _result;
        }
    }

    /// <summary>止めていなければ止める。</summary>
    public void Dispose() => Stop();

    private static void CloseQuietly(MixWavWriter writer)
    {
        try
        {
            writer.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 書けなくなった後の閉じる失敗は、最初の理由だけを知らせる
        }
    }

    private static TimeSpan FramesToTime(long frames) => TimeSpan.FromSeconds(frames / (double)MixWavWriter.SampleRate);
}
