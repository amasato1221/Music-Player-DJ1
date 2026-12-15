using Dj1.Core.Settings;
using Dj1.Tests.Shared;

namespace Dj1.ViewModels.Tests;

/// <summary>メイン画面の中身（テスト仕様書 T-V01〜V14）。</summary>
public class MainViewModelTests
{
    private readonly Dj1Settings _settings = new();
    private readonly List<Dj1Settings> _saved = [];
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 15, 5, 32, 0, TimeSpan.Zero));

    private MainViewModel Create() => new(_settings, _saved.Add, _time);

    [Fact]
    public void 初期は設定どおり2デッキ標準でデッキ3と4は隠れる()
    {
        var vm = Create();
        Assert.True(vm.IsTwoDecks);
        Assert.False(vm.IsFourDecks);
        Assert.True(vm.IsStandardLayout);
        Assert.Equal([true, true, false, false], vm.Decks.Select(d => d.IsVisible));
        Assert.Same(vm.Decks[0], vm.Deck1);
        Assert.Same(vm.Decks[1], vm.Deck2);
        Assert.Same(vm.Decks[2], vm.Deck3);
        Assert.Same(vm.Decks[3], vm.Deck4);
        Assert.Empty(_saved);
    }

    [Fact]
    public void 設定が4デッキなら4台とも出す()
    {
        _settings.Deck.Count = DeckCount.Four;
        var vm = Create();
        Assert.All(vm.Decks, d => Assert.True(d.IsVisible));
    }

    [Fact]
    public void 四デッキにすると表示と設定が変わり通知する()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SetFourDecksCommand.Execute(null);
        Assert.True(vm.IsFourDecks);
        Assert.True(vm.Deck4.IsVisible);
        Assert.Equal(DeckCount.Four, _settings.Deck.Count);
        Assert.Single(_saved);
        Assert.Contains(nameof(MainViewModel.IsFourDecks), changed);
        Assert.Contains(nameof(MainViewModel.IsTwoDecks), changed);
    }

    [Fact]
    public void 同じデッキ数を選んでも保存しない()
    {
        var vm = Create();
        vm.SetTwoDecksCommand.Execute(null);
        Assert.Empty(_saved);
    }

    [Fact]
    public void Tabの切替で2と4を行き来する()
    {
        var vm = Create();
        vm.ToggleDeckCountCommand.Execute(null);
        Assert.Equal(DeckCount.Four, vm.DeckCount);
        vm.ToggleDeckCountCommand.Execute(null);
        Assert.Equal(DeckCount.Two, vm.DeckCount);
        Assert.Equal(2, _saved.Count);
    }

    [Theory]
    [InlineData("Waveform", ScreenLayout.Waveform)]
    [InlineData("Library", ScreenLayout.Library)]
    [InlineData(ScreenLayout.Waveform, ScreenLayout.Waveform)]
    public void 並びを変えると表示と設定が変わる(object parameter, ScreenLayout expected)
    {
        var vm = Create();
        Assert.True(vm.SetLayoutCommand.CanExecute(parameter));
        vm.SetLayoutCommand.Execute(parameter);
        Assert.Equal(expected, vm.Layout);
        Assert.Equal(expected, _settings.Display.Layout);
        Assert.Equal(expected == ScreenLayout.Waveform, vm.IsWaveformLayout);
        Assert.Equal(expected == ScreenLayout.Library, vm.IsLibraryLayout);
        Assert.False(vm.IsStandardLayout);
        Assert.Single(_saved);
    }

    [Fact]
    public void 同じ並びを選んでも保存しない()
    {
        var vm = Create();
        vm.SetLayoutCommand.Execute("Standard");
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Unknown")]
    [InlineData("9")]
    [InlineData(5)]
    public void 正しくない並びの指定は実行できない(object? parameter)
    {
        var vm = Create();
        Assert.False(vm.SetLayoutCommand.CanExecute(parameter));
        vm.SetLayoutCommand.Execute(parameter);
        Assert.Equal(ScreenLayout.Standard, vm.Layout);
    }

    [Fact]
    public void 範囲外の列挙値の並びは実行できない()
    {
        Assert.False(MainViewModel.TryParseLayout((ScreenLayout)9, out var layout));
        Assert.Equal(ScreenLayout.Standard, layout);
    }

    [Fact]
    public void FXの帯を開閉する()
    {
        var vm = Create();
        vm.ToggleFxCommand.Execute(null);
        Assert.True(vm.IsFxOpen);
        vm.ToggleFxCommand.Execute(null);
        Assert.False(vm.IsFxOpen);
    }

    [Fact]
    public void 時刻は現地の時分で出し定期的に更新する()
    {
        var vm = Create();
        Assert.Equal("14:32", vm.ClockText);
        _time.Now = _time.Now.AddMinutes(1);
        vm.Tick();
        Assert.Equal("14:33", vm.ClockText);
    }

    [Theory]
    [InlineData("スピーカー", null, "出力: スピーカー ／ 試聴: なし")]
    [InlineData("スピーカー", "USB", "出力: スピーカー ／ 試聴: USB")]
    public void 出力の状態を出す(string master, string? cue, string expected)
    {
        var vm = Create();
        vm.SetOutputStatus(master, cue);
        Assert.Equal(expected, vm.OutputText);
    }

    [Fact]
    public void 設定を開くよう知らせる()
    {
        var vm = Create();
        int count = 0;
        vm.SettingsRequested += (_, _) => count++;
        vm.OpenSettingsCommand.Execute(null);
        Assert.Equal(1, count);
    }

    [Fact]
    public void 聞き手がいなくても設定を開く操作で落ちない() => Create().OpenSettingsCommand.Execute(null);

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(null!, _saved.Add, _time));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(_settings, null!, _time));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(_settings, _saved.Add, null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void デッキ番号は1から4(int number) => Assert.Throws<ArgumentOutOfRangeException>(() => new DeckSlotViewModel(number));

    [Fact]
    public void デッキの枠の表示名()
    {
        var deck = new DeckSlotViewModel(3);
        Assert.Equal("デッキ 3", deck.Title);
        Assert.Equal("デッキ 3（準備中）", deck.AccessibleName);
    }
}
