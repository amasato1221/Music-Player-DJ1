using Dj1.Engine.Mixing;
using NAudio.Wave;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>チャンネル（ミキサー テスト仕様書 T-M25〜M36）。</summary>
public class ChannelStripTests
{
    private static ChannelStrip Create() => new(1, 48000);

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void 番号は1から4まで(int number) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChannelStrip(number, 48000));

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void 番号の端は作れる(int number) => Assert.Equal(number, new ChannelStrip(number, 48000).Number);

    [Theory]
    [InlineData(48000, 1)]
    [InlineData(44100, 2)]
    [InlineData(44100, 1)]
    public void 形式が違う音はつなげない(int rate, int channels)
    {
        var strip = Create();
        var source = new ConstantSource(0f) { WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels) };
        Assert.Throws<ArgumentException>(() => strip.Source = source);
        Assert.Null(strip.Source);
    }

    [Fact]
    public void 正しい形式の音とnullはつなげる()
    {
        var strip = Create();
        var source = new ConstantSource(0f);
        strip.Source = source;
        Assert.Same(source, strip.Source);
        strip.Source = null;
        Assert.Null(strip.Source);
    }

    [Fact]
    public void 初期値は素通し()
    {
        var s = Create();
        Assert.Equal(0.5f, s.GainKnob);
        Assert.Equal(0.5f, s.LowKnob);
        Assert.Equal(0.5f, s.MidKnob);
        Assert.Equal(0.5f, s.HighKnob);
        Assert.Equal(0f, s.Filter);
        Assert.Equal(1f, s.Volume);
        Assert.False(s.CueOn);
        Assert.Equal(CrossfaderSide.Thru, s.Side);
    }

    [Fact]
    public void つまみの範囲外とNaNを丸める()
    {
        var s = Create();
        s.GainKnob = 2;
        s.LowKnob = -1;
        s.MidKnob = float.NaN;
        s.HighKnob = 0.3f;
        s.Filter = -3;
        s.Volume = 4;
        Assert.Equal(1f, s.GainKnob);
        Assert.Equal(0f, s.LowKnob);
        Assert.Equal(0.5f, s.MidKnob);
        Assert.Equal(0.3f, s.HighKnob);
        Assert.Equal(-1f, s.Filter);
        Assert.Equal(1f, s.Volume);
        s.Filter = float.NaN;
        s.Volume = float.NaN;
        Assert.Equal(0f, s.Filter);
        Assert.Equal(0f, s.Volume);
        s.Volume = -1;
        Assert.Equal(0f, s.Volume);
        s.CueOn = true;
        Assert.True(s.CueOn);
        s.Side = CrossfaderSide.B;
        Assert.Equal(CrossfaderSide.B, s.Side);
        s.Side = (CrossfaderSide)7;
        Assert.Equal(CrossfaderSide.Thru, s.Side);
    }

    [Fact]
    public void 音がつながっていないと無音を返しfalse()
    {
        var s = Create();
        var buf = new float[8];
        Array.Fill(buf, 1f);
        Assert.False(s.ReadPreFader(buf));
        Assert.All(buf, v => Assert.Equal(0f, v));
        Assert.Equal(0f, s.Meter.Take());
    }

    [Fact]
    public void 足りない分は0で埋める()
    {
        var s = Create();
        s.Source = new ConstantSource(0.5f, limit: 4);
        var buf = new float[8];
        Assert.True(s.ReadPreFader(buf));
        Assert.Equal(new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 0f, 0f }, buf);
        Assert.Equal(0f, s.Meter.Take());
        s.Measure(buf);
        Assert.Equal(0.5f, s.Meter.Take());
    }

    [Fact]
    public void 読めた長さが負でも0で埋める()
    {
        var s = Create();
        s.Source = new NegativeSource();
        var buf = new float[4];
        Array.Fill(buf, 1f);
        Assert.True(s.ReadPreFader(buf));
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void ゲインを変えるとその回は少しずつ変わり次の回から一定になる()
    {
        var s = Create();
        s.Source = new ConstantSource(0.1f);
        s.GainKnob = 1f;
        var buf = new float[8];
        s.ReadPreFader(buf);
        float target = 0.1f * MixerCurves.DbToAmplitude(12f);
        Assert.True(buf[0] > 0.1f && buf[0] < target);
        Assert.Equal(target, buf[^1], 4);
        s.ReadPreFader(buf);
        Assert.All(buf, v => Assert.Equal(target, v, 4));
    }

    [Fact]
    public void 音がない間にゲインを変えると次に音が来たときから一定()
    {
        var s = Create();
        s.GainKnob = 0f;
        s.ReadPreFader(new float[4]);
        s.Source = new ConstantSource(0.5f);
        var buf = new float[4];
        s.ReadPreFader(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void EQとフィルターはフェーダーの手前でかかる()
    {
        var s = Create();
        s.Source = new ArraySource(TestSignals.Sine(5000, 9600));
        s.Filter = -1f;
        s.LowKnob = 1f;
        var buf = new float[9600 * 2];
        s.ReadPreFader(buf);
        Assert.Equal(-1, s.FilterUnit.Kind);
        Assert.Equal(MixerCurves.EqMaxDb, s.Eq.AppliedLowDb);
        Assert.True(TestSignals.TailPeak(buf) < 0.01f);
    }

    [Fact]
    public void フェーダーとクロスフェーダーの倍率を掛けて足し込む()
    {
        var s = Create();
        var x = new Crossfader();
        float[] pre = [0.5f, 0.5f, 0.5f, 0.5f];
        float[] mix = [0.1f, 0.1f, 0.1f, 0.1f];
        s.Volume = 0.5f;
        s.AddPostFader(pre, x, mix);
        Assert.All(mix, v => Assert.Equal(0.1f + (0.5f * 0.25f), v, 5));
    }

    [Fact]
    public void 倍率が0のまま変わらなければ何も足さない()
    {
        var s = Create();
        s.Volume = 0f;
        float[] mix = [0.1f, 0.1f];
        s.AddPostFader([0.5f, 0.5f], new Crossfader(), mix);
        s.AddPostFader([0.5f, 0.5f], new Crossfader(), mix);
        Assert.Equal(new[] { 0.1f, 0.1f }, mix);
    }

    [Fact]
    public void クロスフェーダーで切ると少しずつ下がる()
    {
        var s = Create();
        s.Side = CrossfaderSide.A;
        var x = new Crossfader();
        float[] pre = [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f];
        s.AddPostFader(pre, x, new float[8]);
        x.Position = 1f;
        var mix = new float[8];
        s.AddPostFader(pre, x, mix);
        Assert.Equal(new[] { 0.75f, 0.75f, 0.5f, 0.5f, 0.25f, 0.25f, 0f, 0f }, mix);
    }

    [Theory]
    [InlineData(1f, 1f, 1f)]
    [InlineData(0.5f, 0.5f, 0.5f)]
    public void 倍率が変わらないときは一定(float start, float target, float expected)
    {
        float[] buf = [1f, 1f, 1f, 1f];
        ChannelStrip.Ramp(buf, start, target);
        Assert.All(buf, v => Assert.Equal(expected, v));
    }

    [Fact]
    public void 倍率が変わるときは最後のフレームで目標になる()
    {
        float[] buf = [1f, 1f, 1f, 1f];
        ChannelStrip.Ramp(buf, 0f, 1f);
        Assert.Equal(new[] { 0.5f, 0.5f, 1f, 1f }, buf);
        Assert.Equal(0.7f, ChannelStrip.Peak([0.2f, -0.7f, 0.1f]));
    }

    private sealed class NegativeSource : ISampleProvider
    {
        public WaveFormat WaveFormat => DjEngine.MixFormat;

        public int Read(Span<float> buffer)
        {
            buffer.Fill(1f);
            return -1;
        }
    }
}
