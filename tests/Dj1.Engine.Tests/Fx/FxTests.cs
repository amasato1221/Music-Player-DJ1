using Dj1.Engine.Fx;
using Dj1.Engine.Mixing;
using Dj1.Engine.Tests.Mixing;
using MusicSoftware.Audio.Effects;

namespace Dj1.Engine.Tests.Fx;

/// <summary>エフェクト（エフェクト テスト仕様書 T-F01〜F30）。</summary>
public class FxTests
{
    private static float Param(IEffect e, string key) => e.Parameters.First(p => p.Key == key).Value;

    [Theory]
    [InlineData(FxType.None, "なし")]
    [InlineData(FxType.Delay, "ディレイ")]
    [InlineData(FxType.Echo, "エコー")]
    [InlineData(FxType.Reverb, "リバーブ")]
    [InlineData(FxType.Flanger, "フランジャー")]
    [InlineData(FxType.Phaser, "フェイザー")]
    [InlineData(FxType.Filter, "フィルター")]
    public void 種類の名前(FxType type, string name) => Assert.Equal(name, FxCatalog.Name(type));

    [Fact]
    public void 種類の一覧と拍の選択肢()
    {
        Assert.Equal(7, FxCatalog.Types.Count);
        Assert.Equal(FxType.None, FxCatalog.Types[0]);
        Assert.Equal([0.25, 0.5, 0.75, 1, 2, 4], FxCatalog.Beats);
        Assert.Equal(1, FxCatalog.Beats[FxCatalog.DefaultBeatIndex]);
    }

    [Theory]
    [InlineData(0.25, "1/4")]
    [InlineData(0.5, "1/2")]
    [InlineData(0.75, "3/4")]
    [InlineData(1, "1")]
    [InlineData(4, "4")]
    public void 拍の表示(double beats, string text) => Assert.Equal(text, FxCatalog.BeatText(beats));

    [Theory]
    [InlineData(1, 120, 0.5)]
    [InlineData(0.5, 120, 0.25)]
    [InlineData(4, 128, 1.875)]
    [InlineData(1, 10, 1.5)]
    [InlineData(1, 1000, 0.2)]
    [InlineData(1, double.NaN, 0.5)]
    public void 拍の長さを秒にしテンポは範囲に寄せる(double beats, double bpm, double seconds) =>
        Assert.Equal(seconds, FxCatalog.BeatSeconds(beats, bpm), 6);

    [Theory]
    [InlineData(0, FxTarget.Deck1)]
    [InlineData(3, FxTarget.Deck4)]
    public void チャンネルの添字のかける先(int index, FxTarget target) => Assert.Equal(target, FxCatalog.ForChannel(index));

    [Theory]
    [InlineData(FxType.None, null)]
    [InlineData(FxType.Delay, typeof(DelayEffect))]
    [InlineData(FxType.Echo, typeof(DelayEffect))]
    [InlineData(FxType.Reverb, typeof(ReverbEffect))]
    [InlineData(FxType.Flanger, typeof(FlangerEffect))]
    [InlineData(FxType.Phaser, typeof(PhaserEffect))]
    [InlineData(FxType.Filter, typeof(FilterEffect))]
    public void 種類に合うP1のエフェクトを作る(FxType type, Type? expected) =>
        Assert.Equal(expected, FxParameterMap.Create(type)?.GetType());

    [Fact]
    public void ディレイとエコーは拍の長さを時間にしエコーのほうが長く残る()
    {
        var delay = FxParameterMap.Create(FxType.Delay)!;
        var echo = FxParameterMap.Create(FxType.Echo)!;
        FxParameterMap.Apply(delay, FxType.Delay, 1, 0.5);
        FxParameterMap.Apply(echo, FxType.Echo, 1, 0.5);
        Assert.Equal(500, Param(delay, "time"));
        Assert.Equal(60, Param(delay, "feedback"));
        Assert.Equal(90, Param(echo, "feedback"));
        Assert.Equal(100, Param(echo, "mix"));
        FxParameterMap.Apply(delay, FxType.Delay, 0, 5);
        Assert.Equal(DelayEffect.MaxDelayMs, Param(delay, "time"));
        Assert.Equal(10, Param(delay, "feedback"));
    }

    [Theory]
    [InlineData(0.0, 30, 0.5)]
    [InlineData(1.0, 100, 6)]
    [InlineData(double.NaN, 30, 0.5)]
    [InlineData(2.0, 100, 6)]
    public void リバーブはつまみで大きさと残響時間を変える(double amount, float size, float decay)
    {
        var e = FxParameterMap.Create(FxType.Reverb)!;
        FxParameterMap.Apply(e, FxType.Reverb, amount, 0.5);
        Assert.Equal(size, Param(e, "size"), 3);
        Assert.Equal(decay, Param(e, "decay"), 3);
    }

    [Theory]
    [InlineData(FxType.Flanger)]
    [InlineData(FxType.Phaser)]
    public void フランジャーとフェイザーはゆれ1周を拍の4倍にする(FxType type)
    {
        var e = FxParameterMap.Create(type)!;
        FxParameterMap.Apply(e, type, 0.5, 0.5);
        Assert.Equal(0.5f, Param(e, "rate"), 4);
        Assert.Equal(55f, Param(e, "feedback"), 3);
        Assert.Equal(50f, Param(e, "mix"));
    }

    [Theory]
    [InlineData(0.0, 20000f)]
    [InlineData(1.0, 200f)]
    [InlineData(0.5, 2000f)]
    public void フィルターはつまみで周波数を下げる(double amount, float hz)
    {
        var e = FxParameterMap.Create(FxType.Filter)!;
        FxParameterMap.Apply(e, FxType.Filter, amount, 0.5);
        Assert.Equal(hz, Param(e, "freq"), 0);
        Assert.Equal(0, Param(e, "type"));
    }

    [Fact]
    public void なしのときは何も変えない()
    {
        var e = new DelayEffect();
        FxParameterMap.Apply(e, FxType.None, 1, 1);
        Assert.Equal(350, Param(e, "time"));
    }

    [Fact]
    public void 枠は種類を変えるとかける先ごとに別のエフェクトを作る()
    {
        var slot = new FxSlot();
        Assert.Equal(FxType.None, slot.Type);
        Assert.All(slot.Effects, e => Assert.Null(e));
        slot.Type = FxType.Reverb;
        Assert.Equal(FxSlot.TargetCount, slot.Effects.Distinct().Count());
        Assert.All(slot.Effects, e => Assert.IsType<ReverbEffect>(e));
        var before = slot.Effects;
        slot.Type = FxType.Reverb;
        Assert.Same(before, slot.Effects);
        slot.Type = (FxType)99;
        Assert.Equal(FxType.None, slot.Type);
        Assert.All(slot.Effects, e => Assert.Null(e));
    }

    [Fact]
    public void 枠のつまみの範囲外とNaNを丸める()
    {
        var slot = new FxSlot();
        Assert.Equal(0.5f, slot.Amount);
        slot.Amount = 3;
        Assert.Equal(1f, slot.Amount);
        slot.Amount = -1;
        Assert.Equal(0f, slot.Amount);
        slot.Amount = float.NaN;
        Assert.Equal(0f, slot.Amount);
    }

    [Fact]
    public void 枠がなしなら音を変えずResetしても落ちない()
    {
        var slot = new FxSlot();
        float[] buf = [0.5f, 0.5f];
        slot.Process(0, buf, 0.5);
        slot.Reset(0);
        Assert.Equal([0.5f, 0.5f], buf);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void 系統の番号は1か2(int number) => Assert.Throws<ArgumentOutOfRangeException>(() => new FxUnit(number));

    [Fact]
    public void 系統の初期値と範囲外を丸める()
    {
        var u = new FxUnit(2);
        Assert.Equal(2, u.Number);
        Assert.Equal(3, u.Slots.Count);
        Assert.False(u.On);
        Assert.Equal(0.5f, u.DryWet);
        Assert.Equal(1, u.Beats);
        Assert.Equal(FxTarget.None, u.Targets);
        u.DryWet = 2;
        Assert.Equal(1f, u.DryWet);
        u.DryWet = float.NaN;
        Assert.Equal(0f, u.DryWet);
        u.BeatIndex = -1;
        Assert.Equal(0, u.BeatIndex);
        u.BeatIndex = 99;
        Assert.Equal(5, u.BeatIndex);
        Assert.Equal(4, u.Beats);
        u.Targets = (FxTarget)0xFF;
        Assert.Equal(FxTarget.Deck1 | FxTarget.Deck2 | FxTarget.Deck3 | FxTarget.Deck4 | FxTarget.Master, u.Targets);
        u.On = true;
        Assert.True(u.On);
    }

    [Fact]
    public void かける先を1つずつ入れたり外したりする()
    {
        var u = new FxUnit(1);
        u.ToggleTarget(FxTarget.Deck2);
        u.ToggleTarget(FxTarget.Master);
        Assert.Equal(FxTarget.Deck2 | FxTarget.Master, u.Targets);
        u.ToggleTarget(FxTarget.Deck2);
        Assert.Equal(FxTarget.Master, u.Targets);
    }

    [Theory]
    // オン × かける先に含まれる の組み合わせ（複数条件網羅）
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void オフかかける先でなければ音を変えない(bool on, bool targeted)
    {
        var u = new FxUnit(1) { On = on, Targets = targeted ? FxTarget.Deck1 : FxTarget.Deck2, DryWet = 1 };
        u.Slots[0].Type = FxType.Filter;
        u.Slots[0].Amount = 1;
        var buf = TestSignals.Sine(5000, 4800);
        var copy = (float[])buf.Clone();
        u.Process(0, buf, 120);
        Assert.Equal(copy, buf);
    }

    [Fact]
    public void オンでかける先ならかかり濃さで元の音と混ぜる()
    {
        var u = new FxUnit(1) { On = true, Targets = FxTarget.Deck1, DryWet = 1 };
        u.Slots[0].Type = FxType.Filter;
        u.Slots[0].Amount = 1;
        var buf = TestSignals.Sine(5000, 9600);
        u.Process(0, buf, 120);
        Assert.True(TestSignals.TailPeak(buf) < 0.01f);

        u.DryWet = 0.5f;
        var half = TestSignals.Sine(5000, 9600);
        u.Process(0, half, 120);
        Assert.InRange(TestSignals.TailPeak(half), 0.24f, 0.26f);

        u.DryWet = 0f;
        var dry = TestSignals.Sine(5000, 480);
        var copy = (float[])dry.Clone();
        u.Process(0, dry, 120);
        Assert.Equal(copy, dry);
    }

    [Fact]
    public void ディレイは拍の長さの後にくり返す()
    {
        var u = new FxUnit(1) { On = true, Targets = FxTarget.Master, DryWet = 1, BeatIndex = 0 };
        u.Slots[0].Type = FxType.Delay;
        // 1/4 拍・120BPM = 125ms = 6000 フレーム
        var buf = new float[8000 * 2];
        buf[0] = 1f;
        buf[1] = 1f;
        u.Process(4, buf, 120);
        int first = Array.FindIndex(buf, 2, v => MathF.Abs(v) > 0.01f) / 2;
        Assert.InRange(first, 5990, 6010);
    }

    [Fact]
    public void 枠は3つ直列にかかる()
    {
        var u = new FxUnit(1) { On = true, Targets = FxTarget.Deck3, DryWet = 1 };
        u.Slots[1].Type = FxType.Filter;
        u.Slots[1].Amount = 1;
        u.Slots[2].Type = FxType.Reverb;
        var buf = TestSignals.Sine(8000, 9600);
        u.Process(2, buf, 120);
        Assert.True(TestSignals.TailPeak(buf) < 0.05f);
    }

    [Fact]
    public void オフからオンにすると前の残響を消して始める()
    {
        var u = new FxUnit(1) { On = true, Targets = FxTarget.Deck1, DryWet = 1 };
        u.Slots[0].Type = FxType.Echo;
        u.Slots[0].Amount = 1;
        var loud = TestSignals.Sine(440, 4800);
        u.Process(0, loud, 120);
        u.On = false;
        u.Process(0, new float[960], 120);
        u.On = true;
        var silent = new float[48000];
        u.Process(0, silent, 120);
        Assert.All(silent, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void オンのまま続けると残響が残る()
    {
        var u = new FxUnit(1) { On = true, Targets = FxTarget.Deck1, DryWet = 1 };
        u.Slots[0].Type = FxType.Echo;
        u.Process(0, TestSignals.Sine(440, 4800), 120);
        var next = new float[48000];
        u.Process(0, next, 120);
        Assert.Contains(next, v => v != 0f);
    }

    [Fact]
    public void ワンタッチのフィルターは中央で素通しし左でこもる()
    {
        var c = new ColorFx(48000);
        var buf = TestSignals.Sine(5000, 480);
        var copy = (float[])buf.Clone();
        c.Process(buf, ColorFxType.Filter, 0, 120);
        Assert.Equal(copy, buf);
        var low = TestSignals.Sine(5000, 9600);
        c.Process(low, ColorFxType.Filter, -1, 120);
        Assert.True(TestSignals.TailPeak(low) < 0.01f);
        Assert.Equal(-1, c.FilterUnit.Kind);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1f)]
    public void ワンタッチのエコーは回すと3_4拍後にくり返す(float value)
    {
        var c = new ColorFx(48000);
        // 120BPM の 3/4 拍 = 375ms = 18000 フレーム
        var buf = new float[20000 * 2];
        buf[0] = 1f;
        buf[1] = 1f;
        c.Process(buf, ColorFxType.Echo, value, 120);
        int first = Array.FindIndex(buf, 2, v => MathF.Abs(v) > 0.01f) / 2;
        Assert.InRange(first, 17990, 18010);
    }

    [Fact]
    public void ワンタッチのエコーは中央で素通しし戻して回し直すと残響を消す()
    {
        var c = new ColorFx(48000);
        c.Process(TestSignals.Sine(440, 9600), ColorFxType.Echo, 1, 120);
        var mid = TestSignals.Sine(440, 480);
        var copy = (float[])mid.Clone();
        c.Process(mid, ColorFxType.Echo, 0, 120);
        Assert.Equal(copy, mid);
        var silent = new float[30000];
        c.Process(silent, ColorFxType.Echo, 1, 120);
        Assert.All(silent, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void ワンタッチのエコーは回したまま続けると残る()
    {
        var c = new ColorFx(48000);
        c.Process(TestSignals.Sine(440, 9600), ColorFxType.Echo, 1, 120);
        var next = new float[48000];
        c.Process(next, ColorFxType.Echo, 1, 120);
        Assert.Contains(next, v => v != 0f);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1f)]
    [InlineData(-0.1f)]
    [InlineData(0.1f)]
    public void ワンタッチのノイズは回すとノイズを足す(float value)
    {
        var c = new ColorFx(48000);
        var buf = new float[9600];
        c.Process(buf, ColorFxType.Noise, value, 120);
        float peak = ChannelStrip.Peak(buf);
        Assert.True(peak > 0.001f);
        Assert.True(peak < ColorFx.NoiseMaxLevel * 2);
    }

    [Fact]
    public void ワンタッチのノイズは中央で何も足さない()
    {
        var c = new ColorFx(48000);
        var buf = new float[960];
        c.Process(buf, ColorFxType.Noise, 0, 120);
        Assert.All(buf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void ワンタッチの種類を変えると前の状態を消す()
    {
        var c = new ColorFx(48000);
        c.Process(TestSignals.Sine(440, 960), ColorFxType.Filter, -1, 120);
        Assert.Equal(-1, c.FilterUnit.Kind);
        c.Process(new float[96], ColorFxType.Noise, 0, 120);
        Assert.Equal(0, c.FilterUnit.Kind);
        c.Process(TestSignals.Sine(440, 9600), ColorFxType.Echo, 1, 120);
        c.Process(new float[96], ColorFxType.Filter, 0, 120);
        var silent = new float[30000];
        c.Process(silent, ColorFxType.Echo, 1, 120);
        Assert.All(silent, v => Assert.Equal(0f, v));
    }
}
