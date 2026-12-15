using NAudio.Wave;

namespace Dj1.Engine.Signals;

/// <summary>
/// 音の確認用のテスト音（設定画面の「マスターで鳴らす」「ヘッドホンで鳴らす」）。
/// 440Hz の正弦波を -12dB で 1 秒鳴らし、プツッと鳴らないよう最初と最後の 10ms で音量を上げ下げする。
/// </summary>
public sealed class TestTone : ISampleProvider
{
    /// <summary>周波数（Hz）</summary>
    public const double Frequency = 440.0;

    /// <summary>音量（-12dB）</summary>
    public const float Amplitude = 0.25f;

    /// <summary>上げ下げの長さ（秒）</summary>
    public const double FadeSeconds = 0.01;

    private readonly long _totalFrames;
    private readonly long _fadeFrames;
    private long _position;

    /// <summary>作成する。</summary>
    /// <param name="format">形式（IEEE float のみ）</param>
    /// <param name="seconds">長さ（秒、0 より大きい）</param>
    public TestTone(WaveFormat format, double seconds = 1.0)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (format.Encoding != WaveFormatEncoding.IeeeFloat)
        {
            throw new ArgumentException("テスト音は浮動小数の形式だけに対応します。", nameof(format));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        WaveFormat = format;
        _totalFrames = (long)Math.Round(seconds * format.SampleRate);
        _fadeFrames = Math.Max(1, (long)Math.Round(FadeSeconds * format.SampleRate));
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat { get; }

    /// <summary>鳴り終わったか</summary>
    public bool IsFinished => _position >= _totalFrames;

    /// <inheritdoc />
    public int Read(Span<float> buffer)
    {
        int channels = WaveFormat.Channels;
        int frames = (int)Math.Min(buffer.Length / channels, _totalFrames - _position);
        for (int i = 0; i < frames; i++)
        {
            long n = _position + i;
            float value = (float)(Math.Sin(2 * Math.PI * Frequency * n / WaveFormat.SampleRate) * Amplitude * Envelope(n));
            for (int ch = 0; ch < channels; ch++)
            {
                buffer[(i * channels) + ch] = value;
            }
        }

        _position += frames;
        return frames * channels;
    }

    /// <summary>最初と最後の上げ下げ（0〜1）。</summary>
    internal double Envelope(long frame)
    {
        long fromEnd = _totalFrames - 1 - frame;
        long edge = Math.Min(frame, fromEnd);
        return edge >= _fadeFrames ? 1.0 : (double)edge / _fadeFrames;
    }
}
