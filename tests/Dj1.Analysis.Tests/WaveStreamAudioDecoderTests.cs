using Dj1.Analysis.Detection;
using NAudio.Wave;

namespace Dj1.Analysis.Tests;

/// <summary>OS の読み込み部品の WaveStream を解析の読み込みとして使う部品のテスト（T-A78）。</summary>
public sealed class WaveStreamAudioDecoderTests
{
    /// <summary>16 ビット・2ch・8000Hz で 1 秒の音（左 0.5、右 -0.5）</summary>
    private sealed class TrackedStream(Stream source, WaveFormat format) : RawSourceWaveStream(source, format)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private static TrackedStream Pcm()
    {
        var format = new WaveFormat(8000, 16, 2);
        var bytes = new byte[8000 * 4];
        for (int i = 0; i < 8000; i++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), (short)16384);
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 4 + 2), (short)-16384);
        }

        return new TrackedStream(new MemoryStream(bytes), format);
    }

    [Fact]
    public void T_A78_小数の音にして読み_位置を動かせ_閉じると元も閉じる()
    {
        Assert.Throws<ArgumentNullException>(() => new WaveStreamAudioDecoder(null!));
        var stream = Pcm();
        var decoder = new WaveStreamAudioDecoder(stream);

        Assert.Equal(WaveFormatEncoding.IeeeFloat, decoder.WaveFormat.Encoding);
        Assert.Equal(2, decoder.WaveFormat.Channels);
        Assert.Equal(TimeSpan.FromSeconds(1), decoder.TotalTime);

        var buffer = new float[4];
        Assert.Equal(4, decoder.Read(buffer));
        Assert.Equal([0.5f, -0.5f, 0.5f, -0.5f], buffer);

        decoder.CurrentTime = TimeSpan.FromSeconds(0.5);
        Assert.Equal(TimeSpan.FromSeconds(0.5), decoder.CurrentTime);
        Assert.Equal(16000, stream.Position);

        decoder.Dispose();
        Assert.True(stream.Disposed);
    }
}
