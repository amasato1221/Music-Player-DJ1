using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Tests.Shared;
using Dj1.ViewModels;

namespace Dj1.App.Tests;

/// <summary>メイン画面のキー入力と割り当て（キー割り当て テスト仕様書 3.4、T-K61〜K65）。</summary>
public class KeyBindingUiTests
{
    private sealed class LongDecoder : ITrackDecoder
    {
        public TrackAudio Decode(string path, CancellationToken cancellationToken) => TrackAudio.FromSamples(new float[48000 * 2 * 8]);
    }

    private static (MainWindow Window, MainViewModel Vm, DeckPlayer[] Decks) Open()
    {
        DeckPlayer[] decks = [.. Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new LongDecoder()))];
        var vm = new MainViewModel(new Dj1Settings(), _ => { }, new FixedTime(DateTimeOffset.UnixEpoch), null, decks);
        var window = new MainWindow { DataContext = vm, Width = 1600, Height = 900 };
        window.Show();
        Ui.Flush();
        return (window, vm, decks);
    }

    private static async Task Load(MainViewModel vm, DeckPlayer[] decks)
    {
        await vm.Deck1.LoadFileAsync("/music/a.wav", "a", null);
        Pump(vm, decks);
    }

    private static void Pump(MainViewModel vm, DeckPlayer[] decks, int frames = 1)
    {
        decks[0].Read(new float[frames * 2]);
        vm.RefreshDecks();
    }

    [Fact]
    public void T_K61_Zで再生しもう一度で止める() => Ui.RunAsync(async () =>
    {
        var (w, vm, decks) = Open();
        await Load(vm, decks);
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.None);
        w.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.None);
        Pump(vm, decks);
        Assert.True(vm.Deck1.IsPlaying);
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.None);
        w.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.None);
        Pump(vm, decks, 4800);
        Assert.False(vm.Deck1.IsPlaying);
        w.Close();
    });

    [Fact]
    public void T_K62_Xを押している間だけCUEで鳴らし押しっぱなしの繰り返しは数えない() => Ui.RunAsync(async () =>
    {
        var (w, vm, decks) = Open();
        await Load(vm, decks);
        w.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        w.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);   // 繰り返し
        Pump(vm, decks);
        Assert.True(vm.Deck1.IsCuePreview);
        w.KeyReleaseQwerty(PhysicalKey.X, RawInputModifiers.None);
        Pump(vm, decks, 4800);
        Assert.False(vm.Deck1.IsCuePreview);
        w.Close();
    });

    [Fact]
    public void T_K63_裏に回るとCUEを離したことにする() => Ui.RunAsync(async () =>
    {
        var (w, vm, decks) = Open();
        await Load(vm, decks);
        w.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        Pump(vm, decks);
        Assert.True(vm.Deck1.IsCuePreview);
        w.OnDeactivatedKeys();
        Pump(vm, decks, 4800);
        Assert.False(vm.Deck1.IsCuePreview);

        // 繰り返しの見分けも初めに戻る（次の押下は新しい押下）
        w.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        Pump(vm, decks);
        Assert.True(vm.Deck1.IsCuePreview);
        w.Close();
    });

    [Fact]
    public void T_K64_検索欄で文字を打つ間はデッキを操作しない() => Ui.RunAsync(async () =>
    {
        var (w, vm, decks) = Open();
        await Load(vm, decks);
        var box = new TextBox();
        var e = new KeyEventArgs { Key = Key.Z, RoutedEvent = InputElement.KeyDownEvent, Source = box };
        w.OnPreviewKeyDown(w, e);
        Assert.False(e.Handled);
        var tab = new KeyEventArgs { Key = Key.Tab, RoutedEvent = InputElement.KeyDownEvent, Source = box };
        w.OnPreviewKeyDown(w, tab);
        Assert.False(tab.Handled);
        Assert.True(vm.IsTwoDecks);
        Pump(vm, decks);
        Assert.False(vm.Deck1.IsPlaying);

        // F1 は入力中も働く
        int help = 0;
        vm.HelpRequested += (_, _) => help++;
        var f1 = new KeyEventArgs { Key = Key.F1, RoutedEvent = InputElement.KeyDownEvent, Source = box };
        w.OnPreviewKeyDown(w, f1);
        Assert.True(f1.Handled);
        Assert.Equal(1, help);
        w.Close();
    });

    [Fact]
    public void T_K65_中身がなければ離したキーと裏に回ったときも何もしない() => Ui.Run(() =>
    {
        var w = new MainWindow();
        w.Show();
        var e = new KeyEventArgs { Key = Key.X, RoutedEvent = InputElement.KeyUpEvent };
        w.OnPreviewKeyUp(w, e);
        Assert.False(e.Handled);
        w.OnDeactivatedKeys();
        w.Close();
    });
}
