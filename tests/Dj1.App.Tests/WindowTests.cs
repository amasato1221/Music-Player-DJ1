using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Settings;

namespace Dj1.App.Tests;

/// <summary>メイン画面と設定画面（テスト仕様書 T-A17〜A30）。</summary>
public class WindowTests
{
    private static readonly AudioDeviceInfo[] Devices =
    [
        new("spk", "スピーカー", true),
        new("usb", "USB オーディオ", false),
    ];

    private readonly Dj1Settings _settings = new();

    private (MainWindow Window, MainViewModel Vm) Open(double width = 1600, double height = 900)
    {
        var vm = new MainViewModel(_settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch));
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, vm);
    }

    private static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    /// <summary>ボタンの真ん中をマウスで押して離す（本物の操作と同じ流れでコマンドが動く）。</summary>
    private static void Click(Button b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    [Fact]
    public void 上部バーのボタンで2と4デッキを切り替える() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        Assert.Contains("selected", Find<Button>(w, "TwoDecksButton").Classes);
        Assert.False(Find<ContentControl>(w, "Channel3").IsVisible);
        Click(Find<Button>(w, "FourDecksButton"));
        Ui.Flush();
        Assert.True(vm.IsFourDecks);
        Assert.Contains("selected", Find<Button>(w, "FourDecksButton").Classes);
        Assert.True(Find<ContentControl>(w, "Channel3").IsVisible);
        Assert.True(Find<ContentControl>(w, "Channel4").IsVisible);
        w.Close();
    });

    [Fact]
    public void 並びのボタンで行の高さが変わる() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        double standard = Find<Border>(w, "WaveArea").Bounds.Height;
        Click(Find<Button>(w, "WaveformLayoutButton"));
        Ui.Flush();
        Assert.True(vm.IsWaveformLayout);
        Assert.True(Find<Border>(w, "WaveArea").Bounds.Height > standard);
        Click(Find<Button>(w, "LibraryLayoutButton"));
        Ui.Flush();
        Assert.True(Find<Border>(w, "WaveArea").Bounds.Height < standard);
        Click(Find<Button>(w, "StandardLayoutButton"));
        Ui.Flush();
        Assert.Equal(standard, Find<Border>(w, "WaveArea").Bounds.Height);
        w.Close();
    });

    [Fact]
    public void FXボタンで帯を開閉する() => Ui.Run(() =>
    {
        var (w, _) = Open();
        Assert.False(Find<Border>(w, "FxBar").IsVisible);
        Click(Find<Button>(w, "FxButton"));
        Ui.Flush();
        Assert.True(Find<Border>(w, "FxBar").IsVisible);
        w.Close();
    });

    [Fact]
    public void Tabで2と4を切り替え修飾キー付きのTabは使わない() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        w.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Ui.Flush();
        Assert.True(vm.IsFourDecks);
        w.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        Ui.Flush();
        Assert.True(vm.IsFourDecks);
        w.Close();
    });

    [Theory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Meta)]
    public void CtrlまたはCommandとカンマで設定を開く(RawInputModifiers modifiers) => Ui.Run(() =>
    {
        var (w, vm) = Open();
        int count = 0;
        vm.SettingsRequested += (_, _) => count++;
        w.KeyPressQwerty(PhysicalKey.Comma, modifiers);
        w.KeyPressQwerty(PhysicalKey.Comma, RawInputModifiers.None);
        w.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Ui.Flush();
        Assert.Equal(1, count);
        w.Close();
    });

    [Fact]
    public void 中身がないときのキーは何もしない() => Ui.Run(() =>
    {
        var w = new MainWindow();
        w.Show();
        var e = new KeyEventArgs { Key = Key.Tab, RoutedEvent = InputElement.KeyDownEvent };
        w.OnPreviewKeyDown(w, e);
        Assert.False(e.Handled);
        w.Close();
    });

    [Fact]
    public void 時計は開いている間だけ動き時刻を進める() => Ui.Run(() =>
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));
        var vm = new MainViewModel(_settings, _ => { }, time);
        var w = new MainWindow { DataContext = vm };
        Assert.False(w.IsClockRunning);
        w.Show();
        Assert.True(w.IsClockRunning);
        time.Now = time.Now.AddMinutes(5);
        w.OnClockTick();
        Assert.Equal("09:05", vm.ClockText);
        w.Close();
        Assert.False(w.IsClockRunning);

        // 中身のない画面でも時計で落ちない
        new MainWindow().OnClockTick();
    });

    [Theory]
    [InlineData(1280, 720, DeckCount.Four, ScreenLayout.Standard)]
    [InlineData(1280, 720, DeckCount.Four, ScreenLayout.Waveform)]
    [InlineData(1280, 720, DeckCount.Two, ScreenLayout.Library)]
    [InlineData(1600, 900, DeckCount.Four, ScreenLayout.Library)]
    public void 最小の大きさでもはみ出さない(double width, double height, DeckCount decks, ScreenLayout layout) => Ui.Run(() =>
    {
        _settings.Deck.Count = decks;
        _settings.Display.Layout = layout;
        var (w, _) = Open(width, height);
        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), w)!.Value;
            Assert.True(p.X <= width + 0.5, $"{c.GetType().Name} {c.Name} が右にはみ出しています（{p.X}）");
            Assert.True(p.Y <= height + 0.5, $"{c.GetType().Name} {c.Name} が下にはみ出しています（{p.Y}）");
        }

        w.Close();
    });

    [Fact]
    public void 画面写真を撮れる() => Ui.Run(() =>
    {
        _settings.Deck.Count = DeckCount.Four;
        var (w, vm) = Open();
        vm.SetOutputStatus("スピーカー", "USB オーディオ");
        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var file = File.Create(Path.Combine(dir, "main-4decks.png"));
            frame!.Save(file, new PngBitmapEncoderOptions());
        }

        w.Close();
    });

    private SettingsViewModel CreateSettings(List<OutputTarget>? tests = null) =>
        new(new AudioSettings(), Devices, true, (_, t) => tests?.Add(t));

    [Theory]
    [InlineData("SaveButton", true)]
    [InlineData("CancelButton", false)]
    public void 設定画面は保存とキャンセルで結果を返す(string button, bool expected) => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var vm = CreateSettings();
        var task = SettingsWindow.ShowAsync(owner, vm);
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<SettingsWindow>().Single();
        Assert.Same(vm, dialog.DataContext);
        Click(Find<Button>(dialog, button));
        Assert.Equal(expected, await task);
        owner.Close();
    });

    [Fact]
    public void 設定画面で同じ装置を選ぶと注意が出て保存できない() => Ui.Run(() =>
    {
        var tests = new List<OutputTarget>();
        var vm = CreateSettings(tests);
        var w = new SettingsWindow { DataContext = vm };
        w.Show();
        Ui.Flush();
        Assert.False(Find<TextBlock>(w, "CueWarningText").IsVisible);
        Assert.False(Find<Button>(w, "TestCueButton").IsEffectivelyEnabled);
        Find<ComboBox>(w, "CueCombo").SelectedIndex = 1;
        Ui.Flush();
        Assert.True(Find<TextBlock>(w, "CueWarningText").IsVisible);
        Assert.False(Find<Button>(w, "SaveButton").IsEffectivelyEnabled);
        Find<ComboBox>(w, "CueCombo").SelectedIndex = 2;
        Ui.Flush();
        Assert.True(Find<Button>(w, "SaveButton").IsEffectivelyEnabled);
        Click(Find<Button>(w, "TestMasterButton"));
        Click(Find<Button>(w, "TestCueButton"));
        Assert.Equal([OutputTarget.Master, OutputTarget.Cue], tests);
        Assert.Equal(6, Find<ListBox>(w, "PageList").ItemCount);
        Assert.True(Find<ComboBox>(w, "ModeCombo").IsEffectivelyEnabled);
        w.Close();
    });
}
