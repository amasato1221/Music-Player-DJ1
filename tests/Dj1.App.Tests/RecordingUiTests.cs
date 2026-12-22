using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Recording;
using Dj1.Library;
using Dj1.P1Link.Locating;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Recording;

namespace Dj1.App.Tests;

/// <summary>ミックス録音の組み立てと画面（録音 テスト仕様書 3.9・3.10、T-R121〜R135）。</summary>
public sealed class RecordingUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-recui-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 21, 15, 4, 5, TimeSpan.FromHours(9)));
    private readonly ListLogger _log = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly List<IReadOnlyList<string>> _started = [];

    public RecordingUiTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string RecFolder => Path.Combine(_dir, "DJ1 録音");

    private P1Launcher Launcher(bool exists = true) => new(true, _dir, _dir, (_, args) => _started.Add(args), _ => exists);

    private AppHost Host(bool library = true, bool recording = true, bool p1 = true, bool playlistFolder = true) =>
        new(new AppHostOptions
        {
            MasterDevice = new FakeOutputDevice(),
            CueDevice = new FakeOutputDevice(),
            Settings = new MemorySettingsStore(),
            Logger = _log,
            Time = _time,
            Dialogs = _dialogs,
            CreateUpdateClient = _ => new FakeUpdateClient(),
            RequestShutdown = () => { },
            Library = library ? new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time) : null,
            LibraryDialogs = library ? new StubDialogs() : null,
            RecordingFolder = recording ? RecFolder : null,
            PickRecordingFolder = () => Task.FromResult<string?>(null),
            P1Launcher = p1 ? Launcher() : null,
            P1PlaylistFolder = playlistFolder ? Path.Combine(_dir, "p1-playlists") : null,
        });

    [Fact]
    public void T_R121_保存先があれば録音を組み立てP1の部品をライブラリへ渡す()
    {
        using var host = Host();
        var main = host.Start();
        Assert.NotNull(main.Recording);
        Assert.Same(main.Library!.P1, main.Recording!.P1 ?? main.Library.P1);
        Assert.NotNull(main.Library.P1);
        Assert.Equal(Path.Combine(_dir, "p1-playlists"), main.Library.P1PlaylistFolder);
        Assert.NotNull(main.Recording.PickFolder);
        Assert.NotNull(main.Recording.Confirm);
    }

    [Fact]
    public void T_R122_部品が無ければ組み立てない()
    {
        // 判定: ライブラリがある かつ P1 の部品がある（4.11）、保存先がある
        using (var host = Host(recording: false))
        {
            var main = host.Start();
            Assert.Null(main.Recording);
            Assert.NotNull(main.Library!.P1);
        }

        using (var host = Host(p1: false))
        {
            var main = host.Start();
            Assert.Null(main.Library!.P1);
            Assert.NotNull(main.Recording);
            Assert.Null(main.Recording!.P1);
        }

        using (var host = Host(library: false))
        {
            var main = host.Start();
            Assert.Null(main.Library);
            Assert.NotNull(main.Recording);
        }

        using (var host = Host(playlistFolder: false))
        {
            var main = host.Start();
            Assert.StartsWith(Path.GetTempPath(), main.Library!.P1PlaylistFolder, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task T_R123_止めると保存の窓を出し_問題はログに残す()
    {
        using var host = Host();
        var main = host.Start();
        RecordingSaveViewModel? shown = null;
        _dialogs.RecordingSave = vm =>
        {
            shown = vm;
            return Task.CompletedTask;
        };
        main.Recording!.ToggleCommand.Execute(null);
        Assert.True(main.IsPerforming);
        main.Recording.ToggleCommand.Execute(null);
        await Task.Yield();
        Assert.Contains("recordingsave", _dialogs.Shown);
        Assert.NotNull(shown);
        Assert.Equal(RecFolder, shown!.Folder);
        Assert.True(shown.CanOpenInP1);

        // 始められないときはログにも残す
        File.Delete(Directory.GetFiles(RecFolder).Single());
        Directory.Delete(RecFolder);
        File.WriteAllText(RecFolder, "ふさぐ");
        main.Recording.ToggleCommand.Execute(null);
        Assert.Contains(_log.Lines, e => e.Contains(MixRecordingViewModel.StartFailedText, StringComparison.Ordinal));
        File.Delete(RecFolder);
    }

    [Fact]
    public void T_R124_終了のときに録音中なら既定の名前で保存してログに残す()
    {
        var host = Host();
        var main = host.Start();
        main.Recording!.ToggleCommand.Execute(null);
        host.Dispose();
        Assert.True(File.Exists(Path.Combine(RecFolder, "DJ1 録音 2026-12-21 15-04.wav")));
        Assert.Contains(_log.Lines, e => e.Contains("終了のため録音を止めて保存しました", StringComparison.Ordinal));
    }

    [Fact]
    public void T_R125_録音していなければ終了のときに何も保存しない()
    {
        var host = Host();
        host.Start();
        host.Dispose();
        Assert.False(Directory.Exists(RecFolder));
        Assert.DoesNotContain(_log.Lines, e => e.Contains("終了のため録音", StringComparison.Ordinal));
        var noMain = Host();
        noMain.Dispose();
    }

    private static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    private static void Click(Button b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    /// <summary>画面の写真を残す（DJ1_SCREENSHOT_DIR があるときだけ保存する）。</summary>
    private static void SaveShot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var file = File.Create(Path.Combine(dir, name));
            frame!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private RecordingResult Recorded(string name, TimeSpan? duration = null)
    {
        Directory.CreateDirectory(RecFolder);
        string path = Path.Combine(RecFolder, name);
        File.WriteAllText(path, "wav");
        TimeSpan d = duration ?? new TimeSpan(0, 58, 12);
        return new RecordingResult([path], [d], d, 0, null);
    }

    private static IReadOnlyList<TracklistEntry> SampleEntries() =>
    [
        new(TimeSpan.Zero, "Neon Harbor (Extended)", "Kaito Mirai", "/m/1", 1, TimeSpan.FromMinutes(5)),
        new(TimeSpan.FromSeconds(348), "Paper Lanterns", "Sora & The Tide", "/m/2", 2, TimeSpan.FromMinutes(5)),
        new(TimeSpan.FromSeconds(680), "Midnight Circuit", "Ren Takeda", "/m/3", 1, TimeSpan.FromMinutes(5)),
        new(TimeSpan.FromSeconds(1025), "Glass Garden (P1 Mix)", "", "/m/4", 2, TimeSpan.FromMinutes(5)),
    ];

    private static Window Owner()
    {
        var owner = new Window { Width = 1280, Height = 720 };
        owner.Show();
        Ui.Flush();
        return owner;
    }

    [Fact]
    public void T_R126_保存の窓は名前と曲目を出し保存で閉じる() => Ui.RunAsync(async () =>
    {
        var owner = Owner();
        var vm = new RecordingSaveViewModel(Recorded("録音中.wav"), SampleEntries(), "DJ1 録音 2026-12-21 15-04", RecFolder) { P1 = Launcher() };
        var shown = new AvaloniaAppDialogs(owner).ShowRecordingSaveAsync(vm);
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<RecordingSaveWindow>().Single();
        Assert.Equal("DJ1 録音 2026-12-21 15-04", Find<TextBox>(window, "NameBox").Text);
        Assert.Equal(RecFolder, Find<TextBlock>(window, "FolderText").Text);
        Assert.Contains("58:12", Find<TextBlock>(window, "FormatText").Text, StringComparison.Ordinal);
        Assert.Equal(4, Find<ListBox>(window, "TracklistList").ItemCount);
        Assert.False(Find<TextBlock>(window, "NoTracklistText").IsVisible);
        Assert.False(Find<TextBlock>(window, "P1UnavailableText").IsVisible);
        Assert.True(Find<CheckBox>(window, "OpenInP1Box").IsEnabled);
        Assert.False(Find<Button>(window, "CloseButton").IsVisible);
        SaveShot(window, "録音の保存.png");

        Find<CheckBox>(window, "OpenInP1Box").IsChecked = true;
        Find<TextBox>(window, "NameBox").Text = "金曜の夜";
        Click(Find<Button>(window, "SaveButton"));
        await shown;
        Assert.True(File.Exists(Path.Combine(RecFolder, "金曜の夜.wav")));
        Assert.Equal(["--mode", "recorder", Path.Combine(RecFolder, "金曜の夜.wav")], _started.Single());
        owner.Close();
    });

    [Fact]
    public void T_R127_P1がなければ灰色と理由_曲目なしの案内_破棄で閉じる() => Ui.RunAsync(async () =>
    {
        var owner = Owner();
        var rec = Recorded("録音中.wav");
        var vm = new RecordingSaveViewModel(rec, [], "既定", RecFolder) { P1 = Launcher(exists: false), Confirm = (_, _) => Task.FromResult(true) };
        var shown = RecordingSaveWindow.ShowAsync(owner, vm);
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<RecordingSaveWindow>().Single();
        Assert.False(Find<CheckBox>(window, "OpenInP1Box").IsEnabled);
        Assert.True(Find<TextBlock>(window, "P1UnavailableText").IsVisible);
        Assert.True(Find<TextBlock>(window, "NoTracklistText").IsVisible);
        Assert.False(Find<ListBox>(window, "TracklistList").IsVisible);
        SaveShot(window, "録音の保存_P1なし.png");
        Click(Find<Button>(window, "DiscardButton"));
        await shown;
        Assert.False(File.Exists(rec.Files[0]));
        Assert.Empty(Directory.GetFiles(RecFolder));
        owner.Close();
    });

    [Fact]
    public void T_R128_窓を閉じたら今の名前で保存する_保存の後にP1を開けなければ閉じるボタン() => Ui.RunAsync(async () =>
    {
        var owner = Owner();
        var vm = new RecordingSaveViewModel(Recorded("a.wav"), [], "閉じた", RecFolder);
        var shown = RecordingSaveWindow.ShowAsync(owner, vm);
        Ui.Flush();
        owner.OwnedWindows.OfType<RecordingSaveWindow>().Single().Close();
        await shown;
        Assert.True(File.Exists(Path.Combine(RecFolder, "閉じた.wav")));

        var failing = new RecordingSaveViewModel(Recorded("b.wav"), [], "開けない", RecFolder)
        {
            P1 = new P1Launcher(true, _dir, _dir, (_, _) => throw new IOException("だめ"), _ => true),
        };
        failing.OpenInP1 = true;
        var second = RecordingSaveWindow.ShowAsync(owner, failing);
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<RecordingSaveWindow>().Single();
        Click(Find<Button>(window, "SaveButton"));
        Assert.True(Find<TextBlock>(window, "ErrorText").IsVisible);
        Assert.True(Find<Button>(window, "CloseButton").IsVisible);
        Assert.False(Find<Button>(window, "SaveButton").IsVisible);
        Click(Find<Button>(window, "CloseButton"));
        await second;
        await Assert.ThrowsAsync<ArgumentNullException>(() => RecordingSaveWindow.ShowAsync(owner, null!));
        owner.Close();
    });

    [Fact]
    public void T_R129_長い録音は分かれたことと欠けを知らせる() => Ui.RunAsync(async () =>
    {
        var owner = Owner();
        var rec = Recorded("x.wav", TimeSpan.FromHours(4)) with { DroppedFrames = 48000, Failure = new IOException("満杯") };
        rec = rec with { Files = [rec.Files[0], Path.Combine(RecFolder, "x (2).wav")] };
        var vm = new RecordingSaveViewModel(rec, [], "長い", RecFolder);
        var shown = RecordingSaveWindow.ShowAsync(owner, vm);
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<RecordingSaveWindow>().Single();
        Assert.True(Find<TextBlock>(window, "SplitText").IsVisible);
        Assert.True(Find<TextBlock>(window, "WarningText").IsVisible);
        window.Close();
        await shown;
        owner.Close();
    });

    [Fact]
    public void T_R130_上部バーの録音ボタンは録音があるときだけ出て押すと始め止める() => Ui.Run(() =>
    {
        var plain = new MainViewModel(new Dj1Settings(), _ => { }, _time);
        var window = new MainWindow { DataContext = plain, Width = 1280, Height = 720 };
        window.Show();
        Ui.Flush();
        var button = Find<Button>(window, "RecordButton");
        Assert.False(button.IsVisible);
        window.Close();

        using var host = Host();
        var main = host.Start();
        var withRec = new MainWindow { DataContext = main, Width = 1280, Height = 720 };
        withRec.Show();
        Ui.Flush();
        button = Find<Button>(withRec, "RecordButton");
        Assert.True(button.IsVisible);
        Assert.DoesNotContain("on", button.Classes);
        Assert.False(Find<TextBlock>(withRec, "RecordElapsed").IsVisible);
        Click(button);
        Assert.True(main.Recording!.IsRecording);
        Assert.Contains("on", button.Classes);
        Assert.True(Find<TextBlock>(withRec, "RecordElapsed").IsVisible);
        SaveShot(withRec, "録音中の上部バー.png");
        Click(button);
        Assert.False(main.Recording.IsRecording);
        withRec.Close();
    });
}
