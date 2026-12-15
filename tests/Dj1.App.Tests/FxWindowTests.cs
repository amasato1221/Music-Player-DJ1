using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Fx;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;

namespace Dj1.App.Tests;

/// <summary>メイン画面の FX の帯（エフェクト テスト仕様書 T-FA01〜FA06）。</summary>
public class FxWindowTests
{
    private readonly Dj1Settings _settings = new();

    private (MainWindow Window, MainViewModel Vm, DjMixer Mixer) Open(double width = 1600, double height = 900)
    {
        var mixer = new DjMixer();
        var vm = new MainViewModel(_settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch), mixer) { IsFxOpen = true };
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, vm, mixer);
    }

    private static T InUnit<T>(Window w, string unit, string name) where T : Control =>
        w.FindControl<ContentControl>(unit)!.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static List<T> AllInUnit<T>(Window w, string unit, string name) where T : Control =>
        w.FindControl<ContentControl>(unit)!.GetVisualDescendants().OfType<T>().Where(c => c.Name == name).ToList();

    private static void Click(Button b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    [Fact]
    public void ONとかける先と拍のボタンを押すとエンジンに伝わる() => Ui.Run(() =>
    {
        var (w, _, mixer) = Open();
        Click(InUnit<Button>(w, "Fx1Unit", "FxOnButton"));
        Assert.True(mixer.Fx1.On);
        Assert.Contains("on", InUnit<Button>(w, "Fx1Unit", "FxOnButton").Classes);
        Assert.False(mixer.Fx2.On);

        Click(InUnit<Button>(w, "Fx2Unit", "Target2"));
        Click(InUnit<Button>(w, "Fx2Unit", "TargetM"));
        Assert.Equal(FxTarget.Deck2 | FxTarget.Master, mixer.Fx2.Targets);
        Assert.Contains("on", InUnit<Button>(w, "Fx2Unit", "TargetM").Classes);

        Click(InUnit<Button>(w, "Fx1Unit", "BeatDown"));
        Assert.Equal("3/4 拍", InUnit<TextBlock>(w, "Fx1Unit", "BeatText").Text);
        Click(InUnit<Button>(w, "Fx1Unit", "BeatUp"));
        Click(InUnit<Button>(w, "Fx1Unit", "BeatUp"));
        Assert.Equal(4, mixer.Fx1.BeatIndex);
        w.Close();
    });

    [Fact]
    public void 種類を選びつまみと濃さを動かすとエンジンに伝わる() => Ui.Run(() =>
    {
        var (w, _, mixer) = Open();
        var combos = AllInUnit<ComboBox>(w, "Fx1Unit", "FxType");
        Assert.Equal(3, combos.Count);
        var amount = AllInUnit<KnobControl>(w, "Fx1Unit", "FxAmount")[1];
        Assert.False(amount.IsEnabled);
        combos[1].SelectedIndex = FxCatalog.Types.ToList().IndexOf(FxType.Echo);
        Ui.Flush();
        Assert.Equal(FxType.Echo, mixer.Fx1.Slots[1].Type);
        Assert.True(amount.IsEnabled);
        amount.Value = 0.9;
        InUnit<KnobControl>(w, "Fx1Unit", "DryWetKnob").Value = 0.3;
        Ui.Flush();
        Assert.Equal(0.9f, mixer.Fx1.Slots[1].Amount);
        Assert.Equal(0.3f, mixer.Fx1.DryWet);
        w.Close();
    });

    [Fact]
    public void ワンタッチの種類を変えるとチャンネルのつまみの名前が変わる() => Ui.Run(() =>
    {
        var (w, vm, mixer) = Open();
        var label = w.FindControl<ContentControl>("Channel1")!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "FilterLabel");
        Assert.Equal("フィルター", label.Text);
        Click(w.FindControl<Button>("ColorFxButton")!);
        Assert.Equal(ColorFxType.Echo, mixer.ColorFx);
        Assert.Equal("エコー", label.Text);
        Assert.Equal("BPM 120.0", w.FindControl<TextBlock>("BpmText")!.Text);
        w.Close();
    });

    [Fact]
    public void テンポが変わると表示も変わる() => Ui.Run(() =>
    {
        var (w, _, mixer) = Open();
        mixer.Bpm = 128;
        w.OnMeterTick();
        Assert.Equal("BPM 128.0", w.FindControl<TextBlock>("BpmText")!.Text);
        w.Close();
    });

    [Fact]
    public void FXの帯の部品にはすべて読み上げ用の名前がある() => Ui.Run(() =>
    {
        var (w, _, _) = Open();
        var bar = w.FindControl<Border>("FxBar")!;
        var controls = bar.GetVisualDescendants().OfType<Control>()
            .Where(c => c.TemplatedParent is null && c is KnobControl or Button or ComboBox).ToList();
        Assert.Equal((2 * 15) + 1, controls.Count);
        Assert.All(controls, c => Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(c)), c.Name));
        w.Close();
    });

    [Theory]
    [InlineData(1280, 720, ScreenLayout.Standard, "fx-1280-standard.png")]
    [InlineData(1280, 720, ScreenLayout.Waveform, "fx-1280-waveform.png")]
    [InlineData(1280, 720, ScreenLayout.Library, "fx-1280-library.png")]
    public void FXの帯を開いても最小の大きさではみ出さない(double width, double height, ScreenLayout layout, string file) => Ui.Run(() =>
    {
        _settings.Deck.Count = DeckCount.Four;
        _settings.Display.Layout = layout;
        var (w, _, _) = Open(width, height);
        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), w)!.Value;
            Assert.True(p.X <= width + 0.5, $"{c.GetType().Name} {c.Name} が右にはみ出しています（{p.X}）");
            Assert.True(p.Y <= height + 0.5, $"{c.GetType().Name} {c.Name} が下にはみ出しています（{p.Y}）");
        }

        // FX の帯の部品は帯の中に収まる
        var bar = w.FindControl<Border>("FxBar")!;
        var box = new Rect(bar.TranslatePoint(default, w)!.Value, bar.Bounds.Size).Inflate(0.5);
        foreach (var c in bar.GetVisualDescendants().OfType<Control>().Where(c => c.TemplatedParent is null && c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var r = new Rect(c.TranslatePoint(default, w)!.Value, c.Bounds.Size);
            Assert.True(box.Contains(r), $"{c.GetType().Name} {c.Name} が FX の帯からはみ出しています（{r}）");
        }

        // ミキサーのフェーダーは FX の帯を開いても使える長さが残る
        var fader = w.FindControl<ContentControl>("Channel1")!.GetVisualDescendants().OfType<Slider>().First(s => s.Name == "VolumeFader");
        Assert.True(fader.Bounds.Height >= 30, $"音量フェーダーが短すぎます（{fader.Bounds.Height}）");
        var knobs = w.FindControl<ContentControl>("Channel1")!.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "Knobs");
        if (knobs.IsVisible)
        {
            double knobsBottom = knobs.TranslatePoint(new Point(0, knobs.Bounds.Height), w)!.Value.Y;
            Assert.True(fader.TranslatePoint(default, w)!.Value.Y >= knobsBottom - 0.5, "フェーダーがつまみに重なっています");
        }

        using var frame = w.CaptureRenderedFrame();
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var stream = File.Create(Path.Combine(dir, file));
            frame!.Save(stream, new PngBitmapEncoderOptions());
        }

        w.Close();
    });
}
