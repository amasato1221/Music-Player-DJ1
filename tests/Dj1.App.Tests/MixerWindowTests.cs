using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;

namespace Dj1.App.Tests;

/// <summary>メイン画面のミキサー欄（テスト仕様書 ミキサー T-MA01〜MA08）。</summary>
public class MixerWindowTests
{
    private readonly Dj1Settings _settings = new();

    private (MainWindow Window, MainViewModel Vm, DjMixer Mixer) Open(double width = 1600, double height = 900)
    {
        var mixer = new DjMixer();
        var vm = new MainViewModel(_settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch), mixer);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, vm, mixer);
    }

    private static ContentControl Channel(Window w, int number) =>
        w.FindControl<ContentControl>($"Channel{number}") ?? throw new InvalidOperationException();

    private static T InChannel<T>(Window w, int number, string name) where T : Control =>
        Channel(w, number).GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    private static void Click(Button b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    [Fact]
    public void チャンネルは3_1_2_4の順に並び番号の色の枠になる() => Ui.Run(() =>
    {
        _settings.Deck.Count = DeckCount.Four;
        var (w, _, _) = Open();
        double[] xs = new[] { 3, 1, 2, 4 }.Select(n => Channel(w, n).TranslatePoint(default, w)!.Value.X).ToArray();
        Assert.Equal(xs.Order().ToArray(), xs);
        Assert.Equal("1", Channel(w, 1).GetVisualDescendants().OfType<TextBlock>().First().Text);
        w.Close();
    });

    [Fact]
    public void つまみとフェーダーを動かすとエンジンに伝わる() => Ui.Run(() =>
    {
        var (w, vm, mixer) = Open();
        InChannel<KnobControl>(w, 1, "GainKnob").Value = 1;
        InChannel<KnobControl>(w, 1, "HighKnob").Value = 0;
        InChannel<KnobControl>(w, 1, "MidKnob").Value = 0.25;
        InChannel<KnobControl>(w, 1, "LowKnob").Value = 0.75;
        InChannel<KnobControl>(w, 1, "FilterKnob").Value = -1;
        InChannel<Slider>(w, 2, "VolumeFader").Value = 0.3;
        Find<Slider>(w, "CrossfaderSlider").Value = 0.5;
        Find<KnobControl>(w, "MasterKnob").Value = 0.6;
        Find<KnobControl>(w, "CueMixKnob").Value = 0.4;
        Find<KnobControl>(w, "HeadphoneKnob").Value = 0.2;
        Ui.Flush();

        var ch1 = mixer.Channels[0];
        Assert.Equal(1f, ch1.GainKnob);
        Assert.Equal(0f, ch1.HighKnob);
        Assert.Equal(0.25f, ch1.MidKnob);
        Assert.Equal(0.75f, ch1.LowKnob);
        Assert.Equal(-1f, ch1.Filter);
        Assert.Equal(0.3f, mixer.Channels[1].Volume);
        Assert.Equal(0.5f, mixer.Crossfader.Position);
        Assert.Equal(0.6f, mixer.MasterVolume);
        Assert.Equal(0.4f, mixer.CueMix);
        Assert.Equal(0.2f, mixer.HeadphoneVolume);
        Assert.Equal("+12.0 dB", vm.Mixer.Channel1.GainText);
        w.Close();
    });

    [Fact]
    public void 試聴と割り当てとカーブのボタンを押すと切り替わる() => Ui.Run(() =>
    {
        var (w, vm, mixer) = Open();
        var cue = InChannel<Button>(w, 2, "CueButton");
        Click(cue);
        Assert.True(mixer.Channels[1].CueOn);
        Assert.Contains("on", cue.Classes);

        var side = InChannel<Button>(w, 2, "SideButton");
        Assert.Equal("THRU", side.Content);
        Click(side);
        Assert.Equal(CrossfaderSide.B, mixer.Channels[1].Side);
        Assert.Equal("B", side.Content);

        var curve = Find<Button>(w, "CurveButton");
        Assert.Equal("標準", curve.Content);
        Click(curve);
        Assert.Equal(CrossfaderCurve.Sharp, mixer.Crossfader.Curve);
        Assert.Equal("急", vm.Mixer.CurveText);
        w.Close();
    });

    [Fact]
    public void ライブラリ大の並びではつまみを隠しフェーダーは残す() => Ui.Run(() =>
    {
        var (w, vm, _) = Open();
        var knobs = InChannel<Grid>(w, 1, "Knobs");
        Assert.True(knobs.IsVisible);
        vm.Layout = ScreenLayout.Library;
        Ui.Flush();
        Assert.False(knobs.IsVisible);
        Assert.True(InChannel<Slider>(w, 1, "VolumeFader").IsEffectivelyVisible);
        vm.Layout = ScreenLayout.Waveform;
        Ui.Flush();
        Assert.True(knobs.IsVisible);
        w.Close();
    });

    [Fact]
    public void メーターは開いている間だけ動き音が来ると上がる() => Ui.Run(() =>
    {
        var (w, vm, mixer) = Open();
        Assert.True(w.IsMeterRunning);
        mixer.Channels[0].Source = new ConstantSource(0.5f);
        mixer.MasterOutput.Read(new float[960]);
        w.OnMeterTick();
        Assert.True(vm.Mixer.Channel1.Meter > 0.5);
        Assert.True(InChannel<ProgressBar>(w, 1, "ChannelMeter").Value > 0.5);
        Assert.True(Find<ProgressBar>(w, "MasterMeterLeft").Value > 0.5);
        w.Close();
        Assert.False(w.IsMeterRunning);

        // 中身がないときは何もしない
        new MainWindow().OnMeterTick();
    });

    [Fact]
    public void 音が大きすぎるとLIMITが光る() => Ui.Run(() =>
    {
        var (w, vm, mixer) = Open();
        mixer.Channels[0].Source = new ConstantSource(0.9f);
        mixer.Channels[1].Source = new ConstantSource(0.9f);
        mixer.MasterOutput.Read(new float[960]);
        w.OnMeterTick();
        Assert.True(vm.Mixer.IsLimiting);
        Assert.Contains("on", Find<TextBlock>(w, "LimitLamp").Classes);
        w.Close();
    });

    [Fact]
    public void ミキサーのつまみとボタンにはすべて読み上げ用の名前がある() => Ui.Run(() =>
    {
        _settings.Deck.Count = DeckCount.Four;
        var (w, _, _) = Open();
        var mixer = Find<Border>(w, "Mixer");
        var controls = mixer.GetVisualDescendants().OfType<Control>()
            .Where(c => c.TemplatedParent is null && c is KnobControl or Slider or Button or ProgressBar).ToList();
        Assert.True(controls.Count >= 4 * 8);
        Assert.All(controls, c => Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(c)), c.Name));
        w.Close();
    });

    [Theory]
    [InlineData(1280, 720, DeckCount.Four, ScreenLayout.Standard, "mixer-1280-standard.png")]
    [InlineData(1280, 720, DeckCount.Two, ScreenLayout.Waveform, "mixer-1280-waveform-2decks.png")]
    [InlineData(1280, 720, DeckCount.Four, ScreenLayout.Library, "mixer-1280-library.png")]
    public void 最小の大きさでもミキサーの部品が欠けずに収まる(double width, double height, DeckCount decks, ScreenLayout layout, string file) => Ui.Run(() =>
    {
        _settings.Deck.Count = decks;
        _settings.Display.Layout = layout;
        var (w, _, _) = Open(width, height);
        var mixer = Find<Border>(w, "Mixer");
        var box = new Rect(mixer.TranslatePoint(default, w)!.Value, mixer.Bounds.Size);
        foreach (var c in mixer.GetVisualDescendants().OfType<Control>()
                     .Where(c => c.TemplatedParent is null && c.IsEffectivelyVisible && c is KnobControl or Slider or Button or ProgressBar or TextBlock))
        {
            var r = new Rect(c.TranslatePoint(default, w)!.Value, c.Bounds.Size);
            Assert.True(box.Contains(r.BottomRight - new Point(0.5, 0.5)), $"{c.GetType().Name} {c.Name} がミキサーの枠からはみ出しています（{r}）");
            Assert.True(c.Bounds.Width >= 1 && c.Bounds.Height >= 1, $"{c.GetType().Name} {c.Name} がつぶれています（{c.Bounds}）");
        }

        // チャンネルの中の部品は、そのチャンネルの枠の中に収まる（枠で切られて見えない部品がない）
        foreach (int n in new[] { 1, 2, 3, 4 }.Where(n => Channel(w, n).IsEffectivelyVisible))
        {
            var ch = Channel(w, n);
            var chBox = new Rect(ch.TranslatePoint(default, w)!.Value, ch.Bounds.Size).Inflate(0.5);
            foreach (var c in ch.GetVisualDescendants().OfType<Control>()
                         .Where(c => c.TemplatedParent is null && c.IsEffectivelyVisible && c.Bounds.Width > 0))
            {
                var r = new Rect(c.TranslatePoint(default, w)!.Value, c.Bounds.Size);
                Assert.True(chBox.Contains(r), $"チャンネル {n} の {c.GetType().Name} {c.Name} が枠からはみ出しています（{r} / {chBox}）");
            }

            Assert.True(InChannel<Slider>(w, n, "VolumeFader").Bounds.Height >= 30, "音量フェーダーが短すぎます");
            var knobs = InChannel<Grid>(w, n, "Knobs");
            if (knobs.IsVisible)
            {
                // フェーダーがつまみの名前に重ならない
                double knobsBottom = knobs.TranslatePoint(new Point(0, knobs.Bounds.Height), w)!.Value.Y;
                double faderTop = InChannel<Slider>(w, n, "VolumeFader").TranslatePoint(default, w)!.Value.Y;
                Assert.True(faderTop >= knobsBottom - 0.5, $"チャンネル {n} のフェーダーがつまみに重なっています（{faderTop} < {knobsBottom}）");
            }
        }

        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var stream = File.Create(Path.Combine(dir, file));
            frame!.Save(stream, new PngBitmapEncoderOptions());
        }

        w.Close();
    });

    /// <summary>同じ値を出し続ける音。</summary>
    private sealed class ConstantSource(float value) : NAudio.Wave.ISampleProvider
    {
        public NAudio.Wave.WaveFormat WaveFormat => DjEngine.MixFormat;

        public int Read(Span<float> buffer)
        {
            buffer.Fill(value);
            return buffer.Length;
        }
    }
}
