using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Converters;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Library;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.App.Tests;

/// <summary>決めた答えを返す小さな窓。</summary>
internal sealed class StubDialogs : ILibraryDialogs
{
    public string? Name { get; set; } = "新しい名前";

    public Task<string?> PickPlaylistToOpenAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickPlaylistToSaveAsync(string suggestedName) => Task.FromResult<string?>(null);

    public Task<string?> AskNameAsync(string title, string initial) => Task.FromResult(Name);

    public Task<bool> ConfirmAsync(string message) => Task.FromResult(true);

    public List<TrackInfoViewModel> EditedInfos { get; } = [];

    public Task<bool> EditTrackInfoAsync(TrackInfoViewModel info)
    {
        EditedInfos.Add(info);
        return Task.FromResult(false);
    }
}

/// <summary>ファイル名を曲名にするタグの読み取り（Throw なら例外を投げる）。</summary>
internal sealed class StubTagReader : ITagReader
{
    public bool Throw { get; set; }

    public TrackTags? Read(string path) => Throw
        ? throw new InvalidOperationException("読めない")
        : new TrackTags(Path.GetFileNameWithoutExtension(path), "アーティスト", "アルバム", "House", 245);
}

/// <summary>ライブラリの画面・小さな窓・起動の組み立て（テスト仕様書 ライブラリ 12章）。</summary>
public sealed class LibraryUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-ui-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly StubDialogs _dialogs = new();
    private readonly StubTagReader _tags = new();
    private readonly Dj1Settings _settings = new();

    public LibraryUiTests()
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

    private MusicLibrary NewLibrary() => new(Path.Combine(_dir, "library"), new ListLogger(), _tags, _time);

    private string Song(string name)
    {
        string path = Path.Combine(_dir, "music", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    private static byte[] Png(uint color = 0xFF3FC5F0)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(16, 16));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(new Avalonia.Media.SolidColorBrush(color), new Rect(0, 0, 16, 16));
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    private (MainWindow Window, MainViewModel Main, LibraryViewModel Library) OpenMain(MusicLibrary lib, double width = 1600, double height = 900)
    {
        var main = new MainViewModel(_settings, _ => { }, _time);
        var library = new LibraryViewModel(lib, () => _settings.Library.Folders, _dialogs, a => a(), _time);
        main.Library = library;
        var window = new MainWindow { DataContext = main, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, main, library);
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new InvalidOperationException(name);

    private static void Click(Control b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    [Fact]
    public void ライブラリを入れる前は読み込み中と出す() => Ui.Run(() =>
    {
        var main = new MainViewModel(_settings, _ => { }, _time);
        var w = new MainWindow { DataContext = main };
        w.Show();
        Ui.Flush();
        Assert.True(Find<Border>(w, "LibraryLoading").IsEffectivelyVisible);
        Assert.False(Find<LibraryView>(w, "LibraryPanel").IsEffectivelyVisible);
        w.Close();
    });

    [Fact]
    public void 曲一覧とツリーを出し検索で絞れる() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        lib.Tracks.Add(Song("夜明け.mp3"), new TrackTags("夜明け", "DJ A", "盤", "House", 245, Png(), "image/png"), TrackSources.Local);
        lib.Tracks.Add(Song("夕焼け.mp3"), new TrackTags("夕焼け", "DJ B", "盤", "Techno", 61), TrackSources.Local);
        lib.Playlists.CreatePlaylist("金曜");
        var (w, _, library) = OpenMain(lib);

        Assert.False(Find<Border>(w, "LibraryLoading").IsEffectivelyVisible);
        var list = Find<ListBox>(w, "TrackList");
        Assert.Equal(2, list.ItemCount);
        Assert.Equal("2 曲", Find<TextBlock>(w, "StatusLabel").Text);
        Assert.Contains(w.GetVisualDescendants().OfType<Image>(), i => i.Source is not null);
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "金曜");

        Find<TextBox>(w, "SearchBox").Text = "techno";
        Ui.Flush();
        Assert.Equal(1, list.ItemCount);
        Assert.Equal("夕焼け", library.Rows[0].Title);
        w.Close();
    });

    [Fact]
    public void ボタンでプレイリストを作り名前を変える() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        var (w, _, library) = OpenMain(lib);

        Assert.False(Find<Button>(w, "RenameButton").IsEffectivelyEnabled);
        _dialogs.Name = "金曜";
        Click(Find<Button>(w, "NewPlaylistButton"));
        Assert.Equal("金曜", library.SelectedNode!.Name);
        Assert.True(Find<Button>(w, "RenameButton").IsEffectivelyEnabled);
        Assert.True(Find<Button>(w, "ExportButton").IsEffectivelyEnabled);

        _dialogs.Name = "土曜";
        Click(Find<Button>(w, "RenameButton"));
        Assert.Equal("土曜", lib.Playlists.All.Single().Name);
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "土曜");
        w.Close();
    });

    [Theory]
    [InlineData(1280, 720, ScreenLayout.Standard)]
    [InlineData(1280, 720, ScreenLayout.Waveform)]
    [InlineData(1280, 720, ScreenLayout.Library)]
    public void 曲名が長くても最小の大きさで右にはみ出さない(double width, double height, ScreenLayout layout) => Ui.Run(() =>
    {
        var lib = NewLibrary();
        string longName = string.Concat(Enumerable.Repeat("とても長い曲名", 30));
        lib.Tracks.Add(Song("long.mp3"), new TrackTags(longName, longName, longName, "", 245), TrackSources.Local);
        _settings.Display.Layout = layout;
        var (w, _, _) = OpenMain(lib, width, height);

        foreach (var c in Find<LibraryView>(w, "LibraryPanel").GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width, 0), w)!.Value;
            Assert.True(p.X <= width + 0.5, $"{c.GetType().Name} {c.Name} が右にはみ出しています（{p.X}）");
        }

        w.Close();
    });

    [Fact]
    public void ライブラリの画面写真を撮れる() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        string[] titles = ["Sunrise Groove", "夜明けのビート", "Night Drive", "Deep Ocean", "ゆうやけ"];
        for (int i = 0; i < titles.Length; i++)
        {
            var t = lib.Tracks.Add(Song($"{i}.mp3"), new TrackTags(titles[i], $"DJ {(char)('A' + i)}", "Album", "House", 200 + (i * 17), i % 2 == 0 ? Png() : null, "image/png"), TrackSources.Local);
            lib.Tracks.SetAnalysis(t.Id, 120 + i * 2, i % 2 == 0 ? "Am" : "C");
            lib.Tracks.SetRating(t.Id, i);
        }

        var f = lib.Playlists.CreateFolder("イベント");
        lib.Playlists.CreatePlaylist("金曜の夜", f.Id);
        lib.Playlists.CreatePlaylist("ウォームアップ");
        _settings.Display.Layout = ScreenLayout.Library;
        var (w, _, _) = OpenMain(lib);
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var file = File.Create(Path.Combine(dir, "main-library.png"));
            frame!.Save(file, new PngBitmapEncoderOptions());
        }

        w.Close();
    });

    [Theory]
    [InlineData("  金曜  ", "OkButton", "金曜")]
    [InlineData("   ", "OkButton", null)]
    [InlineData("金曜", "CancelButton", null)]
    public void 名前の入力の窓(string text, string button, string? expected) => Ui.RunAsync(async () =>
    {
        var owner = new Window();
        owner.Show();
        var task = NameInputWindow.ShowAsync(owner, "新しいプレイリスト", "最初");
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<NameInputWindow>().Single();
        Assert.Equal("新しいプレイリスト", dialog.Title);
        var box = Find<TextBox>(dialog, "NameBox");
        Assert.Equal("最初", box.Text);
        box.Text = text;
        Click(Find<Button>(dialog, button));
        Assert.Equal(expected, await task);
        owner.Close();
    });

    [Fact]
    public void 名前の欄が空でもOKはnull() => Ui.RunAsync(async () =>
    {
        var owner = new Window();
        owner.Show();
        var task = NameInputWindow.ShowAsync(owner, "題", "x");
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<NameInputWindow>().Single();
        Find<TextBox>(dialog, "NameBox").Text = null;
        Click(Find<Button>(dialog, "OkButton"));
        Assert.Null(await task);
        owner.Close();
    });

    [Theory]
    [InlineData("YesButton", true)]
    [InlineData("NoButton", false)]
    public void 確認の窓(string button, bool expected) => Ui.RunAsync(async () =>
    {
        var owner = new Window();
        owner.Show();
        var task = ConfirmWindow.ShowAsync(owner, "消しますか？");
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<ConfirmWindow>().Single();
        Assert.Equal("消しますか？", Find<TextBlock>(dialog, "MessageText").Text);
        Click(Find<Button>(dialog, button));
        Assert.Equal(expected, await task);
        owner.Close();
    });

    [Fact]
    public void 設定のライブラリのページでフォルダを加えて外す() => Ui.Run(() =>
    {
        string? picked = "/music/new";
        var folders = new LibraryFoldersViewModel(["/music/a"], () => Task.FromResult<string?>(picked));
        var vm = new SettingsViewModel(new AudioSettings(), Array.Empty<AudioDeviceInfo>(), false, (_, _) => { }) { LibraryFolders = folders };
        var w = new SettingsWindow { DataContext = vm };
        w.Show();
        Ui.Flush();
        Assert.True(Find<StackPanel>(w, "AudioPage").IsEffectivelyVisible);
        Assert.False(Find<Grid>(w, "LibraryPage").IsEffectivelyVisible);

        Find<ListBox>(w, "PageList").SelectedIndex = 4;
        Ui.Flush();
        Assert.False(Find<StackPanel>(w, "AudioPage").IsEffectivelyVisible);
        Assert.True(Find<Grid>(w, "LibraryPage").IsEffectivelyVisible);
        Assert.Equal(1, Find<ListBox>(w, "FolderList").ItemCount);

        Click(Find<Button>(w, "AddFolderButton"));
        Assert.Equal(["/music/a", "/music/new"], folders.Folders);
        Click(Find<Button>(w, "RemoveFolderButton"));
        Assert.Equal(["/music/a"], folders.Folders);

        Find<ListBox>(w, "PageList").SelectedIndex = 1;
        Ui.Flush();
        Assert.True(Find<TextBlock>(w, "PreparingPage").IsEffectivelyVisible);
        w.Close();
    });

    [Fact]
    public void ジャケットの変換() => Ui.Run(() =>
    {
        var c = ArtworkConverter.Instance;
        string png = Path.Combine(_dir, "a.png");
        File.WriteAllBytes(png, Png());
        string broken = Path.Combine(_dir, "b.png");
        File.WriteAllText(broken, "画像ではない");

        Assert.IsType<Bitmap>(c.Convert(png, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Null(c.Convert(null, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Null(c.Convert(Path.Combine(_dir, "none.png"), typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Null(c.Convert(broken, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Throws<NotSupportedException>(() => c.ConvertBack(null, typeof(object), null, CultureInfo.InvariantCulture));
    });

    // ---- 起動の組み立て（AppHost） ----

    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();
    private readonly ListLogger _log = new();

    private AppHost Host(
        MusicLibrary? lib,
        Func<SettingsViewModel, Task<bool>> show,
        bool withPicker = true,
        bool withDialogs = true,
        Action<Action>? post = null) =>
        new(new AppHostOptions
        {
            MasterDevice = _master,
            CueDevice = _cue,
            Settings = _store,
            Logger = _log,
            Time = _time,
            Dialogs = new FakeDialogs { Settings = show },
            CreateUpdateClient = _ => new FakeUpdateClient(),
            RequestShutdown = () => { },
            Post = post ?? (action => action()),
            Library = lib,
            LibraryDialogs = withDialogs ? _dialogs : null,
            PickLibraryFolder = withPicker ? () => Task.FromResult<string?>(Path.Combine(_dir, "music2")) : null,
        });

    [Fact]
    public async Task 起動時にライブラリを作り登録フォルダを調べる()
    {
        Song("a.mp3");
        _store.Sections[Dj1SettingsService.LibrarySection] = new LibrarySettings { Folders = [Path.Combine(_dir, "music")] };
        var lib = NewLibrary();
        using var host = Host(lib, _ => Task.FromResult(false));

        var main = host.Start();
        await host.LibraryScan!;

        Assert.NotNull(main.Library);
        Assert.Single(lib.Tracks.All);
        Assert.Equal(["a"], main.Library!.Rows.Select(r => r.Title));
        Assert.StartsWith("取り込み: 追加 1 曲", main.Library.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public void 画面のスレッドへの受け渡しを使う()
    {
        var posted = new List<Action>();
        var lib = NewLibrary();
        using var host = Host(lib, _ => Task.FromResult(false), withPicker: false, post: posted.Add);
        var main = host.Start();

        lib.Tracks.Add(Song("a.mp3"), TrackTags.FromFileName("a.mp3"), TrackSources.Local);
        Assert.Empty(main.Library!.Rows);   // まだ画面のスレッドで動いていない
        posted.ForEach(a => a());
        Assert.Single(main.Library.Rows);
    }

    [Fact]
    public void ライブラリか小さな窓がなければライブラリの画面は作らない()
    {
        using (var host = Host(null, _ => Task.FromResult(false)))
        {
            Assert.Null(host.Start().Library);
            Assert.Null(host.LibraryScan);
        }

        using var host2 = Host(NewLibrary(), _ => Task.FromResult(false), withDialogs: false);
        Assert.Null(host2.Start().Library);
    }

    [Fact]
    public async Task 調べるのに失敗してもアプリは止めずログに残す()
    {
        Song("a.mp3");
        _store.Sections[Dj1SettingsService.LibrarySection] = new LibrarySettings { Folders = [Path.Combine(_dir, "music")] };
        _tags.Throw = true;
        using var host = Host(NewLibrary(), _ => Task.FromResult(false));

        host.Start();
        await host.LibraryScan!;

        Assert.Contains(_log.Lines, l => l.StartsWith("ERROR ライブラリのフォルダを調べられませんでした", StringComparison.Ordinal));
    }

    // 判定: 保存した && ライブラリのページがある && フォルダが変わった → 調べ直す
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, false)]
    public async Task 設定でフォルダを変えて保存すると調べ直す(bool save, bool withPicker, bool addFolder, bool rescanned)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "music2"));
        File.WriteAllText(Path.Combine(_dir, "music2", "b.mp3"), "x");
        var lib = NewLibrary();
        using var host = Host(lib, async vm =>
        {
            Assert.Equal(withPicker, vm.LibraryFolders is not null);
            if (addFolder)
            {
                await vm.LibraryFolders!.AddAsync();
            }

            return save;
        }, withPicker);
        host.Start();
        Task? first = host.LibraryScan;

        await host.OpenSettingsAsync();

        Assert.Equal(rescanned, !ReferenceEquals(first, host.LibraryScan));
        await host.LibraryScan!;
        Assert.Equal(rescanned ? 1 : 0, lib.Tracks.All.Count);
        var saved = _store.Sections.TryGetValue(Dj1SettingsService.LibrarySection, out object? v) ? (LibrarySettings)v : null;
        Assert.Equal(save && addFolder, saved?.Folders.Count == 1);
    }
}
