namespace Dj1.Engine.Recording;

/// <summary>
/// 録音の音を音声スレッド（書く側 1）から裏の作業（読む側 1）へ渡すリングバッファ（ロックなし）。
/// 入りきらない分は捨てて、捨てた長さを <see cref="DroppedFrames"/> に数える（音声スレッドを待たせないため）。
/// </summary>
public sealed class RecordingRingBuffer
{
    private readonly float[] _buffer;
    private long _written;
    private long _read;
    private long _dropped;

    /// <summary>作成する。</summary>
    /// <param name="capacityFrames">入れられる長さ（フレーム、1 以上）</param>
    public RecordingRingBuffer(int capacityFrames)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacityFrames, 1);
        _buffer = new float[capacityFrames * 2];
    }

    /// <summary>入れられる長さ（フレーム）</summary>
    public int CapacityFrames => _buffer.Length / 2;

    /// <summary>今溜まっている長さ（フレーム）</summary>
    public int BufferedFrames => (int)((Volatile.Read(ref _written) - Volatile.Read(ref _read)) / 2);

    /// <summary>入りきらずに捨てた長さ（フレーム）</summary>
    public long DroppedFrames => Interlocked.Read(ref _dropped);

    /// <summary>書く（音声スレッド）。端数の 1 サンプルは捨てる。</summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    /// <returns>書けたサンプル数</returns>
    public int Write(ReadOnlySpan<float> samples)
    {
        int even = samples.Length & ~1;
        long written = _written;
        long free = _buffer.Length - (written - Volatile.Read(ref _read));
        int count = (int)Math.Min(even, free);
        for (int i = 0; i < count; i++)
        {
            _buffer[(written + i) % _buffer.Length] = samples[i];
        }

        Volatile.Write(ref _written, written + count);
        if (count < even)
        {
            Interlocked.Add(ref _dropped, (even - count) / 2);
        }

        return count;
    }

    /// <summary>読む（裏の作業）。溜まっている分だけ書き込む。</summary>
    /// <param name="buffer">書き込む先</param>
    /// <returns>読めたサンプル数（偶数）</returns>
    public int Read(Span<float> buffer)
    {
        long written = Volatile.Read(ref _written);
        long read = _read;
        int count = (int)Math.Min(buffer.Length & ~1, written - read);
        for (int i = 0; i < count; i++)
        {
            buffer[i] = _buffer[(read + i) % _buffer.Length];
        }

        Volatile.Write(ref _read, read + count);
        return count;
    }
}
