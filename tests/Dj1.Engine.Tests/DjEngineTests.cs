using Dj1.Engine.Mixing;

namespace Dj1.Engine.Tests;

/// <summary>エンジンの出口（テスト仕様書 T-E15〜E17）。</summary>
public class DjEngineTests
{
    [Fact]
    public void 何も鳴っていなくても無音を返し続ける()
    {
        var engine = new DjEngine();
        var buf = new float[960];
        Array.Fill(buf, 1f);
        Assert.Equal(960, engine.MasterBus.Read(buf));
        Assert.All(buf, v => Assert.Equal(0f, v));
        Assert.Equal(960, engine.CueBus.Read(buf));
        Assert.Equal(48000, engine.MasterBus.WaveFormat.SampleRate);
        Assert.Equal(2, engine.CueBus.WaveFormat.Channels);
    }

    [Theory]
    [InlineData(OutputTarget.Master)]
    [InlineData(OutputTarget.Cue)]
    public void テスト音は選んだ出口だけで鳴り終われば外れる(OutputTarget target)
    {
        var engine = new DjEngine();
        var other = target == OutputTarget.Master ? OutputTarget.Cue : OutputTarget.Master;
        engine.PlayTestTone(target);
        Assert.Equal(1, engine.ActiveInputCount(target));
        Assert.Equal(0, engine.ActiveInputCount(other));

        var bus = target == OutputTarget.Master ? engine.MasterBus : engine.CueBus;
        var buf = new float[48000 * 2];
        bus.Read(buf);
        Assert.Contains(buf, v => v != 0f);
        bus.Read(buf);
        Assert.Equal(0, engine.ActiveInputCount(target));
    }
}
