using Dj1.Engine.Fx;
using Dj1.Engine.Mixing;
using Dj1.Engine.Tests.Mixing;

namespace Dj1.Engine.Tests.Fx;

/// <summary>ミキサーの中のエフェクト（エフェクト テスト仕様書 T-F31〜F37）。</summary>
public class MixerFxTests
{
    [Fact]
    public void ミキサーは2系統とワンタッチとテンポを持つ()
    {
        var m = new DjMixer();
        Assert.Equal(1, m.Fx1.Number);
        Assert.Equal(2, m.Fx2.Number);
        Assert.Equal(ColorFxType.Filter, m.ColorFx);
        Assert.Equal(120, m.Bpm);
        m.ColorFx = ColorFxType.Noise;
        Assert.Equal(ColorFxType.Noise, m.ColorFx);
        m.ColorFx = (ColorFxType)9;
        Assert.Equal(ColorFxType.Filter, m.ColorFx);
        m.Bpm = 128;
        Assert.Equal(128, m.Bpm);
        m.Bpm = double.NaN;
        Assert.Equal(120, m.Bpm);
        m.Bpm = 1000;
        Assert.Equal(FxCatalog.MaxBpm, m.Bpm);
    }

    private static DjMixer WithFilterFx(FxTarget target)
    {
        var m = new DjMixer();
        m.Fx1.On = true;
        m.Fx1.DryWet = 1;
        m.Fx1.Targets = target;
        m.Fx1.Slots[0].Type = FxType.Filter;
        m.Fx1.Slots[0].Amount = 1;
        return m;
    }

    [Fact]
    public void デッキにかけるとそのチャンネルだけにかかり試聴とメーターにも効く()
    {
        var m = WithFilterFx(FxTarget.Deck1);
        m.Channels[0].Source = new ArraySource(TestSignals.Sine(8000, 19200));
        m.Channels[0].CueOn = true;
        m.HeadphoneVolume = 1;
        var master = new float[9600 * 2];
        m.MasterOutput.Read(master);
        Assert.True(TestSignals.TailPeak(master) < 0.01f);

        // 立ち上がりの後は、メーターと試聴も FX の後の音になる
        m.Channels[0].Meter.Take();
        m.MasterOutput.Read(master);
        Assert.True(m.Channels[0].Meter.Take() < 0.01f);
        var cue = new float[960];
        m.CueOutput.Read(cue);
        Assert.True(ChannelStrip.Peak(cue) < 0.01f);

        var other = WithFilterFx(FxTarget.Deck2);
        other.Channels[0].Source = new ArraySource(TestSignals.Sine(8000, 9600));
        var out2 = new float[9600 * 2];
        other.MasterOutput.Read(out2);
        Assert.True(TestSignals.TailPeak(out2) > 0.4f);
    }

    [Fact]
    public void マスターにかけると全体にかかる()
    {
        var m = WithFilterFx(FxTarget.Master);
        m.Channels[1].Source = new ArraySource(TestSignals.Sine(8000, 9600));
        m.Channels[1].CueOn = true;
        m.HeadphoneVolume = 1;
        var master = new float[9600 * 2];
        m.MasterOutput.Read(master);
        Assert.True(TestSignals.TailPeak(master) < 0.01f);

        // 試聴（フェーダー手前）にはマスターの FX はかからない
        var cue = new float[960];
        m.CueOutput.Read(cue);
        Assert.True(ChannelStrip.Peak(cue) > 0.4f);
    }

    [Fact]
    public void FX2もかかる()
    {
        var m = new DjMixer();
        m.Fx2.On = true;
        m.Fx2.DryWet = 1;
        m.Fx2.Targets = FxTarget.Deck4;
        m.Fx2.Slots[2].Type = FxType.Filter;
        m.Fx2.Slots[2].Amount = 1;
        m.Channels[3].Source = new ArraySource(TestSignals.Sine(8000, 9600));
        var master = new float[9600 * 2];
        m.MasterOutput.Read(master);
        Assert.True(TestSignals.TailPeak(master) < 0.01f);
    }

    [Fact]
    public void ワンタッチの種類とテンポはチャンネルに渡る()
    {
        var m = new DjMixer { ColorFx = ColorFxType.Echo, Bpm = 60 };
        m.Channels[0].Filter = 1;
        // 60BPM の 3/4 拍 = 750ms = 36000 フレーム
        var data = new float[40000 * 2];
        data[0] = 1;
        data[1] = 1;
        m.Channels[0].Source = new ArraySource(data);
        var master = new float[40000 * 2];
        m.MasterOutput.Read(master);
        int first = Array.FindIndex(master, 2, v => MathF.Abs(v) > 0.01f) / 2;
        Assert.InRange(first, 35990, 36010);
    }
}
