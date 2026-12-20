using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dj1.Analysis.Models;
using Dj1.Analysis.Storage;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Library;

namespace Dj1.App.Tests;

/// <summary>曲の情報の画面・右クリック・元に戻すのキー・起動の組み立て（曲情報と元に戻す_テスト仕様書 6章）。</summary>
public sealed class TrackInfoUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-infoui-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));

    public TrackInfoUiTests()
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

    private MusicLibrary NewLibrary() => new(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time);

    private LibraryTrack AddSong(MusicLibrary lib, string name)
    {
        string path = Path.Combine(_dir, "music", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return lib.Tracks.Add(path, TrackTags.FromFileName(name), TrackSources.Local);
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

    // DJ1_SCREENSHOT_DIR があれば窓の写真を残す（説明・確認用）
    private static void Shot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        if (dir is null)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        using var frame = w.CaptureRenderedFrame()!;
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        frame.Save(file, new PngBitmapEncoderOptions());
    }

    private TrackInfoViewModel Info(LibraryTrack t) => new(t, new AnalyzedValues(128, 0.1, "Am"), () => 3.0, KeyNotation.Name, _time);

    // ---- 6.1 曲の情報の窓 ----

    [Fact]
    public void W_01_OKで正しければ閉じてtrue() => Ui.RunAsync(async () =>
    {
        var lib = NewLibrary();
        LibraryTrack a = AddSong(lib, "a.mp3");
        lib.Tracks.SetAnalysis(a.Id, 128, "Am");
        var info = Info(a);
        var owner = new Window();
        owner.Show();
        var task = TrackInfoWindow.ShowAsync(owner, info);
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<TrackInfoWindow>().Single();
        Assert.Equal("曲の情報 — a", dialog.Title);
        Assert.True(Find<TextBox>(dialog, "TitleBox").IsFocused);
        Assert.False(Find<TextBlock>(dialog, "ErrorLabel").IsVisible);

        Find<TextBox>(dialog, "TitleBox").Text = "直した";
        Click(Find<Button>(dialog, "DoubleButton"));
        Assert.Equal("256.00", Find<TextBox>(dialog, "BpmBox").Text);
        Click(Find<Button>(dialog, "ShiftForward10Button"));
        Assert.Equal("0.110", Find<TextBox>(dialog, "FirstBeatBox").Text);
        Shot(dialog, "track-info");
        Click(Find<Button>(dialog, "OkButton"));

        Assert.True(await task);
        Assert.Equal("直した", info.Result!.Title);
        Assert.Equal(256, info.Result.Bpm);
        owner.Close();
    });

    [Fact]
    public void W_02_誤りがあれば窓に残して理由を出し_キャンセルでfalse() => Ui.RunAsync(async () =>
    {
        var lib = NewLibrary();
        var info = Info(AddSong(lib, "a.mp3"));
        var owner = new Window();
        owner.Show();
        var task = TrackInfoWindow.ShowAsync(owner, info);
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<TrackInfoWindow>().Single();
        Find<TextBox>(dialog, "BpmBox").Text = "10";
        Click(Find<Button>(dialog, "OkButton"));
        Assert.True(dialog.IsVisible);
        Assert.True(Find<TextBlock>(dialog, "ErrorLabel").IsVisible);
        Assert.Contains("30〜300", Find<TextBlock>(dialog, "ErrorLabel").Text);
        Shot(dialog, "track-info-error");

        Click(Find<Button>(dialog, "CancelButton"));
        Assert.False(await task);
        Assert.Null(info.Result);

        // 中身のない窓で OK を押しても何もしない
        var empty = new TrackInfoWindow();
        empty.OnOk(null, new RoutedEventArgs());
        owner.Close();
    });

    [Fact]
    public void W_03_拍とキーのボタンと解析の値に戻す() => Ui.RunAsync(async () =>
    {
        var lib = NewLibrary();
        var info = Info(AddSong(lib, "a.mp3"));
        var owner = new Window { Width = 800, Height = 800 };
        owner.Show();
        var task = TrackInfoWindow.ShowAsync(owner, info);
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<TrackInfoWindow>().Single();
        Find<TextBox>(dialog, "BpmBox").Text = "120";
        Click(Find<Button>(dialog, "AlignButton"));   // デッキの位置 3.0 秒 → 0.000
        Assert.Equal("0.000", Find<TextBox>(dialog, "FirstBeatBox").Text);
        Click(Find<Button>(dialog, "ShiftBack1Button"));
        Assert.Equal("0.499", Find<TextBox>(dialog, "FirstBeatBox").Text);
        Click(Find<Button>(dialog, "ShiftBack10Button"));
        Click(Find<Button>(dialog, "ShiftForward1Button"));
        Assert.Equal("0.490", Find<TextBox>(dialog, "FirstBeatBox").Text);
        Click(Find<Button>(dialog, "HalfButton"));
        Assert.Equal("60.00", Find<TextBox>(dialog, "BpmBox").Text);
        Click(Find<Button>(dialog, "TapButton"));
        Find<ComboBox>(dialog, "KeyCombo").SelectedIndex = 1;
        Assert.Equal("BPM・拍の位置・キーは手直し済み（解析で上書きしません）", Find<TextBlock>(dialog, "EditStateLabel").Text);

        Click(Find<Button>(dialog, "ResetButton"));
        Assert.Equal("128.00", Find<TextBox>(dialog, "BpmBox").Text);
        Assert.Equal("BPM・拍の位置・キーは解析の値です", Find<TextBlock>(dialog, "EditStateLabel").Text);
        Find<ComboBox>(dialog, "RatingCombo").SelectedItem = 5;
        Click(Find<Button>(dialog, "OkButton"));
        Assert.True(await task);
        Assert.Equal(5, info.Result!.Rating);
        owner.Close();
    });

    // ---- 6.2 一覧の右クリックと元に戻すのキー ----

    private (MainWindow Window, LibraryViewModel Library) OpenMain(MusicLibrary lib, bool withLibrary = true)
    {
        var main = new MainViewModel(new Dj1Settings(), _ => { }, _time);
        var library = new LibraryViewModel(lib, () => [], new StubDialogs(), a => a(), _time);
        if (withLibrary)
        {
            main.Library = library;
        }

        var w = new MainWindow { DataContext = main, Width = 1600, Height = 900 };
        w.Show();
        Ui.Flush();
        return (w, library);
    }

    [Fact]
    public void W_04_右クリックに曲の情報と元に戻す_やり直すがある() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        AddSong(lib, "a.mp3");
        var (w, library) = OpenMain(lib);
        var list = Find<ListBox>(w, "TrackList");
        library.SelectedRow = library.Rows.Single();
        list.ContextMenu!.Open(list);
        Ui.Flush();
        MenuItem edit = list.ContextMenu.Items.OfType<MenuItem>().Single(m => m.Name == "EditInfoMenu");
        MenuItem undo = list.ContextMenu.Items.OfType<MenuItem>().Single(m => m.Name == "UndoMenu");
        MenuItem redo = list.ContextMenu.Items.OfType<MenuItem>().Single(m => m.Name == "RedoMenu");
        Assert.Same(library.EditInfoCommand, edit.Command);
        Assert.True(edit.IsEffectivelyEnabled);
        Assert.Same(library.UndoCommand, undo.Command);
        Assert.Same(library.RedoCommand, redo.Command);
        Assert.False(undo.IsEffectivelyEnabled);
        list.ContextMenu.Close();
        w.Close();
    });

    // 判定: Ctrl / ⌘ × Z / Y × Shift、ライブラリあり / なし、文字の入力欄か
    [Theory]
    [InlineData(PhysicalKey.Z, RawInputModifiers.Control, "undo")]
    [InlineData(PhysicalKey.Z, RawInputModifiers.Meta, "undo")]
    [InlineData(PhysicalKey.Y, RawInputModifiers.Control, "redo")]
    [InlineData(PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift, "redo")]
    [InlineData(PhysicalKey.Z, RawInputModifiers.None, "none")]
    [InlineData(PhysicalKey.X, RawInputModifiers.Control, "none")]
    public void W_05_CtrlとZで元に戻しCtrlとYでやり直す(PhysicalKey key, RawInputModifiers modifiers, string expected) => Ui.Run(() =>
    {
        var lib = NewLibrary();
        LibraryTrack a = AddSong(lib, "a.mp3");
        var (w, library) = OpenMain(lib);
        library.Editor.SetRating(a.Id, 5);
        library.Editor.SetRating(a.Id, 3);
        library.Editor.Undo();   // 評価 5、やり直せる状態

        w.KeyPressQwerty(key, modifiers);
        Ui.Flush();

        int rating = expected switch { "undo" => 0, "redo" => 3, _ => 5 };
        Assert.Equal(rating, a.Rating);
        w.Close();
    });

    [Fact]
    public void W_06_文字の入力欄とライブラリがないときはキーを横取りしない() => Ui.Run(() =>
    {
        var lib = NewLibrary();
        LibraryTrack a = AddSong(lib, "a.mp3");
        var (w, library) = OpenMain(lib);
        library.Editor.SetRating(a.Id, 5);
        var search = Find<TextBox>(w, "SearchBox");
        var e = new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control, RoutedEvent = InputElement.KeyDownEvent, Source = search };
        w.OnPreviewKeyDown(w, e);
        Assert.False(e.Handled);
        Assert.Equal(5, a.Rating);
        Assert.True(MainWindow.IsTyping(search));
        Assert.False(MainWindow.IsTyping(w));
        w.Close();

        var (w2, _) = OpenMain(lib, withLibrary: false);
        var e2 = new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control, RoutedEvent = InputElement.KeyDownEvent, Source = w2 };
        w2.OnPreviewKeyDown(w2, e2);
        Assert.False(e2.Handled);
        w2.Close();
    });

    // ---- 6.3 起動の組み立て（AppHost） ----

    private sealed class LongDecoder : ITrackDecoder
    {
        public TrackAudio Decode(string path, CancellationToken cancellationToken) => TrackAudio.FromSamples(new float[48000 * 2 * 8]);
    }

    private AppHost Host(MusicLibrary lib) => new(new AppHostOptions
    {
        MasterDevice = new FakeOutputDevice(),
        CueDevice = new FakeOutputDevice(),
        Settings = new MemorySettingsStore(),
        Logger = new ListLogger(),
        Time = _time,
        Dialogs = new FakeDialogs(),
        CreateUpdateClient = _ => new FakeUpdateClient(),
        RequestShutdown = () => { },
        Post = _ => { },
        Library = lib,
        LibraryDialogs = new StubDialogs(),
        TrackDecoder = new LongDecoder(),
        OpenForAnalysis = _ => throw new IOException("開けない"),
        AnalysisFolder = Path.Combine(_dir, "analysis"),
    });

    [Fact]
    public async Task W_07_解析の値とデッキの位置を曲の情報の画面へ渡す()
    {
        var lib = NewLibrary();
        LibraryTrack a = AddSong(lib, "a.mp3");
        LibraryTrack b = AddSong(lib, "b.mp3");
        lib.Tracks.SetAnalysis(a.Id, 128, "Am");
        lib.Tracks.SetAnalysis(b.Id, 120, "C");
        new AnalysisStore(Path.Combine(_dir, "analysis")).Save(
            a.Id, new AnalysisResult(AnalysisStatus.Done, 60, new BeatGrid(128, 0.1), new MusicalKey(9, true), WaveformData.Empty), new AnalysisOptions());
        using var host = Host(lib);
        MainViewModel main = host.Start();
        LibraryViewModel library = main.Library!;
        Assert.All(main.Decks, d => Assert.Same(library.Editor, d.Editor));

        Assert.Equal(new AnalyzedValues(128, 0.1, "Am"), library.AnalyzedValuesOf!(a.Id));
        Assert.Null(library.AnalyzedValuesOf(b.Id));          // 保存した結果がない
        Assert.Null(library.AnalyzedValuesOf("a/b"));         // ファイル名にできない ID（読めない）は null
        Assert.Null(host.Analysis!.LoadAnalyzed("なし"));

        Assert.Null(library.PlayheadOf!(a.Id));               // どのデッキにも載っていない
        await main.Decks[1].LoadFileAsync(a.Path, null, null, a.Id);
        main.Decks[1].Deck.Read(new float[960]);   // 音声スレッドの代わりに読み出して状態を進める
        main.Decks[1].Refresh();
        main.Decks[1].Deck.Seek(2.5);
        main.Decks[1].Deck.Read(new float[2]);   // 位置の移動は次の読み出しで効く
        Assert.Equal(2.5, library.PlayheadOf(a.Id)!.Value, 2);
        Assert.Null(library.PlayheadOf(b.Id));
    }
}
