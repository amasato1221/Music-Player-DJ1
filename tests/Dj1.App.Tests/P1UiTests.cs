using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.P1Link.Stems;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Library;
using Dj1.ViewModels.P1;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Platform;
using NAudio.Wave;

namespace Dj1.App.Tests;

/// <summary>決めたとおりに動く、パートを作る部品（Disposable なら閉じたことを覚える）。</summary>
internal class AppStubSeparator : IStemSeparator
{
    public bool IsModelInstalled { get; set; } = true;

    public string ModelPath => "model.onnx";

    public string? ModelFolder { get; set; }

    public int Downloads { get; private set; }

    public Task DownloadModelAsync(Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        Downloads++;
        IsModelInstalled = true;
        return Task.CompletedTask;
    }

    public IReadOnlyList<(StemKind Kind, string Path)> Separate(string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken) =>
        [(StemKind.Drums, Path.Combine(outputFolder, "drums.wav"))];
}

/// <summary>閉じたことを覚える、パートを作る部品。</summary>
internal sealed class DisposableStubSeparator : AppStubSeparator, IDisposable
{
    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

/// <summary>決めた長さを返す読み込み。</summary>
internal sealed class LengthDecoder(double seconds) : IAudioDecoder
{
    public WaveFormat WaveFormat => WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    public TimeSpan CurrentTime { get; set; }

    public TimeSpan TotalTime => TimeSpan.FromSeconds(seconds);

    public int Read(Span<float> buffer) => 0;

    public void Dispose()
    {
    }
}

/// <summary>何も選ばない「P1 から取り込み」の選択。</summary>
internal sealed class NoP1Dialogs : IP1ImportDialogs
{
    public Task<string?> PickPlaylistAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
}

/// <summary>P1 連携の組み立てと画面（P1連携_テスト仕様書 3.12、T-U01〜U10）。</summary>
public sealed class P1UiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-p1ui-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly MemorySettingsStore _store = new();
    private readonly ListLogger _log = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly List<Action> _posted = [];
    private readonly AppPaths _p1Paths;
    private AppStubSeparator _separator = new();

    public P1UiTests()
    {
        Directory.CreateDirectory(_dir);
        _p1Paths = AppPaths.Create(OsKind.Windows, f => Path.Combine(_dir, "p1", f.ToString()));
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

    /// <summary>組み立てる（omit に名前を入れた P1 連携の部品は渡さない）。</summary>
    private AppHost Host(MusicLibrary? lib, string? omit = null, Func<string, IAudioDecoder>? open = null, bool withP1Dialogs = true) =>
        new(new AppHostOptions
        {
            MasterDevice = new FakeOutputDevice(),
            CueDevice = new FakeOutputDevice(),
            Settings = _store,
            Logger = _log,
            Time = _time,
            Dialogs = _dialogs,
            CreateUpdateClient = _ => new FakeUpdateClient(),
            RequestShutdown = () => { },
            Post = a =>
            {
                lock (_posted)
                {
                    _posted.Add(a);
                }
            },
            Library = lib,
            LibraryDialogs = new StubDialogs(),
            OpenForAnalysis = open,
            P1Paths = omit == "paths" ? null : _p1Paths,
            StemsFolder = omit == "stems" ? null : Path.Combine(_dir, "stems"),
            ModelFolder = omit == "model" ? null : Path.Combine(_dir, "models"),
            CreateStemSeparator = omit == "create" ? null : folder =>
            {
                _separator.ModelFolder = folder;
                return _separator;
            },
            P1ImportDialogs = withP1Dialogs ? new NoP1Dialogs() : null,
        });

    /// <summary>画面のスレッドに来た処理を動かしながら、条件が揃うまで待つ。</summary>
    private async Task RunUntil(Func<bool> condition)
    {
        for (int i = 0; i < 500; i++)
        {
            Action[] actions;
            lock (_posted)
            {
                actions = [.. _posted];
                _posted.Clear();
            }

            foreach (Action a in actions)
            {
                a();
            }

            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("paths")]
    [InlineData("stems")]
    [InlineData("model")]
    [InlineData("create")]
    public void T_U01_部品がそろったときだけパートの準備とつなぐ_デッキはいつもパートで鳴らせる(string? omit)
    {
        var lib = NewLibrary();
        _store.Sections[Dj1SettingsService.LibrarySection] = new LibrarySettings { P1Folders = ["/p1export"] };
        using var host = Host(lib, omit);
        var main = host.Start();

        Assert.All(main.Decks, d => Assert.Same(lib.Stems, d.StemStore));
        Assert.Equal(["/p1export"], main.Library!.P1Folders());
        Assert.Equal(omit is null, host.Stems is not null);
        Assert.Equal(omit is null, host.StemSeparator is not null);
        Assert.Equal(omit is null, host.P1 is not null);
        if (omit is null)
        {
            Assert.False(host.P1!.IsInstalled);
            Assert.Equal(Path.Combine(_dir, "models"), _separator.ModelFolder);   // P1 が無いので DJ1 のフォルダ
        }
    }

    [Fact]
    public void T_U02_ライブラリが無ければP1連携もつながない()
    {
        using var host = Host(null);
        host.Start();
        Assert.Null(host.Stems);
        Assert.Null(host.P1);
    }

    [Fact]
    public async Task T_U03_演奏中は作らず_演奏が止まると作る()
    {
        var lib = NewLibrary();
        var track = AddSong(lib, "a.mp3");
        using var host = Host(lib);
        var main = host.Start();

        main.IsPerforming = true;
        Assert.True(host.Stems!.Preparer.IsPlaying);
        main.SetFourDecksCommand.Execute(null);   // ほかの値の知らせでは変えない
        Assert.True(host.Stems.Preparer.IsPlaying);

        host.Stems.Prepare(track);
        await RunUntil(() => host.Stems.StatusOf(track.Id) == LibraryStemLink.QueuedText);
        main.IsPerforming = false;
        await RunUntil(() => lib.Stems.Has(track.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task T_U04_モデルが無ければ準備の窓を出し_取得できたら続ける(bool install)
    {
        var lib = NewLibrary();
        var track = AddSong(lib, "a.mp3");
        _separator.IsModelInstalled = false;
        _dialogs.StemModel = vm => Task.FromResult(install && vm.DownloadAsync().Result);
        using var host = Host(lib);
        host.Start();

        host.Stems!.Prepare(track);
        await RunUntil(() => _dialogs.Shown.Contains("stemmodel"));
        if (install)
        {
            await RunUntil(() => lib.Stems.Has(track.Id));
            Assert.Equal(1, _separator.Downloads);
        }
        else
        {
            await Task.Delay(50);
            Assert.False(lib.Stems.Has(track.Id));
            Assert.False(await host.OpenStemModelAsync());
        }
    }

    [Fact]
    public async Task T_U05_つないでいなければ準備の窓も取り込みの窓も出さない()
    {
        using var host = Host(NewLibrary(), "paths");
        host.Start();
        Assert.False(await host.OpenStemModelAsync());
        await host.OpenP1ImportAsync();
        Assert.Empty(_dialogs.Shown);
    }

    [Fact]
    public async Task T_U06_P1から取り込みで窓を出す_選択の部品が無ければ出さない()
    {
        P1ImportViewModel? shown = null;
        _dialogs.P1Import = vm =>
        {
            shown = vm;
            return Task.CompletedTask;
        };
        using (var host = Host(NewLibrary()))
        {
            var main = host.Start();
            main.Library!.ImportFromP1Command.Execute(null);
            await RunUntil(() => shown is not null);
            Assert.False(shown!.IsP1Found);
        }

        _dialogs.Shown.Clear();
        using (var host = Host(NewLibrary(), withP1Dialogs: false))
        {
            host.Start();
            await host.OpenP1ImportAsync();
            Assert.Empty(_dialogs.Shown);
        }
    }

    [Fact]
    public async Task T_U07_取り込みの窓は読み込みの部品が無くても開ける()
    {
        // パート分離の記録（separation.json）を読むのに曲は開かないので、読み込みの部品が無くても一覧は出る
        Directory.CreateDirectory(Path.Combine(_p1Paths.RoamingData));
        File.WriteAllText(Path.Combine(_p1Paths.RoamingData, "settings.json"), "{}");
        using var host = Host(NewLibrary(), open: null);
        host.Start();
        await host.OpenP1ImportAsync();
        Assert.Contains("p1import", _dialogs.Shown);
        Assert.True(host.P1!.IsInstalled);   // 開くたびに P1 を調べ直す
    }

    [Fact]
    public void T_U08_長さの読み取り()
    {
        using (var host = Host(NewLibrary(), open: null))
        {
            Assert.Null(host.ReadDuration("/a.wav"));
        }

        using (var host = Host(NewLibrary(), open: _ => new LengthDecoder(12.5)))
        {
            Assert.Equal(12.5, host.ReadDuration("/a.wav"));
        }

        using (var host = Host(NewLibrary(), open: _ => throw new IOException("開けない")))
        {
            Assert.Null(host.ReadDuration("/b.wav"));
            Assert.Contains(_log.Lines, l => l.Contains("音声ファイルの長さを読めませんでした: /b.wav", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void T_U09_終わるとパートを作る部品を閉じる()
    {
        var disposable = new DisposableStubSeparator();
        _separator = disposable;
        var host = Host(NewLibrary());
        host.Start();
        host.Dispose();
        Assert.True(disposable.Disposed);

        _separator = new AppStubSeparator();   // 閉じる必要のない部品でも終われる
        var host2 = Host(NewLibrary());
        host2.Start();
        host2.Dispose();
    }

    [Fact]
    public async Task T_U10_設定画面で保存しても書き出し先は残る()
    {
        _store.Sections[Dj1SettingsService.LibrarySection] = new LibrarySettings { P1Folders = ["/p1export"] };
        _dialogs.Settings = _ => Task.FromResult(true);
        using var host = Host(NewLibrary());
        host.Start();
        Assert.True(await host.OpenSettingsAsync());
        Assert.Equal(["/p1export"], host.Settings.Library.P1Folders);
    }
}

/// <summary>P1 連携の窓とデッキ・ライブラリの表示（P1連携_テスト仕様書 3.12、T-U21〜U24）。</summary>
public sealed class P1WindowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-p1win-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));

    public P1WindowTests()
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

    private (MainWindow Window, MainViewModel Vm) Open()
    {
        var vm = new MainViewModel(new Dj1Settings(), _ => { }, _time);
        var window = new MainWindow { DataContext = vm, Width = 1600, Height = 900 };
        window.Show();
        Ui.Flush();
        return (window, vm);
    }

    private P1ImportViewModel ImportVm(MusicLibrary lib)
    {
        var catalog = new StemResultCatalog(new StemSeparationDependencies
        {
            OpenDecoder = _ => throw new NotSupportedException(),
            ModelFolder = Path.Combine(_dir, "models"),
            DefaultSaveFolder = Path.Combine(_dir, "p1stems"),
        });
        var env = new Dj1.P1Link.Locating.P1Environment(true, "s.json", Path.Combine(_dir, "models"), Path.Combine(_dir, "p1stems"));
        return new P1ImportViewModel(env, lib, new Dj1.P1Link.Import.P1StemImporter(lib, catalog, _ => null), new LibrarySettings(), () => { }, () => Task.CompletedTask, new NoP1Dialogs());
    }

    [Fact]
    public void T_U21_取り込みの窓は種類で中身が替わり閉じるで閉じる() => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time);
        var vm = ImportVm(lib);
        var dialogs = new AvaloniaAppDialogs(owner);

        var shown = dialogs.ShowP1ImportAsync(vm);
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<P1ImportWindow>().Single();
        Assert.True(Find<Button>(window, "ImportPlaylistButton").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "AddFolderButton").IsEffectivelyVisible);
        Assert.StartsWith("P1 が見つかりました", Find<TextBlock>(window, "P1StatusText").Text);

        SaveShot(window, "P1から取り込み_プレイリスト.png");
        vm.IsStemsKind = true;
        Ui.Flush();
        SaveShot(window, "P1から取り込み_パート.png");
        Assert.True(Find<Button>(window, "ImportStemsButton").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "ImportPlaylistButton").IsEffectivelyVisible);

        vm.IsFolderKind = true;
        Ui.Flush();
        Assert.True(Find<Button>(window, "AddFolderButton").IsEffectivelyVisible);

        Click(Find<Button>(window, "CloseButton"));
        await shown;
        owner.Close();
    });

    [Fact]
    public void T_U22_準備の窓は取得できたら閉じて取得したと返す() => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var dialogs = new AvaloniaAppDialogs(owner);
        var separator = new AppStubSeparator { IsModelInstalled = false };

        var shown = dialogs.ShowStemModelAsync(new StemModelViewModel(separator, a => a()));
        Ui.Flush();
        var window = owner.OwnedWindows.OfType<StemModelWindow>().Single();
        Assert.Equal(StemModelInfo.DownloadConfirmMessage, Find<TextBlock>(window, "MessageText").Text);
        SaveShot(window, "パート分離の準備.png");
        Click(Find<Button>(window, "DownloadButton"));
        Assert.True(await shown);

        var cancelled = dialogs.ShowStemModelAsync(new StemModelViewModel(new AppStubSeparator { IsModelInstalled = false }, a => a()));
        Ui.Flush();
        Click(Find<Button>(owner.OwnedWindows.OfType<StemModelWindow>().Single(), "CancelButton"));
        Assert.False(await cancelled);

        await Assert.ThrowsAsync<ArgumentNullException>(() => StemModelWindow.ShowAsync(owner, null!));
        owner.Close();
    });

    [Fact]
    public void T_U23_パートの組がある曲を載せるとデッキにパート欄が出る() => Ui.Run(() =>
    {
        var (window, vm) = Open();
        var deck = vm.Decks[0];
        string folder = Path.Combine(_dir, "stems", "t1");
        Directory.CreateDirectory(folder);
        string drums = Path.Combine(folder, "drums.wav");
        using (var w = new WaveFileWriter(drums, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)))
        {
            var data = new float[48000 * 2];
            w.WriteSamples(data, 0, data.Length);
        }

        var store = new Dj1.Library.Storage.StemRepository(new Dj1.Library.Storage.LibraryStore(Path.Combine(_dir, "lib"), new ListLogger()));
        store.Set(new StemSet { TrackId = "t1", Folder = folder, Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = [drums] }] });
        deck.StemStore = store;

        var panel = window.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "StemStrip");
        Assert.False(panel.IsVisible);

        var task = deck.LoadFileAsync(drums, "曲", null, "t1");
        for (int i = 0; i < 2000 && !task.IsCompleted; i++)
        {
            Ui.Flush();
            Thread.Sleep(1);
        }

        deck.Deck.Read(new float[960]);
        window.OnMeterTick();
        Ui.Flush();

        Assert.True(panel.IsVisible);
        var buttons = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StemMuteButton").ToList();
        Assert.Equal(["Vo", "Dr", "Ba", "他"], buttons.Select(b => b.Content));
        Assert.Equal([false, true, false, false], buttons.Select(b => b.IsEffectivelyEnabled));
        Assert.Equal(4, panel.GetVisualDescendants().OfType<Slider>().Count(s => s.Name == "StemLevelSlider"));
        SaveShot(window, "デッキのパート欄.png");
        window.Close();
    });

    [Fact]
    public void T_U24_ライブラリにP1からとパートの列と右クリックがある() => Ui.Run(() =>
    {
        var (window, vm) = Open();
        var lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new StubTagReader(), _time);
        string path = Path.Combine(_dir, "m", "a.mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        var t = lib.Tracks.Add(path, TrackTags.FromFileName("a.mp3"), TrackSources.Local);
        lib.Stems.Set(new StemSet { TrackId = t.Id, Folder = "f", Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = ["d"] }] });
        vm.Library = new LibraryViewModel(lib, () => [], new StubDialogs(), a => a(), _time);
        Ui.Flush();

        Assert.NotNull(window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "ImportFromP1Button"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), b => b.Text == LibraryViewModel.StemStatusHas);
        var list = window.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "TrackList");
        var menu = Assert.IsType<ContextMenu>(list.ContextMenu);
        var names = menu.Items.OfType<MenuItem>().Select(m => m.Name).ToList();
        Assert.Contains("PrepareStemsMenu", names);
        Assert.Contains("CancelStemsMenu", names);
        Assert.Contains("RemoveStemsMenu", names);
        window.Close();
    });
}
