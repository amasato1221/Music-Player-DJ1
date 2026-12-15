using Dj1.Engine.Mixing;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>ミキサー全体（ミキサー テスト仕様書 T-M37〜M50）。</summary>
public class DjMixerTests
{
    private static float[] ReadMaster(DjMixer m, int samples = 8)
    {
        var buf = new float[samples];
        Assert.Equal(samples, m.MasterOutput.Read(buf));
        return buf;
    }

    private static float[] ReadCue(DjMixer m, int samples = 8)
    {
        var buf = new float[samples];
        m.CueOutput.Read(buf);
        return buf;
    }

    [Fact]
    public void チャンネルは4本で番号順()
    {
        var m = new DjMixer();
        Assert.Equal([1, 2, 3, 4], m.Channels.Select(c => c.Number));
        Assert.Equal(DjEngine.MixFormat, m.MasterOutput.WaveFormat);
        Assert.Equal(DjEngine.MixFormat, m.CueOutput.WaveFormat);
    }

    [Fact]
    public void 何もつながっていなければマスターも試聴も無音()
    {
        var m = new DjMixer();
        Assert.All(ReadMaster(m), v => Assert.Equal(0f, v));
        Assert.All(ReadCue(m), v => Assert.Equal(0f, v));
        Assert.Equal(0f, m.MasterMeterLeft.Take());
    }

    [Fact]
    public void つないだ音がマスターに出て各つなぎ先は1回だけ読まれる()
    {
        var m = new DjMixer();
        var a = new ConstantSource(0.2f);
        var b = new ConstantSource(0.1f);
        m.Channels[0].Source = a;
        m.Channels[3].Source = b;
        Assert.All(ReadMaster(m), v => Assert.Equal(0.3f, v, 5));
        Assert.Equal(1, a.Reads);
        Assert.Equal(1, b.Reads);
        Assert.Equal(0.3f, m.MasterMeterLeft.Take(), 5);
        Assert.Equal(0.3f, m.MasterMeterRight.Take(), 5);
        Assert.Equal(0.2f, m.Channels[0].Meter.Take(), 5);
    }

    [Fact]
    public void メーターは左右を別に測る()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ArraySource([0.1f, 0.4f, 0.2f, 0.3f]);
        ReadMaster(m, 4);
        Assert.Equal(0.2f, m.MasterMeterLeft.Take(), 5);
        Assert.Equal(0.4f, m.MasterMeterRight.Take(), 5);
    }

    [Fact]
    public void クロスフェーダーをBに寄せきるとAのチャンネルは消えThruは残る()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        m.Channels[0].Side = CrossfaderSide.A;
        m.Channels[1].Source = new ConstantSource(0.1f);
        m.Channels[1].Side = CrossfaderSide.Thru;
        m.Crossfader.Position = 1f;
        ReadMaster(m);
        Assert.All(ReadMaster(m), v => Assert.Equal(0.1f, v, 5));
    }

    [Fact]
    public void マスター音量は2乗のカーブで変わると少しずつ動く()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.4f);
        ReadMaster(m);
        m.MasterVolume = 0.5f;
        var ramp = ReadMaster(m);
        Assert.True(ramp[0] < 0.4f && ramp[0] > 0.1f);
        Assert.All(ReadMaster(m), v => Assert.Equal(0.1f, v, 5));
    }

    [Fact]
    public void 大きすぎる音はリミッターで抑える()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.9f);
        m.Channels[1].Source = new ConstantSource(0.9f);
        Assert.All(ReadMaster(m, 960), v => Assert.True(v <= PeakLimiter.Ceiling + 1e-6f));
        Assert.True(m.LimiterReduction.Take() > 0.4f);
    }

    [Fact]
    public void 試聴はフェーダーの手前の音で混ぜ具合0なら試聴だけ()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        m.Channels[0].CueOn = true;
        m.Channels[0].Volume = 0f;
        m.Channels[1].Source = new ConstantSource(0.1f);
        m.HeadphoneVolume = 1f;
        var master = ReadMaster(m);
        Assert.All(master, v => Assert.Equal(0.1f, v, 5));
        Assert.All(ReadCue(m), v => Assert.Equal(0.2f, v, 5));
    }

    [Fact]
    public void 混ぜ具合1ならマスターだけでヘッドホン音量を掛ける()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        m.Channels[0].CueOn = true;
        m.Channels[1].Source = new ConstantSource(0.4f);
        m.CueMix = 1f;
        m.HeadphoneVolume = 0.5f;
        ReadMaster(m);
        Assert.All(ReadCue(m), v => Assert.Equal(0.6f * 0.25f, v, 5));
    }

    [Fact]
    public void 試聴ボタンが1つもなく混ぜ具合0なら試聴は無音()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        m.HeadphoneVolume = 1f;
        ReadMaster(m);
        Assert.All(ReadCue(m), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 試聴は1を超えない()
    {
        var m = new DjMixer();
        foreach (var c in m.Channels)
        {
            c.Source = new ConstantSource(0.9f);
            c.CueOn = true;
            c.GainKnob = 1f;
        }

        m.HeadphoneVolume = 1f;
        ReadMaster(m);
        ReadMaster(m);
        Assert.All(ReadCue(m), v => Assert.Equal(1f, v));
    }

    [Fact]
    public void 奇数の長さでも最後は0にして長さ分返す()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        var buf = new float[5];
        Array.Fill(buf, 9f);
        Assert.Equal(5, m.MasterOutput.Read(buf));
        Assert.Equal(0f, buf[4]);
        Assert.Equal(0.2f, buf[0], 5);
    }

    [Fact]
    public void 長い読み出しのあとに短い読み出しをしても動く()
    {
        var m = new DjMixer();
        m.Channels[0].Source = new ConstantSource(0.2f);
        ReadMaster(m, 960);
        Assert.All(ReadMaster(m, 4), v => Assert.Equal(0.2f, v, 5));
    }

    [Fact]
    public void 音量と混ぜ具合の範囲外とNaNを丸める()
    {
        var m = new DjMixer();
        Assert.Equal(1f, m.MasterVolume);
        Assert.Equal(0f, m.CueMix);
        Assert.Equal(0.8f, m.HeadphoneVolume);
        m.MasterVolume = 2f;
        m.CueMix = -1f;
        m.HeadphoneVolume = float.NaN;
        Assert.Equal(1f, m.MasterVolume);
        Assert.Equal(0f, m.CueMix);
        Assert.Equal(0f, m.HeadphoneVolume);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(60, 60)]
    [InlineData(5000, DjMixer.CueCapacityMs)]
    public void 試聴の遅れの上限を変えられる(int ms, int expected)
    {
        var m = new DjMixer { CueLatencyMs = ms };
        Assert.Equal(expected, m.CueLatencyMs);
        Assert.Equal(expected * 48, m.CueRing.MaxLatencyFrames);
    }

    [Fact]
    public void 試聴の遅れの既定は60ミリ秒() => Assert.Equal(DjMixer.DefaultCueLatencyMs, new DjMixer().CueLatencyMs);
}
