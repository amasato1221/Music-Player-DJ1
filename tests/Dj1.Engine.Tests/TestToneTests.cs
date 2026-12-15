using Dj1.Engine.Signals;
using NAudio.Wave;

namespace Dj1.Engine.Tests;

/// <summary>テスト音（テスト仕様書 T-E09〜E14）。</summary>
public class TestToneTests
{
    private static readonly WaveFormat Stereo = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    [Fact]
    public void 一秒で鳴り終わり以後は0を返す()
    {
        var tone = new TestTone(Stereo);
        var buf = new float[48000 * 2 + 100];
        Assert.Equal(48000 * 2, tone.Read(buf));
        Assert.True(tone.IsFinished);
        Assert.Equal(0, tone.Read(new float[10]));
    }

    [Fact]
    public void 左右に同じ値を出し最大はマイナス12dB以下()
    {
        var tone = new TestTone(Stereo);
        var buf = new float[48000 * 2];
        tone.Read(buf);
        float max = 0;
        for (int i = 0; i < buf.Length; i += 2)
        {
            Assert.Equal(buf[i], buf[i + 1]);
            max = Math.Max(max, Math.Abs(buf[i]));
        }

        Assert.InRange(max, TestTone.Amplitude * 0.99f, TestTone.Amplitude);
    }

    [Fact]
    public void 始まりと終わりは0から上げ下げする()
    {
        var tone = new TestTone(Stereo, 0.1);
        Assert.Equal(0.0, tone.Envelope(0));
        Assert.Equal(0.5, tone.Envelope(240), 3);
        Assert.Equal(1.0, tone.Envelope(480));
        Assert.Equal(1.0, tone.Envelope(2400));
        Assert.Equal(0.0, tone.Envelope(4799));
    }

    [Fact]
    public void 少しずつ読んでも続きから鳴る()
    {
        var a = new TestTone(Stereo, 0.05);
        var b = new TestTone(Stereo, 0.05);
        var whole = new float[4800];
        a.Read(whole);
        var parts = new float[4800];
        b.Read(parts.AsSpan(0, 1000));
        b.Read(parts.AsSpan(1000));
        Assert.Equal(whole, parts);
    }

    [Fact]
    public void モノラルでも鳴る()
    {
        var tone = new TestTone(WaveFormat.CreateIeeeFloatWaveFormat(44100, 1), 0.01);
        Assert.Equal(441, tone.Read(new float[1000]));
    }

    [Fact]
    public void 不正な引数は例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TestTone(null!));
        Assert.Throws<ArgumentException>(() => new TestTone(new WaveFormat(48000, 16, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TestTone(Stereo, 0));
    }
}
