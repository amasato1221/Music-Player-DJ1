using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Dj1.Analysis.Models;
using Dj1.App.Controls;
using Dj1.App.Converters;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;
using NAudio.Wave;

namespace Dj1.App.Tests;

/// <summary>メイン画面のデッキ欄とデッキの部品（デッキ_テスト仕様書 3.6・3.7）。</summary>
public sealed class DeckViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-deckview-" + Guid.NewGuid().ToString("N"));
    private readonly Dj1Settings _settings = new();

    public DeckViewTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private (MainWindow Window, MainViewModel Vm) Open(double width = 1600, double height = 900)
    {
        var vm = new MainViewModel(_settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch));
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, vm);
    }

    private string Wav(string name, double seconds = 2)
    {
        string path = Path.Combine(_dir, name);
        using var w = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));
        var data = new float[(int)(seconds * 48000) * 2];
        for (int i = 0; i < data.Length; i += 2)
        {
            data[i] = data[i + 1] = 0.4f * MathF.Sin(i * 0.02f);
        }

        w.WriteSamples(data, 0, data.Length);
        return path;
    }

    /// <summary>読み込んで音声スレッドの代わりに読み出し、画面を進める。</summary>
    private static void Load(MainWindow w, DeckSlotViewModel deck, string path)
    {
        // 画面のスレッドの中なので、終わるまで画面の処理を進めながら待つ
        var task = deck.LoadFileAsync(path);
        for (int i = 0; i < 2000 && !task.IsCompleted; i++)
        {
            Ui.Flush();
            Thread.Sleep(1);
        }

        Assert.True(task.IsCompleted);
        Pump(w, deck);
    }

    private static void Pump(MainWindow w, DeckSlotViewModel deck, int frames = 480)
    {
        deck.Deck.Read(new float[frames * 2]);
        w.OnMeterTick();
        Ui.Flush();
    }

    private static T InDeck<T>(MainWindow w, string deck, string name) where T : Control
    {
        var host = w.FindControl<ContentControl>(deck)!;
        return host.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    }

    private static Point CenterOf(Control c, Window w) =>
        c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;

    private static void Click(Control c)
    {
        var w = (Window)TopLevel.GetTopLevel(c)!;
        var p = CenterOf(c, w);
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    [Fact]
    public void デッキ欄に曲名と時間と波形が出てPLAYで再生する() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var deck = vm.Deck1;
        deck.KeyLock = false;
        Assert.Equal(DeckSlotViewModel.NoTrackText, InDeck<TextBlock>(w, "Deck1", "TrackTitle").Text);
        Load(w, deck, Wav("曲A.wav"));
        Assert.Equal("曲A", InDeck<TextBlock>(w, "Deck1", "TrackTitle").Text);
        Assert.Equal("-0:02.0", InDeck<TextBlock>(w, "Deck1", "Remaining").Text);
        Assert.Equal(DeckSlotViewModel.OverviewBins, InDeck<WaveformView>(w, "Deck1", "Overview").Peaks!.Length);

        var play = InDeck<Button>(w, "Deck1", "PlayButton");
        Click(play);
        Pump(w, deck, 4800);
        Assert.True(deck.IsPlaying);
        Assert.Contains("on", play.Classes);
        Assert.Equal("0:00.1", InDeck<TextBlock>(w, "Deck1", "Elapsed").Text);
        Click(play);
        Pump(w, deck);
        Assert.DoesNotContain("on", play.Classes);
        w.Close();
    });

    [Fact]
    public void CUEは押している間だけ鳴らし離すと戻る() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var deck = vm.Deck2;
        Load(w, deck, Wav("b.wav"));
        var cue = InDeck<HoldButton>(w, "Deck2", "CueButton");
        var p = CenterOf(cue, w);
        w.MouseDown(p, MouseButton.Left);
        Ui.Flush();
        Assert.True(cue.IsHolding);
        Pump(w, deck);
        Assert.True(deck.IsCuePreview);
        Assert.Contains("on", cue.Classes);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
        Pump(w, deck);
        Assert.False(cue.IsHolding);
        Assert.False(deck.IsCuePreview);
        w.Close();
    });

    [Fact]
    public void 全体波形をクリックするとその位置へ移動する() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var deck = vm.Deck1;
        Load(w, deck, Wav("a.wav"));
        Click(InDeck<WaveformView>(w, "Deck1", "Overview"));
        Pump(w, deck, 1);
        Assert.InRange(deck.Progress, 0.45, 0.55);
        w.Close();
    });

    [Fact]
    public void テンポとキー固定のボタン() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var deck = vm.Deck1;
        var keyLock = InDeck<Button>(w, "Deck1", "KeyLockButton");
        Assert.Contains("on", keyLock.Classes);
        Click(keyLock);
        Assert.False(deck.KeyLock);
        Assert.DoesNotContain("on", keyLock.Classes);

        Click(InDeck<Button>(w, "Deck1", "TempoRangeButton"));
        Assert.Equal("±16%", InDeck<Button>(w, "Deck1", "TempoRangeButton").Content);
        var slider = InDeck<Slider>(w, "Deck1", "TempoSlider");
        Assert.Equal(-16, slider.Minimum);
        Assert.Equal(16, slider.Maximum);
        slider.Value = 4;
        Ui.Flush();
        Assert.Equal("+4.00%", InDeck<TextBlock>(w, "Deck1", "TempoText").Text);
        Click(InDeck<Button>(w, "Deck1", "TempoResetButton"));
        Assert.Equal(0, slider.Value);
        w.Close();
    });

    [Fact]
    public void ジョグを回すと止めているときは位置が動き離すと揺らしが0() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var deck = vm.Deck1;
        Load(w, deck, Wav("a.wav"));
        var jog = InDeck<JogWheel>(w, "Deck1", "Jog");
        var c = CenterOf(jog, w);
        double r = jog.Radius * 0.8;

        // 上から右へ 90 度回す
        w.MouseDown(c + new Vector(0, -r), MouseButton.Left);
        w.MouseMove(c + new Vector(r * 0.7071, -r * 0.7071));
        w.MouseMove(c + new Vector(r, 0));
        w.MouseUp(c + new Vector(r, 0), MouseButton.Left);
        Ui.Flush();
        Pump(w, deck, 1);
        double expected = Math.PI / 2 * jog.Radius * DeckSlotViewModel.JogSecondsPerPixel;
        Assert.Equal(expected, deck.Deck.PositionSeconds, 2);
        Assert.Equal(0, deck.Deck.BendPercent);
        w.Close();
    });

    [Fact]
    public void デッキ欄へファイルを落とすとそのデッキに読み込む() => Ui.Run(() =>
    {
        _settings.Deck.Count = DeckCount.Four;
        var (w, vm) = Open();
        string path = Wav("落とした曲.wav");
        var panel = InDeck<Border>(w, "Deck4", "DeckPanel");
        var at = CenterOf(panel, w);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(StorageFileOf(path)));
        w.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Copy, RawInputModifiers.None);
        for (int i = 0; i < 200 && vm.Deck4.Deck.State != DeckState.Paused; i++)
        {
            Thread.Sleep(5);
            Pump(w, vm.Deck4);
        }

        // 読み込みの続き（画面のスレッドへ戻る分）も終わらせる
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(2);
            Ui.Flush();
        }

        Assert.Equal("落とした曲", vm.Deck4.TrackTitle);
        Assert.Equal(DeckSlotViewModel.NoTrackText, vm.Deck1.TrackTitle);
        w.Close();
    });

    [Fact]
    public void デッキの外へ落としたものは受け付けない() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var at = CenterOf(w.FindControl<Border>("TopBar")!, w);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(StorageFileOf(Wav("x.wav"))));
        w.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Copy, RawInputModifiers.None);
        Ui.Flush();
        Assert.All(vm.Decks, d => Assert.False(d.IsLoading));

        // 文字だけのドラッグはデッキの上でも読み込まない
        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("文字"));
        var deckAt = CenterOf(InDeck<Border>(w, "Deck1", "DeckPanel"), w);
        w.DragDrop(deckAt, RawDragEventType.DragEnter, text, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(deckAt, RawDragEventType.DragOver, text, DragDropEffects.Copy, RawInputModifiers.None);
        w.DragDrop(deckAt, RawDragEventType.Drop, text, DragDropEffects.Copy, RawInputModifiers.None);
        Ui.Flush();
        Assert.False(vm.Deck1.IsLoading);
        Assert.Null(MainWindow.DeckAt(null));
        Assert.Null(MainWindow.DeckAt(w));
        Assert.Null(MainWindow.DeckAt("文字"));
        var pad = InDeck<ItemsControl>(w, "Deck2", "HotCuePads").GetVisualDescendants().OfType<Button>().First();
        Assert.IsType<HotCueViewModel>(pad.DataContext);
        Assert.Same(vm.Deck2, MainWindow.DeckAt(pad));   // ホットキューの上に落としてもそのデッキ
        Assert.Null(MainWindow.LoadDropped(w, ["/music/a.wav"]));   // デッキの外
        Assert.Null(MainWindow.LoadDropped(pad, []));               // ファイルなし
        Assert.Equal(DragDropEffects.None, MainWindow.DropEffectsFor(w, data));
        Assert.Equal(DragDropEffects.Copy, MainWindow.DropEffectsFor(InDeck<Border>(w, "Deck1", "DeckPanel"), data));
        w.Close();
    });

    [Fact]
    public void メイン画面がファイル選択の画面になり曲の種類で絞る() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        Assert.Same(w, vm.FilePicker);
        Assert.Contains("*.mp3", MainWindow.AudioFileTypes[0].Patterns!);
        w.DataContext = null;
        Ui.Flush();
        w.OnMeterTick();
        w.Close();
    });

    [Theory]
    [InlineData(DeckCount.Two, 1280, 720)]
    [InlineData(DeckCount.Four, 1280, 720)]
    public void 曲を載せてもデッキ欄ははみ出さない(DeckCount count, double width, double height) => Ui.Run(() =>
    {
        _settings.Deck.Count = count;
        var (w, vm) = Open(width, height);
        foreach (var d in vm.Decks)
        {
            Load(w, d, Wav($"とても長い曲名のテスト用のファイル_{d.Number}_ABCDEFGHIJKLMNOPQRSTUVWXYZ.wav"));
        }

        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), w)!.Value;
            Assert.True(p.X <= width + 0.5, $"{c.GetType().Name} {c.Name} が右にはみ出しています（{p.X}）");
            Assert.True(p.Y <= height + 0.5, $"{c.GetType().Name} {c.Name} が下にはみ出しています（{p.Y}）");
        }

        var jog = InDeck<JogWheel>(w, "Deck1", "Jog");
        Assert.True(jog.Radius > 15, $"ジョグが小さすぎます（{jog.Radius}）");
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is not null)
        {
            vm.Deck1.PlayPauseCommand.Execute(null);
            Pump(w, vm.Deck1, 24000);
            Directory.CreateDirectory(dir);
            using var frame = w.CaptureRenderedFrame()!;
            using var file = File.Create(Path.Combine(dir, $"deck-{count}-{width}x{height}.png"));
            frame.Save(file, new PngBitmapEncoderOptions());
        }

        w.Close();
    });

    [Fact]
    public void 押すボタンは左ボタンだけで離すかほかに取られたら離したことにする() => Ui.Run(() =>
    {
        int pressed = 0, released = 0;
        var b = new HoldButton
        {
            Width = 80,
            Height = 30,
            PressCommand = new RelayCommand(() => pressed++),
            ReleaseCommand = new RelayCommand(() => released++),
        };
        var w = new Window { Content = b, Width = 200, Height = 100 };
        w.Show();
        Ui.Flush();
        var p = CenterOf(b, w);

        w.MouseDown(p, MouseButton.Right);
        w.MouseUp(p, MouseButton.Right);
        Assert.Equal((0, 0), (pressed, released));

        w.MouseDown(p, MouseButton.Left);
        Assert.Equal((1, 0), (pressed, released));
        w.MouseUp(p, MouseButton.Left);
        Assert.Equal((1, 1), (pressed, released));

        // 押している間にもう一度押しても 1 回だけ
        w.MouseDown(p, MouseButton.Left);
        w.MouseDown(p, MouseButton.Left);
        Assert.Equal((2, 1), (pressed, released));
        w.MouseUp(p, MouseButton.Left);
        Assert.Equal((2, 2), (pressed, released));

        // 画面から外れてつかみが取られたら離したことにする
        w.MouseDown(p, MouseButton.Left);
        w.Content = null;
        Ui.Flush();
        Assert.Equal((3, 3), (pressed, released));
        w.MouseUp(p, MouseButton.Left);
        Assert.Equal((3, 3), (pressed, released));

        // 命令が無くても押せる
        w.Content = b;
        b.PressCommand = null;
        b.ReleaseCommand = null;
        Ui.Flush();
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Assert.False(b.IsHolding);
        w.Close();
    });

    [Theory]
    [InlineData(double.PositiveInfinity, 76)]
    [InlineData(10, JogWheel.MinDiameter)]
    [InlineData(100, 100)]
    [InlineData(500, JogWheel.MaxDiameter)]
    public void ジョグの大きさは高さに合わせ上限と下限に収める(double height, double expected) =>
        Assert.Equal(expected, JogWheel.DiameterFor(height));

    [Theory]
    [InlineData(0, -10, 0)]
    [InlineData(10, 0, 90)]
    [InlineData(0, 10, 180)]
    [InlineData(-10, 0, 270)]
    public void ジョグの角度は上が0で右回り(double x, double y, double expected) =>
        Assert.Equal(expected, JogWheel.AngleOf(new Point(0, 0), new Point(x, y)), 6);

    [Theory]
    [InlineData(10, 30, 20)]
    [InlineData(350, 10, 20)]
    [InlineData(10, 350, -20)]
    [InlineData(30, 10, -20)]
    public void ジョグの角度の差は0度をまたいでも小さい方(double from, double to, double expected) =>
        Assert.Equal(expected, JogWheel.AngleDelta(from, to), 6);

    [Fact]
    public void ジョグは左ボタンでつかんだときだけ回し命令が無くても動く() => Ui.Run(() =>
    {
        var moves = new List<double>();
        int ends = 0;
        var jog = new JogWheel
        {
            Width = 100,
            Height = 100,
            JogCommand = new RelayCommand(p => moves.Add((double)p!), null),
            JogEndCommand = new RelayCommand(() => ends++),
        };
        var w = new Window { Content = jog, Width = 200, Height = 200 };
        w.Show();
        Ui.Flush();
        var c = CenterOf(jog, w);

        // つかまずに動かす・右ボタン
        w.MouseMove(c + new Vector(30, 0));
        w.MouseDown(c + new Vector(0, -30), MouseButton.Right);
        w.MouseMove(c + new Vector(30, 0));
        w.MouseUp(c + new Vector(30, 0), MouseButton.Right);
        Assert.Empty(moves);
        Assert.Equal(0, ends);

        // 左回りは負
        w.MouseDown(c + new Vector(0, -30), MouseButton.Left);
        w.MouseMove(c + new Vector(-30, 0));
        Assert.Single(moves);
        Assert.True(moves[0] < 0);

        // 画面から外れてつかみが取られたら離したことにする
        w.Content = null;
        Ui.Flush();
        Assert.Equal(1, ends);
        w.MouseUp(c, MouseButton.Left);
        Assert.Equal(1, ends);

        // 命令が無い・実行できない命令
        w.Content = jog;
        jog.JogCommand = new RelayCommand(_ => moves.Add(0), _ => false);
        jog.JogEndCommand = null;
        Ui.Flush();
        w.MouseDown(c + new Vector(0, -30), MouseButton.Left);
        w.MouseMove(c + new Vector(30, 0));
        jog.JogCommand = null;
        w.MouseMove(c + new Vector(0, 30));
        w.MouseUp(c + new Vector(0, 30), MouseButton.Left);
        Assert.Single(moves);
        w.Close();
    });

    [Fact]
    public void ジョグは小さすぎると描かず色が無ければ既定の色で描く() => Ui.Run(() =>
    {
        var jog = new JogWheel { Width = 4, Height = 4, Angle = 45 };
        var w = new Window { Content = new StackPanel { Children = { jog, new JogWheel { Width = 60, Height = 60, Accent = null } } }, Width = 200, Height = 200 };
        w.Show();
        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(2, jog.Radius);
        w.Close();
    });

    [Fact]
    public void マスターとSYNCとループのボタンでデッキを操作する() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var d1 = vm.Deck1;
        var d2 = vm.Deck2;
        d1.KeyLock = false;
        d2.KeyLock = false;
        Load(w, d1, Wav("a.wav", 8));
        Load(w, d2, Wav("b.wav", 8));
        var master = InDeck<Button>(w, "Deck1", "MasterButton");
        Assert.False(master.IsEffectivelyEnabled);       // 解析前は押せない
        Assert.False(InDeck<Button>(w, "Deck1", "AutoLoopButton").IsEffectivelyEnabled);

        var done = new AnalysisResult(AnalysisStatus.Done, 8, new BeatGrid(120, 0), null, WaveformData.Empty);
        d1.ApplyAnalysis(done);
        d2.ApplyAnalysis(done with { Grid = new BeatGrid(125, 0) });
        Ui.Flush();
        Click(master);
        Assert.True(d1.IsMaster);
        Assert.Contains("on", master.Classes);

        var sync = InDeck<Button>(w, "Deck2", "SyncButton");
        Click(sync);
        Assert.True(d2.IsSyncOn);
        Assert.Contains("on", sync.Classes);
        Assert.Equal(-4, d2.TempoPercent, 6);
        Assert.Equal("120.0", InDeck<TextBlock>(w, "Deck2", "BpmText").Text);

        // ループ: 拍の数を半分にしてから自動ループ、全体波形の上に範囲を描く
        Assert.Equal("4", ((Button)InDeck<Button>(w, "Deck1", "AutoLoopButton")).Content);
        Click(InDeck<Button>(w, "Deck1", "LoopHalveButton"));
        Assert.Equal("2", InDeck<Button>(w, "Deck1", "AutoLoopButton").Content);
        Click(InDeck<Button>(w, "Deck1", "LoopDoubleButton"));
        Click(InDeck<Button>(w, "Deck1", "AutoLoopButton"));
        Pump(w, d1);
        Assert.True(d1.IsLooping);
        Assert.Contains("on", InDeck<Button>(w, "Deck1", "AutoLoopButton").Classes);
        var band = InDeck<BandWaveformView>(w, "Deck1", "BandOverview");
        Assert.Equal(0, band.LoopStart);
        Assert.Equal(2.0 / 8, band.LoopEnd, 6);

        // 手動ループ: IN を押すと光り、OUT で決まる
        Click(InDeck<Button>(w, "Deck1", "AutoLoopButton"));
        Pump(w, d1);
        var loopIn = InDeck<Button>(w, "Deck1", "LoopInButton");
        Assert.False(InDeck<Button>(w, "Deck1", "LoopOutButton").IsEffectivelyEnabled);
        d1.Deck.Seek(1.0);
        Pump(w, d1);
        Click(loopIn);
        Assert.Contains("on", loopIn.Classes);
        d1.Deck.Seek(3.0);
        Pump(w, d1);
        Click(InDeck<Button>(w, "Deck1", "LoopOutButton"));
        Pump(w, d1);
        Assert.DoesNotContain("on", loopIn.Classes);
        Assert.True(d1.IsLooping);
        Assert.Equal(1.0, d1.Deck.LoopInSeconds, 6);
        w.Close();
    });

    [Fact]
    public void ループの範囲は0から1に収めて細ければ2ピクセルにする()
    {
        var size = new Size(200, 30);
        Assert.Null(BandWaveformView.LoopRect(0, 0, size));
        Assert.Null(BandWaveformView.LoopRect(0.5, 0.4, size));
        Assert.Null(BandWaveformView.LoopRect(double.NaN, 0.4, size));
        Assert.Equal(new Rect(20, 0, 40, 30), BandWaveformView.LoopRect(0.1, 0.3, size));
        Assert.Equal(new Rect(0, 0, 200, 30), BandWaveformView.LoopRect(-1, 2, size));
        Assert.Equal(new Rect(100, 0, 2, 30), BandWaveformView.LoopRect(0.5, 0.501, size));
    }

    [Fact]
    public void ループの範囲を描いても落ちない() => Ui.Run(() =>
    {
        var band = new BandWaveformView { Width = 200, Height = 30, LoopStart = 0.2, LoopEnd = 0.4 };
        var w = new Window { Content = band, Width = 220, Height = 60 };
        w.Show();
        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        w.Close();
    });

    [Fact]
    public void ホットキューとメモリーキューとビートジャンプと移調のボタン() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        var d1 = vm.Deck1;
        d1.KeyLock = false;
        Load(w, d1, Wav("a.wav", 8));
        d1.ApplyAnalysis(new AnalysisResult(AnalysisStatus.Done, 8, new BeatGrid(120, 0), new MusicalKey(9, true), WaveformData.Empty));
        d1.Deck.Seek(2);
        Pump(w, d1);

        // ホットキュー C を置くと色が付き、全体波形に印が出る
        var pads = InDeck<ItemsControl>(w, "Deck1", "HotCuePads").GetVisualDescendants().OfType<Button>().Where(b => b.Name == "HotCueButton").ToList();
        Assert.Equal(8, pads.Count);
        Assert.Equal("C", pads[2].Content);
        Click(pads[2]);
        Ui.Flush();
        Assert.True(d1.HotCues[2].IsSet);
        Assert.Contains("set", pads[2].Classes);
        Assert.Same(CueBrushConverter.CueBrushes[2], pads[2].Background);
        Assert.Single(InDeck<BandWaveformView>(w, "Deck1", "BandOverview").CueMarks!);

        // 右クリックのメニューで消す
        var menu = pads[2].ContextMenu!;
        menu.Open(pads[2]);
        Ui.Flush();
        var delete = menu.Items.OfType<MenuItem>().Single(m => m.Name == "DeleteHotCueItem");
        Assert.True(delete.IsEffectivelyEnabled);
        delete.Command!.Execute(null);
        menu.Close();
        Ui.Flush();
        Assert.False(d1.HotCues[2].IsSet);
        Assert.DoesNotContain("set", pads[2].Classes);

        // メモリーキュー・ビートジャンプ
        Click(InDeck<Button>(w, "Deck1", "MemoryCueButton"));
        Assert.Single(d1.MemoryCues);
        Click(InDeck<Button>(w, "Deck1", "BeatJumpSizeButton"));
        Assert.Equal("16", InDeck<Button>(w, "Deck1", "BeatJumpSizeButton").Content);
        Click(InDeck<Button>(w, "Deck1", "BeatJumpSizeButton"));
        Click(InDeck<Button>(w, "Deck1", "BeatJumpForwardButton"));
        Pump(w, d1);
        Assert.Equal(2.5, d1.Deck.PositionSeconds, 2);
        Click(InDeck<Button>(w, "Deck1", "PrevCueButton"));
        Pump(w, d1);
        Assert.Equal(2, d1.Deck.PositionSeconds, 2);
        Click(InDeck<Button>(w, "Deck1", "BeatJumpBackButton"));
        Pump(w, d1);
        Assert.Equal(1.5, d1.Deck.PositionSeconds, 2);
        Click(InDeck<Button>(w, "Deck1", "NextCueButton"));
        Pump(w, d1);
        Assert.Equal(2, d1.Deck.PositionSeconds, 2);

        // 移調
        Click(InDeck<Button>(w, "Deck1", "KeyUpButton"));
        Assert.Equal("+1", InDeck<Button>(w, "Deck1", "KeyResetButton").Content);
        Assert.Equal("A#m（+1）", InDeck<TextBlock>(w, "Deck1", "KeyText").Text);
        Click(InDeck<Button>(w, "Deck1", "KeyDownButton"));
        Click(InDeck<Button>(w, "Deck1", "KeyDownButton"));
        Assert.Equal(-1, d1.KeyShift);
        Click(InDeck<Button>(w, "Deck1", "KeyResetButton"));
        Assert.Equal(0, d1.KeyShift);
        w.Close();
    });

    [Fact]
    public void マスターとキーの相性が良いデッキはキーの文字が緑() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        Load(w, vm.Deck1, Wav("a.wav", 4));
        Load(w, vm.Deck2, Wav("b.wav", 4));
        var done = new AnalysisResult(AnalysisStatus.Done, 4, new BeatGrid(120, 0), new MusicalKey(0, false), WaveformData.Empty);
        vm.Deck1.ApplyAnalysis(done);
        vm.Deck2.ApplyAnalysis(done with { Key = new MusicalKey(7, false) });
        vm.Sync.SetMaster(vm.Deck1);
        Pump(w, vm.Deck2);
        Assert.Contains("compatible", InDeck<TextBlock>(w, "Deck2", "KeyText").Classes);
        Assert.DoesNotContain("compatible", InDeck<TextBlock>(w, "Deck1", "KeyText").Classes);
        w.Close();
    });

    [Fact]
    public void ライブラリ大の配置ではデッキは曲名と全体波形だけ() => Ui.Run(() =>
    {
        var (w, vm) = Open(1280, 720);
        vm.Layout = ScreenLayout.Library;
        Ui.Flush();
        Assert.False(InDeck<Grid>(w, "Deck1", "PadRow").IsVisible);
        Assert.False(InDeck<Grid>(w, "Deck1", "DeckBody").IsVisible);
        vm.Layout = ScreenLayout.Standard;
        Ui.Flush();
        Assert.True(InDeck<Grid>(w, "Deck1", "PadRow").IsVisible);
        Assert.True(InDeck<Grid>(w, "Deck1", "DeckBody").IsVisible);
        w.Close();
    });

    [Theory]
    [InlineData(0.5, 96.5, 103.5)]
    [InlineData(-1, -3.5, 3.5)]
    [InlineData(2, 196.5, 203.5)]
    public void キュー点の印は位置を0から1に収めた三角(double progress, double left, double right)
    {
        var (l, r, tip) = BandWaveformView.CueTriangle(progress, 200);
        Assert.Equal(left, l.X, 6);
        Assert.Equal(right, r.X, 6);
        Assert.Equal((left + right) / 2, tip.X, 6);
        Assert.Equal(0, l.Y);
        Assert.Equal(BandWaveformView.CueMarkWidth, tip.Y);
    }

    [Fact]
    public void キュー点の印を描いても落ちない() => Ui.Run(() =>
    {
        var band = new BandWaveformView { Width = 200, Height = 30, CueMarks = [new CueMark(0.2, 0), new CueMark(0.6, -1)] };
        var w = new Window { Content = band, Width = 220, Height = 60 };
        w.Show();
        Ui.Flush();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        w.Close();
    });

    private static IStorageItem StorageFileOf(string path)
    {
        var type = typeof(IStorageItem).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile")!;
        return (IStorageItem)Activator.CreateInstance(type, new FileInfo(path))!;
    }
}
