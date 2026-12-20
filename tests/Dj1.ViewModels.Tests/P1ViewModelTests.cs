using System.Collections.Concurrent;
using System.ComponentModel;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.P1Link.Import;
using Dj1.P1Link.Locating;
using Dj1.P1Link.Stems;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;
using Dj1.ViewModels.P1;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;

namespace Dj1.ViewModels.Tests;

/// <summary>決めたとおりに動く、パートを作る部品（止めておける）。</summary>
internal sealed class StubSeparator : IStemSeparator
{
    public bool IsModelInstalled { get; set; } = true;

    public string ModelPath => "model.onnx";

    /// <summary>分ける処理を止めておく合図（Set で進む）</summary>
    public ManualResetEventSlim Gate { get; } = new(true);

    /// <summary>分ける途中で出す進み具合</summary>
    public List<double> Steps { get; } = [];

    /// <summary>分けるときに投げる例外（null なら投げない）</summary>
    public Exception? Error { get; set; }

    /// <summary>モデルの取得の処理（null なら進み具合を出してすぐ終える）</summary>
    public Func<Action<long, long?>?, CancellationToken, Task>? Download { get; set; }

    public Task DownloadModelAsync(Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        if (Download is not null)
        {
            return Download(progress, cancellationToken);
        }

        progress?.Invoke(1048576, 2097152);
        IsModelInstalled = true;
        return Task.CompletedTask;
    }

    public IReadOnlyList<(StemKind Kind, string Path)> Separate(string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken)
    {
        foreach (double step in Steps)
        {
            progress?.Invoke(step);
        }

        Gate.Wait(cancellationToken);
        if (Error is not null)
        {
            throw Error;
        }

        return [(StemKind.Drums, Path.Combine(outputFolder, "drums.wav")), (StemKind.Vocals, Path.Combine(outputFolder, "vocals.wav"))];
    }
}

/// <summary>決めた答えを返す「P1 から取り込み」の選択。</summary>
internal sealed class StubP1Dialogs : IP1ImportDialogs
{
    public string? Playlist { get; set; }

    public string? Folder { get; set; }

    public List<string> Titles { get; } = [];

    public Task<string?> PickPlaylistAsync() => Task.FromResult(Playlist);

    public Task<string?> PickFolderAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(Folder);
    }
}

/// <summary>ライブラリとパートの準備のつなぎ（P1連携_テスト仕様書 3.8、T-V21〜V32）。</summary>
public sealed class LibraryStemLinkTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-stemlink-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly StubSeparator _separator = new();
    private readonly MusicLibrary _lib;
    private readonly LibraryViewModel _view;
    private readonly StemPreparer _preparer;
    private readonly LibraryStemLink _link;

    public LibraryStemLinkTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        _view = new LibraryViewModel(_lib, () => [], new FakeDialogs(), a => a(), _time);
        _preparer = new StemPreparer(_lib, _separator, Path.Combine(_dir, "stems"), new ListLogger());
        _link = new LibraryStemLink(_lib, _preparer, _view, _posted.Enqueue);
    }

    public void Dispose()
    {
        _separator.Gate.Set();
        _link.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private LibraryTrack AddTrack(string title)
    {
        string path = Path.Combine(_dir, "m", title + ".wav");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return _lib.Tracks.Add(path, new TrackTags(title, "", "", "", 60), TrackSources.Local);
    }

    private void Drain()
    {
        while (_posted.TryDequeue(out Action? a))
        {
            a();
        }
    }

    /// <summary>条件が満たされるまで、知らせを画面のスレッドの代わりに処理しながら待つ。</summary>
    private void WaitUntil(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            Drain();
            if (condition())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < limit, "時間内に終わりませんでした");
            Thread.Sleep(5);
        }
    }

    private void Select(LibraryTrack track) => _view.SelectedRow = _view.Rows.First(r => r.Id == track.Id);

    [Fact]
    public void T_V21_引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new LibraryStemLink(null!, _preparer, _view, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new LibraryStemLink(_lib, null!, _view, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new LibraryStemLink(_lib, _preparer, null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new LibraryStemLink(_lib, _preparer, _view, null!));
        Assert.Same(_preparer, _link.Preparer);
    }

    [Fact]
    public void T_V22_つなぐとパートの列を出す_あればありで無ければ空()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        _lib.Stems.Set(new StemSet { TrackId = a.Id, Folder = "f", Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = ["d"] }] });
        _link.SetPlaying(true);
        _link.Start();
        _link.Start();   // 2 回目は何もしない

        Assert.Equal(LibraryViewModel.StemStatusHas, _view.Rows.First(r => r.Id == a.Id).StemText);
        Assert.Equal(string.Empty, _view.Rows.First(r => r.Id == b.Id).StemText);
        Assert.Equal(string.Empty, _link.StatusOf("unknown"));
    }

    [Fact]
    public void T_V23_右クリックで予約し_演奏中は予約のまま待つ()
    {
        var a = AddTrack("a");
        _link.SetPlaying(true);
        _link.Start();
        Select(a);

        _view.PrepareStemsCommand.Execute(null);
        Drain();

        Assert.Equal([a.Id], _preparer.PendingIds);
        Assert.Contains("予約しました", _view.MessageText);
        Assert.Equal(LibraryStemLink.QueuedText, _view.Rows.First(r => r.Id == a.Id).StemText);

        // もう一度押しても予約は 1 つ
        Assert.False(_link.Prepare(a));
        Assert.Contains("もう予約してあります", _view.MessageText);
    }

    [Fact]
    public void T_V24_パートがある曲は予約せずに知らせる()
    {
        var a = AddTrack("a");
        _lib.Stems.Set(new StemSet { TrackId = a.Id, Folder = "f", Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = ["d"] }] });
        Assert.False(_link.Prepare(a));
        Assert.Contains("パートがあります", _view.MessageText);
        Assert.Empty(_preparer.PendingIds);
        Assert.Throws<ArgumentNullException>(() => _link.Prepare(null!));
    }

    [Fact]
    public void T_V25_右クリックで取り消す_予約していなければその旨()
    {
        var a = AddTrack("a");
        _link.SetPlaying(true);
        _link.Start();
        Select(a);
        _view.PrepareStemsCommand.Execute(null);

        _view.CancelStemsCommand.Execute(null);
        Assert.Contains("取り消しました", _view.MessageText);
        Assert.Empty(_preparer.PendingIds);

        Assert.False(_link.Cancel(a));
        Assert.Contains("予約していません", _view.MessageText);
        Assert.Throws<ArgumentNullException>(() => _link.Cancel(null!));
    }

    [Fact]
    public void T_V26_作っている間は作成中の割合_終わるとありと知らせる()
    {
        var a = AddTrack("a");
        _separator.Gate.Reset();
        _separator.Steps.AddRange([0.5, 0.505]);
        _link.Start();
        _link.Prepare(a);

        WaitUntil(() => _view.Rows.First(r => r.Id == a.Id).StemText == $"{LibraryStemLink.PreparingText} 50%");
        Assert.Equal($"{LibraryStemLink.PreparingText} 50%", _link.StatusOf(a.Id));   // 1% 未満の進みでは変えない

        _separator.Gate.Set();
        WaitUntil(() => _lib.Stems.Has(a.Id) && _view.MessageText.Contains("パートを作りました", StringComparison.Ordinal));
        WaitUntil(() => _view.Rows.First(r => r.Id == a.Id).StemText == LibraryViewModel.StemStatusHas);
    }

    [Fact]
    public void T_V27_作れなければ理由を知らせる()
    {
        var a = AddTrack("a");
        _separator.Error = new InvalidDataException("壊れた曲");
        _link.Start();
        _link.Prepare(a);

        WaitUntil(() => _view.MessageText.Contains("作れませんでした: 壊れた曲", StringComparison.Ordinal));
        Assert.False(_lib.Stems.Has(a.Id));
    }

    [Fact]
    public void T_V28_モデルが無ければ取得を求め_取得すると続ける()
    {
        var a = AddTrack("a");
        _separator.IsModelInstalled = false;
        int asked = 0;
        _link.ModelRequired += (_, _) => asked++;
        _link.Start();
        _link.Prepare(a);

        WaitUntil(() => asked == 1);
        _separator.IsModelInstalled = true;
        _link.ModelReady();
        WaitUntil(() => _lib.Stems.Has(a.Id));
    }

    [Fact]
    public void T_V29_鳴り始めたら作るのをやめて予約に戻す()
    {
        var a = AddTrack("a");
        _separator.Gate.Reset();
        _link.Start();
        _link.Prepare(a);
        WaitUntil(() => _preparer.Current == a.Id);

        _link.SetPlaying(true);
        WaitUntil(() => _preparer.Current is null && _preparer.PendingIds.Contains(a.Id));
        Assert.Equal(LibraryStemLink.QueuedText, _link.StatusOf(a.Id));
    }

    [Fact]
    public void T_V30_外した後に届いた知らせは扱わない()
    {
        var a = AddTrack("a");
        _separator.IsModelInstalled = false;
        int asked = 0;
        _link.ModelRequired += (_, _) => asked++;
        _link.Start();
        _link.Prepare(a);
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (_posted.Count < 2 && DateTime.UtcNow < limit)
        {
            Thread.Sleep(5);   // 予約の知らせとモデルの知らせが届くのを待つ（まだ処理しない）
        }

        _view.ShowMessage("前");
        _link.Dispose();
        _link.Dispose();   // 2 回目は何もしない
        Drain();

        Assert.Equal(0, asked);
        _link.Apply(new StemPrepareCompletedEventArgs(a.Id, null, null));
        Assert.Equal("前", _view.MessageText);
    }

    [Fact]
    public void T_V31_外した後の進み具合の知らせも扱わない()
    {
        var a = AddTrack("a");
        _separator.Gate.Reset();
        _separator.Steps.Add(0.3);
        _link.Start();
        _link.Prepare(a);
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (_preparer.Current is null && DateTime.UtcNow < limit)
        {
            Thread.Sleep(5);
        }

        Thread.Sleep(50);   // 進み具合の知らせが届くのを待つ
        _link.Dispose();
        Drain();
        Assert.Equal(LibraryStemLink.QueuedText, _link.StatusOf(a.Id));   // 止めた曲は予約に戻り、進み具合は残らない
    }

    [Fact]
    public void T_V32_ライブラリに無い曲の知らせは曲のIDで出す()
    {
        _link.Apply(new StemPrepareCompletedEventArgs("zzz", null, "だめ"));
        Assert.Equal("「zzz」のパートを作れませんでした: だめ", _view.MessageText);
    }
}

/// <summary>パート分離の準備の窓（W-06、P1連携_テスト仕様書 3.9、T-V41〜V48）。</summary>
public sealed class StemModelViewModelTests
{
    private readonly StubSeparator _separator = new() { IsModelInstalled = false };

    [Fact]
    public void T_V41_引数がnullなら例外_説明はP1と同じ()
    {
        Assert.Throws<ArgumentNullException>(() => new StemModelViewModel(null!, a => a()));
        Assert.Throws<ArgumentNullException>(() => new StemModelViewModel(_separator, null!));
        var vm = new StemModelViewModel(_separator, a => a());
        Assert.Equal(StemModelInfo.DownloadConfirmMessage, vm.Message);
        Assert.False(vm.IsDone);
        Assert.True(vm.DownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task T_V42_取得済みなら取得しない()
    {
        _separator.IsModelInstalled = true;
        var vm = new StemModelViewModel(_separator, a => a());
        Assert.True(vm.IsDone);
        Assert.False(vm.DownloadCommand.CanExecute(null));
        _separator.Download = (_, _) => throw new InvalidOperationException("呼ばれないはず");
        Assert.True(await vm.DownloadAsync());
    }

    [Fact]
    public async Task T_V43_取得できたら進み具合を出して閉じる()
    {
        var vm = new StemModelViewModel(_separator, a => a());
        bool? finished = null;
        vm.Finished += (_, ok) => finished = ok;
        var states = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StemModelViewModel.IsDownloading))
            {
                states.Add(vm.IsDownloading);
            }
        };

        Assert.True(await vm.DownloadAsync());

        Assert.True(vm.IsDone);
        Assert.Equal(0.5, vm.Progress);
        Assert.Equal("取得しました", vm.ProgressText);
        Assert.True(finished);
        Assert.Equal([true, false], states);
        Assert.False(vm.DownloadCommand.CanExecute(null));
        Assert.Null(vm.ErrorText);
    }

    [Theory]
    [InlineData(52428800L, 167772160L, "50 / 160 MB", 0.3125)]
    [InlineData(52428800L, null, "50 MB", 0)]
    [InlineData(52428800L, 0L, "50 MB", 0)]
    [InlineData(209715200L, 104857600L, "200 / 100 MB", 1)]
    public void T_V44_進み具合の文(long received, long? total, string text, double progress)
    {
        var vm = new StemModelViewModel(_separator, a => a());
        vm.ShowProgress(received, total);
        Assert.Equal(text, vm.ProgressText);
        Assert.Equal(progress, vm.Progress);
    }

    [Fact]
    public async Task T_V45_取得中にやめると知らせ_もう一度押すと閉じる()
    {
        var started = new TaskCompletionSource();
        _separator.Download = async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        };
        var vm = new StemModelViewModel(_separator, a => a());
        bool? finished = null;
        vm.Finished += (_, ok) => finished = ok;

        Task<bool> download = vm.DownloadAsync();
        await started.Task;
        Assert.True(vm.IsDownloading);
        Assert.False(vm.DownloadCommand.CanExecute(null));
        Assert.False(await vm.DownloadAsync());   // 取得中は 2 つ目を始めない

        vm.CancelCommand.Execute(null);
        Assert.False(await download);
        Assert.Equal("取得をやめました", vm.ErrorText);
        Assert.Null(finished);

        vm.CancelCommand.Execute(null);
        Assert.False(finished);
    }

    [Fact]
    public async Task T_V46_失敗したら理由を出しもう一度取得できる()
    {
        _separator.Download = (_, _) => throw new HttpRequestException("つながりません");
        var vm = new StemModelViewModel(_separator, a => a());

        Assert.False(await vm.DownloadAsync());
        Assert.Contains("つながりません", vm.ErrorText);
        Assert.True(vm.DownloadCommand.CanExecute(null));

        _separator.Download = null;
        Assert.True(await vm.DownloadAsync());
        Assert.Null(vm.ErrorText);
    }

    [Fact]
    public void T_V47_取得前に閉じると取得していない()
    {
        var vm = new StemModelViewModel(_separator, a => a());
        bool? finished = null;
        vm.Finished += (_, ok) => finished = ok;
        vm.CancelCommand.Execute(null);
        Assert.False(finished);
    }

    [Fact]
    public void T_V48_取得ボタンで取得する_受け手がいなくても閉じる操作で落ちない()
    {
        var vm = new StemModelViewModel(_separator, a => a());
        vm.DownloadCommand.Execute(null);
        Assert.True(vm.IsDone);
        vm.CancelCommand.Execute(null);
    }
}

/// <summary>「P1 から取り込み」の窓（W-03、P1連携_テスト仕様書 3.10、T-V51〜V70）。</summary>
public sealed class P1ImportViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-p1vm-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly StubP1Dialogs _dialogs = new();
    private readonly LibrarySettings _settings = new();
    private readonly Dictionary<string, double?> _lengths = new(StringComparer.OrdinalIgnoreCase);
    private readonly MusicLibrary _lib;
    private readonly StemResultCatalog _catalog;
    private readonly P1StemImporter _importer;
    private readonly string _saveFolder;
    private int _saved;
    private int _rescanned;

    public P1ImportViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        _saveFolder = Path.Combine(_dir, "p1stems");
        _catalog = new StemResultCatalog(new StemSeparationDependencies
        {
            OpenDecoder = _ => throw new NotSupportedException(),
            ModelFolder = Path.Combine(_dir, "models"),
            DefaultSaveFolder = _saveFolder,
        });
        _importer = new P1StemImporter(_lib, _catalog, p => _lengths.TryGetValue(p, out double? v) ? v : null);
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

    private P1Environment Env(bool installed = true) => new(installed, Path.Combine(_dir, "settings.json"), Path.Combine(_dir, "models"), _saveFolder);

    private P1ImportViewModel NewVm(bool installed = true) =>
        new(Env(installed), _lib, _importer, _settings, () => _saved++, () => { _rescanned++; return Task.CompletedTask; }, _dialogs);

    private string Song(string name, double sec = 120)
    {
        string path = Path.Combine(_dir, "music", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        _lengths[path] = sec;
        return path;
    }

    /// <summary>P1 の結果のフォルダを作る（source が null なら記録なし）。</summary>
    private string Result(string name, string? source, double sec = 120, string? root = null)
    {
        string folder = Path.Combine(root ?? _saveFolder, name);
        Directory.CreateDirectory(folder);
        foreach (StemKind kind in new[] { StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals })
        {
            string file = Path.Combine(folder, StemKinds.FileName(kind));
            File.WriteAllText(file, "x");
            _lengths[file] = sec;
        }

        if (source is not null)
        {
            _catalog.Write(folder, source, StemLayout.Four, StemVocalMode.Auto, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        return folder;
    }

    private LibraryTrack Add(string path) => _lib.Tracks.Add(path, new TrackTags(Path.GetFileNameWithoutExtension(path), "", "", "", 120), TrackSources.Local);

    [Fact]
    public void T_V51_引数がnullなら例外()
    {
        var env = Env();
        Func<Task> rescan = () => Task.CompletedTask;
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(null!, _lib, _importer, _settings, () => { }, rescan, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, null!, _importer, _settings, () => { }, rescan, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, _lib, null!, _settings, () => { }, rescan, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, _lib, _importer, null!, () => { }, rescan, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, _lib, _importer, _settings, null!, rescan, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, _lib, _importer, _settings, () => { }, null!, _dialogs));
        Assert.Throws<ArgumentNullException>(() => new P1ImportViewModel(env, _lib, _importer, _settings, () => { }, rescan, null!));
    }

    [Theory]
    [InlineData(true, "P1 が見つかりました")]
    [InlineData(false, "P1 の保存場所が見つかりません")]
    public void T_V52_P1の状態の文(bool installed, string text)
    {
        var vm = NewVm(installed);
        Assert.Equal(installed, vm.IsP1Found);
        Assert.StartsWith(text, vm.P1StatusText);
    }

    [Fact]
    public void T_V53_種類のラジオボタン()
    {
        var vm = NewVm();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(vm.IsPlaylistKind);

        vm.IsFolderKind = true;
        Assert.Equal(P1ImportKind.ExportFolder, vm.Kind);
        Assert.Contains(nameof(P1ImportViewModel.IsStemsKind), changed);

        vm.IsStemsKind = true;
        Assert.True(vm.IsStemsKind);
        Assert.False(vm.IsFolderKind);

        vm.IsPlaylistKind = false;   // 外れた側の知らせでは変えない
        Assert.Equal(P1ImportKind.Stems, vm.Kind);
        vm.IsPlaylistKind = true;
        Assert.Equal(P1ImportKind.Playlist, vm.Kind);

        changed.Clear();
        vm.Kind = P1ImportKind.Playlist;
        Assert.Empty(changed);
    }

    [Fact]
    public async Task T_V54_プレイリストを取り込む()
    {
        string song = Song("a.mp3");
        string m3u = Path.Combine(_dir, "mix.m3u8");
        File.WriteAllText(m3u, "#EXTM3U\n" + song + "\n" + Path.Combine(_dir, "none.mp3") + "\n");
        _dialogs.Playlist = m3u;
        var vm = NewVm();

        Assert.True(await vm.ImportPlaylistAsync());
        Assert.Equal("「mix」を取り込みました（追加 1 曲・既にある曲 0 曲・見つからない 1 曲）", vm.ResultText);
    }

    [Fact]
    public async Task T_V55_プレイリストを選ばなければ何もしない_読めなければ知らせる()
    {
        var vm = NewVm();
        Assert.False(await vm.ImportPlaylistAsync());
        Assert.Equal(string.Empty, vm.ResultText);

        _dialogs.Playlist = Path.Combine(_dir, "nothing.m3u8");
        Assert.False(await vm.ImportPlaylistAsync());
        Assert.StartsWith("プレイリストを読み込めませんでした", vm.ResultText);
    }

    [Fact]
    public async Task T_V56_書き出し先を加えて保存し調べ直す()
    {
        string folder = Path.Combine(_dir, "export");
        _dialogs.Folder = folder;
        var vm = NewVm();

        Assert.True(await vm.AddFolderAsync());
        Assert.Equal([folder], vm.ExportFolders);
        Assert.Equal([folder], _settings.P1Folders);
        Assert.Equal(1, _saved);
        Assert.Equal(1, _rescanned);
        Assert.StartsWith("「P1 から」のフォルダに加えました", vm.ResultText);
        Assert.Equal(["P1 で書き出した曲のフォルダ"], _dialogs.Titles);

        Assert.False(await vm.AddFolderAsync());
        Assert.Equal("このフォルダはもう登録してあります", vm.ResultText);
        Assert.Equal(1, _saved);
    }

    [Fact]
    public async Task T_V57_登録フォルダを書き出し先に変える()
    {
        string folder = Path.Combine(_dir, "export");
        _settings.Folders.Add(folder);
        _dialogs.Folder = folder;
        var vm = NewVm();

        Assert.True(await vm.AddFolderAsync());
        Assert.StartsWith("登録フォルダを「P1 から」に変えました", vm.ResultText);
        Assert.Empty(_settings.Folders);
    }

    [Fact]
    public async Task T_V58_フォルダを選ばなければ何もしない()
    {
        var vm = NewVm();
        Assert.False(await vm.AddFolderAsync());
        Assert.False(await vm.PickStemFolderAsync());
        Assert.Equal(0, _saved);
    }

    [Fact]
    public void T_V59_書き出し先を外す()
    {
        _settings.P1Folders.Add("/e");
        var vm = NewVm();
        Assert.Equal(["/e"], vm.ExportFolders);
        Assert.False(vm.RemoveFolderCommand.CanExecute(null));
        Assert.True(vm.RemoveFolderCommand.CanExecute("/e"));

        vm.RemoveFolderCommand.Execute("/e");
        Assert.Empty(vm.ExportFolders);
        Assert.Equal(1, _saved);
        Assert.StartsWith("フォルダを外しました", vm.ResultText);

        Assert.False(vm.RemoveFolder("/e"));
        Assert.Equal(1, _saved);
    }

    [Fact]
    public void T_V60_結果の一覧を読み_最初を選んで元の曲を結び付ける()
    {
        string song = Song("a.mp3");
        var track = Add(song);
        Result("a", song);
        var vm = NewVm();

        var c = Assert.Single(vm.Candidates);
        Assert.Same(c, vm.SelectedCandidate);
        Assert.Same(track, vm.SelectedTrack);
        Assert.Equal("ボーカル・ドラム・ベース・その他", vm.CandidatePartsText);
        Assert.Equal("元の曲: a（ライブラリにあります）", vm.CandidateSourceText);
        Assert.True(vm.CanImportStems);
        Assert.Contains(track, vm.Tracks);
    }

    [Fact]
    public void T_V61_元の曲がライブラリに無ければ取り込むと加えると出す()
    {
        string song = Song("b.mp3");
        Result("b", song);
        var vm = NewVm();
        Assert.Null(vm.SelectedTrack);
        Assert.Equal("元の曲: b.mp3（取り込むとライブラリに加えます）", vm.CandidateSourceText);
        Assert.True(vm.CanImportStems);
    }

    [Fact]
    public void T_V61b_元の曲を取り込むとライブラリにP1の曲として加える_選択を外すと曲も外す()
    {
        string song = Song("b.mp3");
        Result("b", song);
        var vm = NewVm();

        Assert.True(vm.ImportStems());
        var track = Assert.Single(_lib.Tracks.All);
        Assert.Equal(TrackSources.P1, track.Source);
        Assert.True(_lib.Stems.Has(track.Id));

        vm.SelectedTrack = track;
        vm.SelectedCandidate = null;
        Assert.Null(vm.SelectedTrack);
    }

    [Fact]
    public void T_V62_元の曲が分からなければ曲を選ぶまで取り込めない()
    {
        Result("c", null);
        var other = Add(Song("x.mp3"));
        var vm = NewVm();
        Assert.Equal("元の曲が分かりません。下で結び付ける曲を選んでください", vm.CandidateSourceText);
        Assert.False(vm.CanImportStems);
        Assert.False(vm.ImportStemsCommand.CanExecute(null));
        Assert.False(vm.ImportStems());

        vm.SelectedTrack = other;
        Assert.True(vm.ImportStemsCommand.CanExecute(null));
    }

    [Fact]
    public void T_V63_何も選んでいなければ空()
    {
        var vm = NewVm();
        Assert.Empty(vm.Candidates);
        Assert.Null(vm.SelectedCandidate);
        Assert.Equal(string.Empty, vm.CandidatePartsText);
        Assert.Equal(string.Empty, vm.CandidateSourceText);
        Assert.False(vm.CanImportStems);
    }

    [Fact]
    public void T_V64_取り込むとパートで鳴らせる()
    {
        string song = Song("a.mp3");
        var track = Add(song);
        Result("a", song);
        var vm = NewVm();

        vm.ImportStemsCommand.Execute(null);

        Assert.True(_lib.Stems.Has(track.Id));
        Assert.Equal("「a」のパートを取り込みました（4 パート。次にデッキへ読み込むとパートで鳴ります）", vm.ResultText);
    }

    [Fact]
    public void T_V65_長さが合わなければ取り込まない()
    {
        string song = Song("a.mp3");
        Add(song);
        Result("a", song, sec: 100);
        var vm = NewVm();
        Assert.False(vm.ImportStems());
        Assert.StartsWith("パートの長さが元の曲と合いません（", vm.ResultText);
    }

    [Fact]
    public void T_V66_長さを読めなければ取り込まない()
    {
        string song = Song("a.mp3");
        Add(song);
        string folder = Result("a", song);
        _lengths.Remove(Path.Combine(folder, StemKinds.FileName(StemKind.Drums)));
        var vm = NewVm();
        Assert.False(vm.ImportStems());
        Assert.Equal("長さを読めませんでした（drums.wav）", vm.ResultText);
    }

    [Fact]
    public void T_V67_結び付けた曲が外されていたら曲を選ぶよう知らせる()
    {
        string song = Song("a.mp3");
        var track = Add(song);
        Result("a", song);
        var vm = NewVm();
        _lib.RemoveTrack(track.Id);

        Assert.False(vm.ImportStems());
        Assert.Equal("元の曲が見つかりません。結び付ける曲を選んでください", vm.ResultText);
    }

    [Fact]
    public async Task T_V68_結果のフォルダを選ぶと先頭に足して選ぶ()
    {
        string song = Song("a.mp3");
        Result("a", song);
        string other = Result("z", song, root: Path.Combine(_dir, "elsewhere"));
        _dialogs.Folder = other;
        var vm = NewVm();

        Assert.True(await vm.PickStemFolderAsync());
        Assert.Equal(2, vm.Candidates.Count);
        Assert.Equal(other, vm.Candidates[0].Folder);
        Assert.Same(vm.Candidates[0], vm.SelectedCandidate);
        Assert.Equal(["パート分離の結果のフォルダ"], _dialogs.Titles);
    }

    [Fact]
    public async Task T_V69_パートの無いフォルダを選ぶと知らせる()
    {
        string empty = Path.Combine(_dir, "empty");
        Directory.CreateDirectory(empty);
        _dialogs.Folder = empty;
        var vm = NewVm();
        Assert.False(await vm.PickStemFolderAsync());
        Assert.Equal("このフォルダにはパートのファイル（drums.wav など）がありません", vm.ResultText);
    }

    [Fact]
    public void T_V70_読み直しとボタン()
    {
        var vm = NewVm();
        Assert.Empty(vm.Candidates);
        string song = Song("a.mp3");
        Result("a", song);
        vm.ReloadStemsCommand.Execute(null);
        Assert.Single(vm.Candidates);

        // ボタンからも動く（選択がやめられたので何も変わらない）
        vm.ImportPlaylistCommand.Execute(null);
        vm.AddFolderCommand.Execute(null);
        vm.PickStemFolderCommand.Execute(null);
        Assert.Equal(string.Empty, vm.ResultText);
    }
}
