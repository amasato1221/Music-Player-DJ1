using System.ComponentModel;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using NAudio.Wave;

namespace Dj1.ViewModels.Tests;

/// <summary>ミキサー欄の中身（ミキサー テスト仕様書 T-MV01〜MV20）。</summary>
public class MixerViewModelTests
{
    private readonly DjMixer _mixer = new();

    private static List<string?> Watch(INotifyPropertyChanged vm)
    {
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Theory]
    [InlineData(float.NegativeInfinity, "-∞ dB")]
    [InlineData(0f, "0.0 dB")]
    [InlineData(-0.04f, "0.0 dB")]
    [InlineData(3f, "+3.0 dB")]
    [InlineData(-12.04f, "-12.0 dB")]
    public void dBの表示(float db, string expected) => Assert.Equal(expected, MixerFormat.Db(db));

    [Theory]
    [InlineData(0.0, "カット")]
    [InlineData(0.5, "0.0 dB")]
    [InlineData(1.0, "+6.0 dB")]
    public void EQの表示(double knob, string expected) => Assert.Equal(expected, MixerFormat.Eq(knob));

    [Theory]
    [InlineData(0.0, "素通し")]
    [InlineData(-1.0, "ローパス 60Hz")]
    [InlineData(1.0, "ハイパス 8.0kHz")]
    [InlineData(-0.02, "ローパス 20.0kHz")]
    public void フィルターの表示(double value, string expected) => Assert.Equal(expected, MixerFormat.Filter(value));

    [Theory]
    [InlineData(999.4f, "999Hz")]
    [InlineData(1000f, "1.0kHz")]
    public void 周波数の表示(float hz, string expected) => Assert.Equal(expected, MixerFormat.Hz(hz));

    [Fact]
    public void メーターは上がるときはすぐ下がるときはゆっくり()
    {
        Assert.Equal(1.0, MixerFormat.NextMeter(0, 1f), 5);
        Assert.Equal(1.0 - MixerFormat.MeterFall, MixerFormat.NextMeter(1.0, 0f), 5);
        Assert.Equal(0.0, MixerFormat.NextMeter(0.01, 0f), 5);
        Assert.Equal(0.5, MixerFormat.NextMeter(0.5, 0.0316228f), 3);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MixerViewModel(null!));
        Assert.Throws<ArgumentNullException>(() => new MixerChannelViewModel(null!));
    }

    [Fact]
    public void チャンネルは4本でエンジンの値を表示する()
    {
        _mixer.Channels[2].Volume = 0.3f;
        var vm = new MixerViewModel(_mixer);
        Assert.Equal([1, 2, 3, 4], vm.Channels.Select(c => c.Number));
        Assert.Same(vm.Channels[0], vm.Channel1);
        Assert.Same(vm.Channels[1], vm.Channel2);
        Assert.Same(vm.Channels[2], vm.Channel3);
        Assert.Same(vm.Channels[3], vm.Channel4);
        Assert.Equal(0.3, vm.Channel3.Volume, 5);
        Assert.Equal("チャンネル 3", vm.Channel3.AccessibleName);
        Assert.True(vm.Channel3.IsVisible);
        Assert.True(vm.ShowKnobs);
    }

    [Fact]
    public void つまみを動かすとエンジンに書き値と表示の変化を知らせる()
    {
        var ch = new MixerViewModel(_mixer).Channel1;
        var names = Watch(ch);
        ch.Gain = 1;
        ch.High = 0;
        ch.Mid = 1;
        ch.Low = 0.25;
        ch.Filter = 1;
        ch.Volume = 0.4;
        var s = _mixer.Channels[0];
        Assert.Equal((1f, 0f, 1f, 0.25f, 1f, 0.4f), (s.GainKnob, s.HighKnob, s.MidKnob, s.LowKnob, s.Filter, s.Volume));
        Assert.Equal(
            ["Gain", "GainText", "High", "HighText", "Mid", "MidText", "Low", "LowText", "Filter", "FilterText", "Volume"],
            names);
        Assert.Equal("+12.0 dB", ch.GainText);
        Assert.Equal("カット", ch.HighText);
        Assert.Equal("+6.0 dB", ch.MidText);
        Assert.Equal("-12.0 dB", ch.LowText);
        Assert.Equal("ハイパス 8.0kHz", ch.FilterText);
        Assert.Equal(1, ch.Gain);
        Assert.Equal(0, ch.High);
        Assert.Equal(1, ch.Mid);
        Assert.Equal(0.25, ch.Low);
        Assert.Equal(1, ch.Filter);
    }

    [Fact]
    public void 同じ値や範囲外で変わらない値では知らせない()
    {
        var ch = new MixerViewModel(_mixer).Channel1;
        ch.Gain = 1;
        ch.Volume = 1;
        var names = Watch(ch);
        ch.Gain = 1;
        ch.Gain = 5;
        ch.Volume = 3;
        ch.CueOn = false;
        ch.Side = CrossfaderSide.Thru;
        Assert.Empty(names);
    }

    [Fact]
    public void 試聴と割り当てを変えると知らせる()
    {
        var ch = new MixerViewModel(_mixer).Channel2;
        var names = Watch(ch);
        ch.ToggleCueCommand.Execute(null);
        Assert.True(ch.CueOn);
        Assert.True(_mixer.Channels[1].CueOn);
        ch.Side = CrossfaderSide.A;
        Assert.Equal(["CueOn", "Side", "IsSideA", "IsSideThru", "IsSideB", "SideText"], names);
        Assert.Equal(CrossfaderSide.A, _mixer.Channels[1].Side);
    }

    [Theory]
    [InlineData(CrossfaderSide.A, "A", true, false, false)]
    [InlineData(CrossfaderSide.Thru, "THRU", false, true, false)]
    [InlineData(CrossfaderSide.B, "B", false, false, true)]
    public void 割り当ての表示(CrossfaderSide side, string text, bool a, bool thru, bool b)
    {
        var ch = new MixerViewModel(_mixer).Channel1;
        ch.Side = side;
        Assert.Equal((text, a, thru, b), (ch.SideText, ch.IsSideA, ch.IsSideThru, ch.IsSideB));
    }

    [Fact]
    public void 割り当てのボタンはA_THRU_Bの順に回る()
    {
        var ch = new MixerViewModel(_mixer).Channel1;
        ch.CycleSideCommand.Execute(null);
        Assert.Equal(CrossfaderSide.B, ch.Side);
        ch.CycleSideCommand.Execute(null);
        Assert.Equal(CrossfaderSide.A, ch.Side);
        ch.CycleSideCommand.Execute(null);
        Assert.Equal(CrossfaderSide.Thru, ch.Side);
    }

    public static TheoryData<object?, bool, CrossfaderSide> SideParameters => new()
    {
        { "A", true, CrossfaderSide.A },
        { "B", true, CrossfaderSide.B },
        { CrossfaderSide.Thru, true, CrossfaderSide.Thru },
        { "X", false, CrossfaderSide.Thru },
        { "9", false, CrossfaderSide.Thru },
        { (CrossfaderSide)9, false, CrossfaderSide.Thru },
        { null, false, CrossfaderSide.Thru },
        { 1, false, CrossfaderSide.Thru },
    };

    [Theory]
    [MemberData(nameof(SideParameters))]
    public void 割り当ての引数を読む(object? parameter, bool ok, CrossfaderSide expected)
    {
        Assert.Equal(ok, MixerChannelViewModel.TryParseSide(parameter, out var side));
        Assert.Equal(expected, side);
        var ch = new MixerViewModel(_mixer).Channel1;
        ch.Side = CrossfaderSide.B;
        Assert.Equal(ok, ch.SetSideCommand.CanExecute(parameter));
        if (ok)
        {
            ch.SetSideCommand.Execute(parameter);
            Assert.Equal(expected, ch.Side);
        }
    }

    [Fact]
    public void マスターと試聴とクロスフェーダーを動かすとエンジンに書き知らせる()
    {
        var vm = new MixerViewModel(_mixer);
        var names = Watch(vm);
        vm.Crossfader = -0.5;
        vm.MasterVolume = 0.7;
        vm.CueMix = 0.3;
        vm.HeadphoneVolume = 0.9;
        vm.Crossfader = -0.5;
        vm.MasterVolume = 0.7;
        vm.CueMix = 0.3;
        vm.HeadphoneVolume = 0.9;
        Assert.Equal(["Crossfader", "MasterVolume", "CueMix", "HeadphoneVolume"], names);
        Assert.Equal((-0.5f, 0.7f, 0.3f, 0.9f), (_mixer.Crossfader.Position, _mixer.MasterVolume, _mixer.CueMix, _mixer.HeadphoneVolume));
        Assert.Equal(-0.5, vm.Crossfader, 5);
        Assert.Equal(0.7, vm.MasterVolume, 5);
        Assert.Equal(0.3, vm.CueMix, 5);
        Assert.Equal(0.9, vm.HeadphoneVolume, 5);
    }

    [Theory]
    [InlineData(CrossfaderCurve.Smooth, "なめらか", true, false, false)]
    [InlineData(CrossfaderCurve.Standard, "標準", false, true, false)]
    [InlineData(CrossfaderCurve.Sharp, "急", false, false, true)]
    public void カーブの表示(CrossfaderCurve curve, string text, bool smooth, bool standard, bool sharp)
    {
        var vm = new MixerViewModel(_mixer) { Curve = curve };
        Assert.Equal((text, smooth, standard, sharp), (vm.CurveText, vm.IsSmoothCurve, vm.IsStandardCurve, vm.IsSharpCurve));
        Assert.Equal(curve, _mixer.Crossfader.Curve);
    }

    [Fact]
    public void カーブを変えると知らせ同じなら知らせない()
    {
        var vm = new MixerViewModel(_mixer);
        var names = Watch(vm);
        vm.Curve = CrossfaderCurve.Standard;
        Assert.Empty(names);
        vm.Curve = CrossfaderCurve.Smooth;
        Assert.Equal(["Curve", "IsSmoothCurve", "IsStandardCurve", "IsSharpCurve", "CurveText"], names);
    }

    [Fact]
    public void カーブのボタンはなめらか_標準_急の順に回る()
    {
        var vm = new MixerViewModel(_mixer);
        vm.CycleCurveCommand.Execute(null);
        Assert.Equal(CrossfaderCurve.Sharp, vm.Curve);
        vm.CycleCurveCommand.Execute(null);
        Assert.Equal(CrossfaderCurve.Smooth, vm.Curve);
        vm.CycleCurveCommand.Execute(null);
        Assert.Equal(CrossfaderCurve.Standard, vm.Curve);
    }

    public static TheoryData<object?, bool, CrossfaderCurve> CurveParameters => new()
    {
        { "Smooth", true, CrossfaderCurve.Smooth },
        { CrossfaderCurve.Sharp, true, CrossfaderCurve.Sharp },
        { "smooth", false, CrossfaderCurve.Standard },
        { "5", false, CrossfaderCurve.Standard },
        { (CrossfaderCurve)5, false, CrossfaderCurve.Standard },
        { null, false, CrossfaderCurve.Standard },
    };

    [Theory]
    [MemberData(nameof(CurveParameters))]
    public void カーブの引数を読む(object? parameter, bool ok, CrossfaderCurve expected)
    {
        Assert.Equal(ok, MixerViewModel.TryParseCurve(parameter, out var curve));
        Assert.Equal(expected, curve);
        var vm = new MixerViewModel(_mixer);
        Assert.Equal(ok, vm.SetCurveCommand.CanExecute(parameter));
        if (ok)
        {
            vm.SetCurveCommand.Execute(parameter);
            Assert.Equal(expected, vm.Curve);
        }
    }

    [Fact]
    public void メーターを進めるとエンジンの最大値を読みリミッターの動作を出す()
    {
        var vm = new MixerViewModel(_mixer);
        _mixer.Channels[0].Source = new Constant(0.9f);
        _mixer.Channels[1].Source = new Constant(0.9f);
        _mixer.MasterOutput.Read(new float[960]);
        vm.RefreshMeters();
        Assert.True(vm.Channel1.Meter > 0.9);
        Assert.True(vm.MasterMeterLeft > 0.9);
        Assert.True(vm.MasterMeterRight > 0.9);
        Assert.True(vm.IsLimiting);
        Assert.Equal(0, vm.Channel3.Meter);

        // 音がなくなるとメーターはゆっくり下がる。リミッターは戻りきるまで（約 1 秒）表示を残す
        _mixer.Channels[0].Source = null;
        _mixer.Channels[1].Source = null;
        _mixer.MasterOutput.Read(new float[960]);
        vm.RefreshMeters();
        Assert.True(vm.Channel1.Meter > 0.9 - MixerFormat.MeterFall - 0.01);
        Assert.True(vm.IsLimiting);
        _mixer.MasterOutput.Read(new float[96000]);
        vm.RefreshMeters();
        _mixer.MasterOutput.Read(new float[960]);
        vm.RefreshMeters();
        Assert.False(vm.IsLimiting);
    }

    [Theory]
    [InlineData(2, new[] { true, true, false, false })]
    [InlineData(4, new[] { true, true, true, true })]
    public void デッキの数に合わせてチャンネルを隠す(int count, bool[] expected)
    {
        var vm = new MixerViewModel(_mixer);
        vm.ApplyDeckCount(count);
        Assert.Equal(expected, vm.Channels.Select(c => c.IsVisible));
    }

    [Fact]
    public void メイン画面は2デッキでチャンネル3と4を隠し4デッキで出す()
    {
        var settings = new Dj1Settings();
        var main = new MainViewModel(settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch), _mixer);
        Assert.Equal([true, true, false, false], main.Mixer.Channels.Select(c => c.IsVisible));
        main.DeckCount = DeckCount.Four;
        Assert.All(main.Mixer.Channels, c => Assert.True(c.IsVisible));
        main.Mixer.Channel1.Volume = 0.5;
        Assert.Equal(0.5f, _mixer.Channels[0].Volume);
    }

    [Theory]
    [InlineData(ScreenLayout.Standard, true)]
    [InlineData(ScreenLayout.Waveform, true)]
    [InlineData(ScreenLayout.Library, false)]
    public void ライブラリ大の並びではつまみを隠す(ScreenLayout layout, bool show)
    {
        var settings = new Dj1Settings();
        settings.Display.Layout = layout;
        var main = new MainViewModel(settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch));
        Assert.Equal(show, main.Mixer.ShowKnobs);
        main.Layout = layout == ScreenLayout.Library ? ScreenLayout.Standard : ScreenLayout.Library;
        Assert.Equal(!show, main.Mixer.ShowKnobs);
    }

    private sealed class Constant(float value) : ISampleProvider
    {
        public WaveFormat WaveFormat => DjEngine.MixFormat;

        public int Read(Span<float> buffer)
        {
            buffer.Fill(value);
            return buffer.Length;
        }
    }
}
