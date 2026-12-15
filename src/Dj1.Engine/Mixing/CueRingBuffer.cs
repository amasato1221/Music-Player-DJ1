using NAudio.Wave;

namespace Dj1.Engine.Mixing;

/// <summary>
/// 試聴の音をマスター側（書く）からヘッドホン側（読む）へ渡すリングバッファ（書く側 1・読む側 1、ロックなし）。
/// マスター出力を基準にするので、ヘッドホン側が読まない間は新しい音を捨て、
/// 読み始めたときに溜まりすぎていれば古い音を捨てて遅れを MaxLatencyFrames 以下にする。
/// 足りないときは無音で埋める。2 台の時計のずれを再サンプリングで合わせる処理は次の版（詳細設計書 3.4）。
/// </summary>
public sealed class CueRingBuffer : ISampleProvider
{
    private readonly float[] _buffer;
    private long _written;
    private long _read;
    private volatile int _maxLatencyFrames;

    /// <summary>作成する。</summary>
    /// <param name="capacityFrames">入れられる長さ（フレーム）</param>
    /// <param name="maxLatencyFrames">許す遅れ（フレーム）</param>
    public CueRingBuffer(int capacityFrames, int maxLatencyFrames)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacityFrames, 1);
        _buffer = new float[capacityFrames * 2];
        MaxLatencyFrames = maxLatencyFrames;
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => DjEngine.MixFormat;

    /// <summary>入れられる長さ（フレーム）</summary>
    public int CapacityFrames => _buffer.Length / 2;

    /// <summary>許す遅れ（フレーム。1〜CapacityFrames に寄せる）</summary>
    public int MaxLatencyFrames
    {
        get => _maxLatencyFrames;
        set => _maxLatencyFrames = Math.Clamp(value, 1, CapacityFrames);
    }

    /// <summary>今溜まっている長さ（フレーム）</summary>
    public int BufferedFrames => (int)((Volatile.Read(ref _written) - Volatile.Read(ref _read)) / 2);

    /// <summary>
    /// 書く（マスター側の音声スレッド）。入りきらない分は捨てる。
    /// </summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    /// <returns>書けたサンプル数</returns>
    public int Write(ReadOnlySpan<float> samples)
    {
        long written = _written;
        long free = _buffer.Length - (written - Volatile.Read(ref _read));
        int count = (int)Math.Min(samples.Length, free) & ~1;
        for (int i = 0; i < count; i++)
        {
            _buffer[(written + i) % _buffer.Length] = samples[i];
        }

        Volatile.Write(ref _written, written + count);
        return count;
    }

    /// <summary>読む（ヘッドホン側の音声スレッド）。足りない分は無音。</summary>
    /// <param name="buffer">書き込む先</param>
    /// <returns>常に buffer の長さ（止まらずに鳴らし続けるため）</returns>
    public int Read(Span<float> buffer)
    {
        long written = Volatile.Read(ref _written);
        long read = _read;
        long max = (long)MaxLatencyFrames * 2;
        if (written - read > max)
        {
            // 溜まりすぎた古い音を捨てる
            read = written - max;
        }

        int count = (int)Math.Min(buffer.Length, written - read) & ~1;
        for (int i = 0; i < count; i++)
        {
            buffer[i] = _buffer[(read + i) % _buffer.Length];
        }

        buffer[count..].Clear();
        Volatile.Write(ref _read, read + count);
        return buffer.Length;
    }
}
