using Dj1.Engine.Mixing;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>つまみの換算（ミキサー テスト仕様書 T-M01〜M04）。</summary>
public class MixerCurvesTests
{
    [Theory]
    [InlineData(0.5f, 12f, 0f)]
    [InlineData(1f, 12f, 12f)]
    [InlineData(0.75f, 12f, 6f)]
    [InlineData(2f, 12f, 12f)]
    [InlineData(1f, 6f, 6f)]
    [InlineData(0.25f, 12f, -12.0412f)]
    public void つまみの位置をdBにする(float knob, float max, float expected) =>
        Assert.Equal(expected, MixerCurves.KnobToDb(knob, max), 3);

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    public void 左に回しきるとマイナス無限大(float knob) =>
        Assert.True(float.IsNegativeInfinity(MixerCurves.KnobToDb(knob, 12f)));

    [Theory]
    [InlineData(float.NegativeInfinity, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(-20f, 0.1f)]
    [InlineData(6f, 1.99526f)]
    public void dBを倍率にする(float db, float expected) => Assert.Equal(expected, MixerCurves.DbToAmplitude(db), 4);

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.5f, 0.25f)]
    [InlineData(1f, 1f)]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 1f)]
    public void フェーダーは2乗のカーブ(float pos, float expected) => Assert.Equal(expected, MixerCurves.FaderToAmplitude(pos), 5);

    [Theory]
    [InlineData(0f, 0, 0f)]
    [InlineData(0.019f, 0, 0f)]
    [InlineData(-0.019f, 0, 0f)]
    [InlineData(0.02f, 1, 20f)]
    [InlineData(-0.02f, -1, 20000f)]
    [InlineData(1f, 1, 8000f)]
    [InlineData(-1f, -1, 60f)]
    [InlineData(5f, 1, 8000f)]
    [InlineData(-5f, -1, 60f)]
    public void フィルターのつまみは中央で素通し左でローパス右でハイパス(float value, int kind, float hz)
    {
        var (k, f) = MixerCurves.FilterSetting(value);
        Assert.Equal(kind, k);
        Assert.Equal(hz, f, 1);
    }

    [Fact]
    public void フィルターの周波数は回すほど遠ざかる()
    {
        Assert.True(MixerCurves.FilterSetting(-0.5f).FrequencyHz < MixerCurves.FilterSetting(-0.2f).FrequencyHz);
        Assert.True(MixerCurves.FilterSetting(0.5f).FrequencyHz > MixerCurves.FilterSetting(0.2f).FrequencyHz);
    }
}
