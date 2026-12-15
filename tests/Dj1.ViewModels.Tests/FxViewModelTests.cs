using System.ComponentModel;
using Dj1.Engine.Fx;
using Dj1.Engine.Mixing;

namespace Dj1.ViewModels.Tests;

/// <summary>FX の帯の中身（エフェクト テスト仕様書 T-FV01〜FV14）。</summary>
public class FxViewModelTests
{
    private readonly DjMixer _mixer = new();

    private static List<string?> Watch(INotifyPropertyChanged vm)
    {
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new FxUnitViewModel(null!));
        Assert.Throws<ArgumentNullException>(() => new FxSlotViewModel(null!, 1, 1));
    }

    [Fact]
    public void 種類の選択肢は名前付きで7つ()
    {
        Assert.Equal(7, FxTypeOption.All.Count);
        Assert.Equal("エコー", FxTypeOption.All.First(o => o.Type == FxType.Echo).ToString());
    }

    [Fact]
    public void 系統と枠の初期表示()
    {
        var vm = new MixerViewModel(_mixer);
        Assert.Equal("FX1", vm.Fx1.Title);
        Assert.Equal("FX2", vm.Fx2.Title);
        Assert.Equal(3, vm.Fx1.Slots.Count);
        Assert.Equal("FX2 の 3 つ目", vm.Fx2.Slots[2].AccessibleName);
        var slot = vm.Fx1.Slots[0];
        Assert.Same(FxTypeOption.All, slot.Options);
        Assert.Equal(FxType.None, slot.Selected!.Type);
        Assert.False(slot.IsActive);
        Assert.Equal(0.5, slot.Amount);
        Assert.Equal("1 拍", vm.Fx1.BeatText);
        Assert.False(vm.Fx1.On);
        Assert.Equal(0.5, vm.Fx1.DryWet);
    }

    [Fact]
    public void 種類を選ぶとエンジンに書き知らせる()
    {
        var slot = new MixerViewModel(_mixer).Fx1.Slots[1];
        var names = Watch(slot);
        slot.Selected = FxTypeOption.All.First(o => o.Type == FxType.Reverb);
        Assert.Equal(FxType.Reverb, _mixer.Fx1.Slots[1].Type);
        Assert.True(slot.IsActive);
        Assert.Equal(["Selected", "IsActive"], names);
        names.Clear();
        slot.Selected = FxTypeOption.All.First(o => o.Type == FxType.Reverb);
        slot.Selected = null;
        Assert.Empty(names);
        Assert.Equal(FxType.Reverb, _mixer.Fx1.Slots[1].Type);
    }

    [Fact]
    public void 枠のつまみは変わったときだけ知らせる()
    {
        var slot = new MixerViewModel(_mixer).Fx2.Slots[0];
        var names = Watch(slot);
        slot.Amount = 0.8;
        slot.Amount = 0.8;
        slot.Amount = 1;
        slot.Amount = 5;
        Assert.Equal(["Amount", "Amount"], names);
        Assert.Equal(1f, _mixer.Fx2.Slots[0].Amount);
    }

    [Fact]
    public void オンと濃さは変わったときだけ知らせる()
    {
        var fx = new MixerViewModel(_mixer).Fx1;
        var names = Watch(fx);
        fx.ToggleOnCommand.Execute(null);
        fx.On = true;
        fx.DryWet = 0.7;
        fx.DryWet = 0.7;
        Assert.Equal(["On", "DryWet"], names);
        Assert.True(_mixer.Fx1.On);
        Assert.Equal(0.7f, _mixer.Fx1.DryWet);
    }

    [Fact]
    public void 拍のボタンは端で押せなくなる()
    {
        var fx = new MixerViewModel(_mixer).Fx1;
        var names = Watch(fx);
        int changed = 0;
        fx.BeatUpCommand.CanExecuteChanged += (_, _) => changed++;
        fx.BeatDownCommand.Execute(null);
        Assert.Equal("3/4 拍", fx.BeatText);
        Assert.Equal(["BeatIndex", "BeatText"], names);
        Assert.Equal(1, changed);
        fx.BeatIndex = 0;
        Assert.False(fx.BeatDownCommand.CanExecute(null));
        Assert.True(fx.BeatUpCommand.CanExecute(null));
        fx.BeatIndex = 5;
        Assert.False(fx.BeatUpCommand.CanExecute(null));
        Assert.True(fx.BeatDownCommand.CanExecute(null));
        Assert.Equal("4 拍", fx.BeatText);
        names.Clear();
        fx.BeatIndex = 9;
        Assert.Empty(names);
        fx.BeatUpCommand.Execute(null);
        Assert.Equal(5, _mixer.Fx1.BeatIndex);
    }

    [Theory]
    [InlineData("1", FxTarget.Deck1)]
    [InlineData("2", FxTarget.Deck2)]
    [InlineData("3", FxTarget.Deck3)]
    [InlineData("4", FxTarget.Deck4)]
    [InlineData("M", FxTarget.Master)]
    public void かける先のボタンで入れたり外したりする(string parameter, FxTarget target)
    {
        var fx = new MixerViewModel(_mixer).Fx2;
        var names = Watch(fx);
        Assert.True(fx.ToggleTargetCommand.CanExecute(parameter));
        fx.ToggleTargetCommand.Execute(parameter);
        Assert.Equal(target, _mixer.Fx2.Targets);
        Assert.Equal(
            [target == FxTarget.Deck1, target == FxTarget.Deck2, target == FxTarget.Deck3, target == FxTarget.Deck4, target == FxTarget.Master],
            [fx.IsDeck1Target, fx.IsDeck2Target, fx.IsDeck3Target, fx.IsDeck4Target, fx.IsMasterTarget]);
        Assert.Equal(["IsDeck1Target", "IsDeck2Target", "IsDeck3Target", "IsDeck4Target", "IsMasterTarget"], names);
        fx.ToggleTargetCommand.Execute(parameter);
        Assert.Equal(FxTarget.None, _mixer.Fx2.Targets);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("m")]
    [InlineData(null)]
    [InlineData(1)]
    public void かける先の引数が違えば押せない(object? parameter)
    {
        var fx = new MixerViewModel(_mixer).Fx1;
        Assert.False(fx.ToggleTargetCommand.CanExecute(parameter));
        Assert.False(FxUnitViewModel.TryParseTarget(parameter, out var target));
        Assert.Equal(FxTarget.None, target);
    }

    [Theory]
    [InlineData(ColorFxType.Filter, 0.0, "素通し")]
    [InlineData(ColorFxType.Filter, -1.0, "ローパス 60Hz")]
    [InlineData(ColorFxType.Echo, 0.0, "素通し")]
    [InlineData(ColorFxType.Echo, -0.4, "エコー 40%")]
    [InlineData(ColorFxType.Noise, 1.0, "ノイズ 100%")]
    [InlineData(ColorFxType.Noise, 3.0, "ノイズ 100%")]
    public void ワンタッチのつまみの表示(ColorFxType type, double value, string text) =>
        Assert.Equal(text, MixerFormat.Color(type, value));

    [Theory]
    [InlineData(ColorFxType.Filter, "フィルター")]
    [InlineData(ColorFxType.Echo, "エコー")]
    [InlineData(ColorFxType.Noise, "ノイズ")]
    public void ワンタッチの名前(ColorFxType type, string name) => Assert.Equal(name, MixerFormat.ColorName(type));

    [Fact]
    public void ワンタッチの種類を回すとチャンネルの名前と表示が変わる()
    {
        var vm = new MixerViewModel(_mixer);
        var ch = vm.Channel1;
        ch.Filter = 0.5;
        var mixerNames = Watch(vm);
        var channelNames = Watch(ch);
        Assert.Equal("フィルター", ch.FilterLabel);
        vm.CycleColorFxCommand.Execute(null);
        Assert.Equal(ColorFxType.Echo, _mixer.ColorFx);
        Assert.Equal("エコー", vm.ColorFxText);
        Assert.Equal("エコー", ch.FilterLabel);
        Assert.Equal("エコー 50%", ch.FilterText);
        Assert.Equal(["ColorFx", "ColorFxText"], mixerNames);
        Assert.Equal(["FilterText", "FilterLabel"], channelNames);
        vm.CycleColorFxCommand.Execute(null);
        Assert.Equal(ColorFxType.Noise, vm.ColorFx);
        vm.CycleColorFxCommand.Execute(null);
        Assert.Equal(ColorFxType.Filter, vm.ColorFx);
        mixerNames.Clear();
        vm.ColorFx = ColorFxType.Filter;
        Assert.Empty(mixerNames);
    }

    [Fact]
    public void チャンネル単独ではワンタッチはフィルター()
    {
        var ch = new MixerChannelViewModel(_mixer.Channels[0]);
        Assert.Equal("フィルター", ch.FilterLabel);
    }

    [Fact]
    public void テンポの表示はメーターの更新で変わったときだけ知らせる()
    {
        var vm = new MixerViewModel(_mixer);
        Assert.Equal("BPM 120.0", vm.BpmText);
        vm.RefreshMeters();
        var names = Watch(vm);
        vm.RefreshMeters();
        Assert.DoesNotContain("BpmText", names);
        _mixer.Bpm = 126.5;
        vm.RefreshMeters();
        Assert.Contains("BpmText", names);
        Assert.Equal("BPM 126.5", vm.BpmText);
    }
}
