using Dj1.Engine.Mixing;
using NAudio.Wave;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>テスト用の音。</summary>
internal static class TestSignals
{
    /// <summary>ステレオの正弦波（L・R 同じ）を作る。</summary>
    public static float[] Sine(double hz, int frames, float amplitude = 0.5f, int rate = 48000)
    {
        var buf = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = amplitude * (float)Math.Sin(2 * Math.PI * hz * f / rate);
            buf[2 * f] = v;
            buf[(2 * f) + 1] = v;
        }

        return buf;
    }

    /// <summary>後ろ半分の最大の振幅（フィルターの立ち上がりを除く）。</summary>
    public static float TailPeak(ReadOnlySpan<float> buf) => ChannelStrip.Peak(buf[(buf.Length / 2)..]);
}

/// <summary>同じ値を出し続ける音（読む長さを制限できる）。</summary>
internal sealed class ConstantSource(float value, int? limit = null) : ISampleProvider
{
    public WaveFormat WaveFormat { get; init; } = DjEngine.MixFormat;

    public int Reads { get; private set; }

    public int Read(Span<float> buffer)
    {
        Reads++;
        int n = Math.Min(buffer.Length, limit ?? buffer.Length);
        buffer[..n].Fill(value);
        return n;
    }
}

/// <summary>決まった波形を出す音。</summary>
internal sealed class ArraySource(float[] data) : ISampleProvider
{
    private int _pos;

    public WaveFormat WaveFormat => DjEngine.MixFormat;

    public int Read(Span<float> buffer)
    {
        int n = Math.Min(buffer.Length, data.Length - _pos);
        data.AsSpan(_pos, n).CopyTo(buffer);
        _pos += n;
        return n;
    }
}
