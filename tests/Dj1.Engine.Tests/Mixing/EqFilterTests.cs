using Dj1.Engine.Mixing;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>3 バンド EQ とフィルター（ミキサー テスト仕様書 T-M05〜M11）。</summary>
public class EqFilterTests
{
    private const int Frames = 9600;

    private static float Through(ThreeBandEq eq, double hz)
    {
        var buf = TestSignals.Sine(hz, Frames);
        eq.Process(buf);
        return TestSignals.TailPeak(buf);
    }

    private static float Through(ChannelFilter filter, double hz)
    {
        var buf = TestSignals.Sine(hz, Frames);
        filter.Process(buf);
        return TestSignals.TailPeak(buf);
    }

    [Fact]
    public void EQは最初は素通しで音を変えない()
    {
        var eq = new ThreeBandEq(48000);
        Assert.True(eq.IsFlat);
        var buf = TestSignals.Sine(100, 480);
        var copy = (float[])buf.Clone();
        eq.Process(buf);
        Assert.Equal(copy, buf);
    }

    [Theory]
    [InlineData(1f, 0f, 0f)]
    [InlineData(0f, 1f, 0f)]
    [InlineData(0f, 0f, 1f)]
    public void どれか1つでも0dBでなければ素通しではない(float low, float mid, float high)
    {
        var eq = new ThreeBandEq(48000);
        eq.Set(low, mid, high);
        Assert.False(eq.IsFlat);
        eq.Set(0, 0, 0);
        Assert.True(eq.IsFlat);
    }

    [Fact]
    public void 範囲外とNaNを丸める()
    {
        var eq = new ThreeBandEq(48000);
        eq.Set(float.NegativeInfinity, 100f, float.NaN);
        Assert.Equal(MixerCurves.EqKillDb, eq.AppliedLowDb);
        Assert.Equal(MixerCurves.EqMaxDb, eq.AppliedMidDb);
        Assert.Equal(0f, eq.AppliedHighDb);
    }

    [Fact]
    public void 低域を下げきると低い音が消え高い音は残る()
    {
        var eq = new ThreeBandEq(48000);
        eq.Set(float.NegativeInfinity, 0, 0);
        Assert.True(Through(eq, 40) < 0.5f * 0.05f);
        eq.Reset();
        Assert.True(Through(eq, 10000) > 0.5f * 0.9f);
    }

    [Fact]
    public void 中域を下げきると1kHzが下がる()
    {
        var eq = new ThreeBandEq(48000);
        eq.Set(0, float.NegativeInfinity, 0);
        Assert.True(Through(eq, 1000) < 0.5f * 0.05f);
    }

    [Fact]
    public void 高域を上げると高い音が大きくなり同じ値を入れ直しても変わらない()
    {
        var eq = new ThreeBandEq(48000);
        eq.Set(0, 0, 6);
        float first = Through(eq, 12000);
        Assert.True(first > 0.5f * 1.8f);
        eq.Set(0, 0, 6);
        Assert.Equal(6f, eq.AppliedHighDb);
        Assert.Equal(first, Through(eq, 12000), 2);
    }

    [Fact]
    public void フィルターは中央で素通し()
    {
        var f = new ChannelFilter(48000);
        f.Set(0);
        Assert.Equal(0, f.Kind);
        Assert.Equal(0f, f.FrequencyHz);
        var buf = TestSignals.Sine(5000, 480);
        var copy = (float[])buf.Clone();
        f.Process(buf);
        Assert.Equal(copy, buf);
    }

    [Fact]
    public void 左へ回しきると高い音が消える()
    {
        var f = new ChannelFilter(48000);
        f.Set(-1);
        Assert.Equal(-1, f.Kind);
        Assert.Equal(60f, f.FrequencyHz, 1);
        Assert.True(Through(f, 5000) < 0.01f);
    }

    [Fact]
    public void 右へ回しきると低い音が消える()
    {
        var f = new ChannelFilter(48000);
        f.Set(1);
        Assert.Equal(1, f.Kind);
        Assert.True(Through(f, 100) < 0.01f);
    }

    [Fact]
    public void 同じ向きで回しても状態を消さず向きが変わると消す()
    {
        var f = new ChannelFilter(48000);
        f.Set(-0.5f);
        Through(f, 100);
        f.Set(-0.6f);
        Assert.Equal(-1, f.Kind);
        f.Set(0.6f);
        Assert.Equal(1, f.Kind);
        // 向きを変えた直後でも、前の向きの残りで大きな音が出ない
        var buf = TestSignals.Sine(100, 480, 0f);
        f.Process(buf);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void NaNは中央にする()
    {
        var f = new ChannelFilter(48000);
        f.Set(1);
        f.Set(float.NaN);
        Assert.Equal(0, f.Kind);
    }
}
