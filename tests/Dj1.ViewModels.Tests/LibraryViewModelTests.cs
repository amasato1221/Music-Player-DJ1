using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Query;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.Tests;

/// <summary>決めた答えを返す小さな窓。</summary>
public sealed class FakeDialogs : ILibraryDialogs
{
    public string? OpenPath { get; set; }

    public string? SavePath { get; set; }

    public string? Name { get; set; } = "名前";

    public bool Confirm { get; set; } = true;

    public List<string> Asked { get; } = [];

    public Task<string?> PickPlaylistToOpenAsync() => Task.FromResult(OpenPath);

    public Task<string?> PickPlaylistToSaveAsync(string suggestedName)
    {
        Asked.Add(suggestedName);
        return Task.FromResult(SavePath);
    }

    public Task<string?> AskNameAsync(string title, string initial)
    {
        Asked.Add($"{title}|{initial}");
        return Task.FromResult(Name);
    }

    public Task<bool> ConfirmAsync(string message)
    {
        Asked.Add(message);
        return Task.FromResult(Confirm);
    }

    /// <summary>曲の情報の画面で行う操作（null なら何もせずキャンセル）。戻り値が OK を押したか</summary>
    public Func<TrackInfoViewModel, bool>? OnEditInfo { get; set; }

    public List<TrackInfoViewModel> EditedInfos { get; } = [];

    public Task<bool> EditTrackInfoAsync(TrackInfoViewModel info)
    {
        EditedInfos.Add(info);
        return Task.FromResult(OnEditInfo?.Invoke(info) ?? false);
    }
}

/// <summary>ファイル名を曲名にし、長さを決めて返すタグの読み取り。</summary>
public sealed class NameTagReader : ITagReader
{
    public TrackTags? Read(string path) => new(Path.GetFileNameWithoutExtension(path), "", "", "", 120);
}

public sealed class LibraryViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly FakeDialogs _dialogs = new();
    private readonly List<string> _folders = [];
    private readonly MusicLibrary _lib;

    public LibraryViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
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

    private LibraryViewModel NewVm() => new(_lib, () => _folders, _dialogs, a => a(), _time);

    private string Touch(params string[] parts)
    {
        string p = Path.Combine([_dir, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return p;
    }

    private LibraryTrack AddTrack(string title, int minutesAgo = 0, string artist = "")
    {
        _time.Now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(9)).AddMinutes(-minutesAgo);
        var t = _lib.Tracks.Add(Touch("m", title + ".mp3"), new TrackTags(title, artist, "", "", 61), TrackSources.Local);
        _time.Now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(9));
        return t;
    }

    [Fact]
    public void 最初は全曲を追加日の新しい順で出しツリーは4つ()
    {
        AddTrack("古い", minutesAgo: 10);
        AddTrack("新しい", minutesAgo: 1);
        var vm = NewVm();

        Assert.Equal([LibraryViewModel.AllTracksName, LibraryViewModel.P1TracksName, LibraryViewModel.PlaylistsName, LibraryViewModel.HistoryName], vm.Nodes.Select(n => n.Name));
        Assert.Same(vm.AllTracksNode, vm.SelectedNode);
        Assert.Equal("全曲", vm.ListTitle);
        Assert.Equal(["新しい", "古い"], vm.Rows.Select(r => r.Title));
        Assert.Equal("2 曲", vm.StatusText);
        Assert.True(vm.PlaylistsNode.IsExpanded);
    }

    [Fact]
    public void 見つからない曲の数も出す()
    {
        var t = AddTrack("a");
        _lib.Tracks.SetMissing(t.Id, true);

        Assert.Equal("1 曲（見つからない 1 曲）", NewVm().StatusText);
    }

    [Fact]
    public void 検索と並べ替え_元の並びに戻せる()
    {
        AddTrack("b", 3, artist: "x");
        AddTrack("a", 2, artist: "y");
        AddTrack("c", 1, artist: "x");
        var vm = NewVm();

        vm.SearchText = "x";
        Assert.Equal(["c", "b"], vm.Rows.Select(r => r.Title));
        vm.SearchText = null!;
        Assert.Equal(string.Empty, vm.SearchText);

        vm.SelectedSort = vm.SortChoices.First(c => c.Field == TrackSortField.Title);
        Assert.Equal(["a", "b", "c"], vm.Rows.Select(r => r.Title));
        vm.SortDescending = true;
        Assert.Equal(["c", "b", "a"], vm.Rows.Select(r => r.Title));
        vm.SortDescending = true;   // 同じ値なら何もしない
        vm.SelectedSort = null!;
        Assert.Null(vm.SelectedSort.Field);
        Assert.Equal(["c", "a", "b"], vm.Rows.Select(r => r.Title));
        Assert.Equal("曲名", vm.SortChoices[1].ToString());
    }

    [Fact]
    public void 選んだ曲は作り直しても残る()
    {
        var a = AddTrack("a");
        AddTrack("b");
        var vm = NewVm();
        vm.SelectedRow = vm.Rows.First(r => r.Id == a.Id);

        _lib.Tracks.SetRating(a.Id, 3);

        Assert.Equal(a.Id, vm.SelectedRow!.Id);
        Assert.Equal("★★★··", vm.SelectedRow.RatingText);
    }

    [Fact]
    public void フォルダが未登録なら案内だけ出す()
    {
        var vm = NewVm();
        Assert.Null(await_(vm.RescanAsync()));
        Assert.Equal(LibraryViewModel.NoFolderText, vm.MessageText);
    }

    private static T await_<T>(Task<T> task) => task.GetAwaiter().GetResult();

    [Fact]
    public async Task 再読み込みで取り込み結果を出し一覧に入る()
    {
        Touch("music", "曲1.mp3");
        _folders.Add(Path.Combine(_dir, "music"));
        _folders.Add(Path.Combine(_dir, "なし"));
        var vm = NewVm();
        var states = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsScanning))
            {
                states.Add(vm.IsScanning);
            }
        };

        Assert.True(vm.RescanCommand.CanExecute(null));
        Assert.False(vm.CancelScanCommand.CanExecute(null));
        ScanResult? r = await vm.RescanAsync();

        Assert.Equal(1, r!.Added);
        Assert.Equal([true, false], states);
        Assert.Equal("取り込み: 追加 1 曲・場所の変更 0 曲・見つからない 0 曲・見つからないフォルダ 1", vm.MessageText);
        Assert.Equal(["曲1"], vm.Rows.Select(x => x.Title));
        Assert.False(vm.IsScanning);
    }

    [Fact]
    public async Task 調べている間は再読み込みできず止められる()
    {
        Touch("music", "曲1.mp3");
        _folders.Add(Path.Combine(_dir, "music"));
        var vm = NewVm();
        bool canRescanDuring = true, canCancelDuring = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsScanning) && vm.IsScanning)
            {
                canRescanDuring = vm.RescanCommand.CanExecute(null);
                canCancelDuring = vm.CancelScanCommand.CanExecute(null);
                vm.CancelScanCommand.Execute(null);
            }
        };

        ScanResult? r = await vm.RescanAsync();

        Assert.False(canRescanDuring);
        Assert.True(canCancelDuring);
        Assert.True(r!.Cancelled);
        Assert.EndsWith("（途中で中止）", vm.MessageText);
        vm.CancelScanCommand.Execute(null);   // 止めた後に押しても何もしない
    }

    [Fact]
    public void 再読み込みのボタンでも調べる()
    {
        var vm = NewVm();
        vm.RescanCommand.Execute(null);
        Assert.Equal(LibraryViewModel.NoFolderText, vm.MessageText);
    }

    [Theory]
    [InlineData(1, 0, 0, 0, false, "取り込み: 追加 1 曲・場所の変更 0 曲・見つからない 0 曲")]
    [InlineData(0, 2, 3, 4, false, "取り込み: 追加 0 曲・場所の変更 2 曲・見つからない 4 曲・復帰 3 曲")]
    [InlineData(0, 0, 0, 0, true, "取り込み: 追加 0 曲・場所の変更 0 曲・見つからない 0 曲（途中で中止）")]
    public void 取り込みの結果の文(int added, int relocated, int restored, int missing, bool cancelled, string expected)
    {
        Assert.Equal(expected, LibraryViewModel.DescribeScan(new ScanResult(added, relocated, restored, missing, [], cancelled)));
        Assert.Throws<ArgumentNullException>(() => LibraryViewModel.DescribeScan(null!));
    }

    [Fact]
    public async Task プレイリストとフォルダを作るとツリーに出て選ばれる_フォルダの中に作れる()
    {
        var vm = NewVm();
        _dialogs.Name = "箱";
        Playlist folder = (await vm.NewPlaylistAsync(isFolder: true))!;
        Assert.Equal(LibraryNodeKind.Folder, vm.SelectedNode!.Kind);
        Assert.Contains("新しいフォルダ|新しいフォルダ", _dialogs.Asked);

        _dialogs.Name = "金曜";
        Playlist p = (await vm.NewPlaylistAsync(isFolder: false))!;

        Assert.Equal(folder.Id, p.ParentId);
        Assert.Equal("金曜", vm.SelectedNode!.Name);
        Assert.Equal(LibraryNodeKind.Playlist, vm.SelectedNode.Kind);
        Assert.Equal("箱", vm.PlaylistsNode.Children.Single().Name);
        Assert.Equal("金曜", vm.PlaylistsNode.Children.Single().Children.Single().Name);
        Assert.Equal(["金曜"], vm.PlaylistTargets.Select(x => x.Name));

        // プレイリストを選んでいるときは一番上に作る
        _dialogs.Name = "上";
        Assert.Null((await vm.NewPlaylistAsync(isFolder: false))!.ParentId);
    }

    [Fact]
    public async Task 名前を聞いてやめたら作らない()
    {
        var vm = NewVm();
        _dialogs.Name = null;
        Assert.Null(await vm.NewPlaylistAsync(isFolder: false));
        Assert.Empty(_lib.Playlists.All);
        vm.NewPlaylistCommand.Execute(null);
        vm.NewFolderCommand.Execute(null);
        Assert.Empty(_lib.Playlists.All);
    }

    [Fact]
    public async Task 名前を変える_プレイリストとフォルダだけ()
    {
        var vm = NewVm();
        Assert.False(vm.RenameCommand.CanExecute(null));
        Assert.False(await vm.RenameSelectedAsync());

        Playlist p = _lib.Playlists.CreatePlaylist("元");
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        Assert.True(vm.RenameCommand.CanExecute(null));

        _dialogs.Name = null;
        Assert.False(await vm.RenameSelectedAsync());
        _dialogs.Name = " ";
        Assert.False(await vm.RenameSelectedAsync());
        _dialogs.Name = "新";
        Assert.True(await vm.RenameSelectedAsync());
        Assert.Equal("新", vm.SelectedNode!.Name);
        Assert.Equal(p.Id, vm.SelectedNode.PlaylistId);
        Assert.Contains("名前を変える|元", _dialogs.Asked);
        vm.RenameCommand.Execute(null);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task 消すときは確認する(bool confirm, bool deleted)
    {
        Playlist f = _lib.Playlists.CreateFolder("箱");
        _lib.Playlists.CreatePlaylist("中", f.Id);
        var vm = NewVm();
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        _dialogs.Confirm = confirm;

        Assert.Equal(deleted, await vm.DeleteSelectedAsync());
        Assert.Equal(deleted ? 0 : 2, _lib.Playlists.All.Count);
        Assert.Contains(_dialogs.Asked, m => m.StartsWith("フォルダ「箱」と中のプレイリスト", StringComparison.Ordinal));
        Assert.Equal(deleted, vm.SelectedNode == vm.AllTracksNode);
    }

    [Fact]
    public async Task プレイリストを消す確認の文_選んでいなければ消さない()
    {
        _lib.Playlists.CreatePlaylist("P");
        var vm = NewVm();
        Assert.False(await vm.DeleteSelectedAsync());
        Assert.False(vm.DeleteCommand.CanExecute(null));
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        vm.DeleteCommand.Execute(null);
        Assert.Contains(_dialogs.Asked, m => m.StartsWith("プレイリスト「P」を消しますか", StringComparison.Ordinal));
        Assert.Empty(_lib.Playlists.All);
    }

    [Fact]
    public void プレイリストの曲は並べた順_同じ曲が2回でもよく_消えた曲は飛ばす()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, [b.Id, "消えた", a.Id, b.Id]);
        var vm = NewVm();

        vm.SelectedNode = vm.PlaylistsNode.Children[0];

        Assert.Equal(["b", "a", "b"], vm.Rows.Select(r => r.Title));
        Assert.Equal([0, 2, 3], vm.Rows.Select(r => r.PlaylistIndex!.Value));
    }

    [Fact]
    public void 曲をプレイリストに加える()
    {
        var a = AddTrack("a");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        Playlist f = _lib.Playlists.CreateFolder("F");
        var vm = NewVm();

        Assert.False(vm.AddToPlaylistCommand.CanExecute(p.Id));   // 曲を選んでいない
        vm.SelectedRow = vm.Rows[0];
        Assert.False(vm.AddToPlaylistCommand.CanExecute("1"));   // 引数が ID でない
        Assert.True(vm.AddToPlaylistCommand.CanExecute(p.Id));

        vm.AddToPlaylistCommand.Execute(p.Id);
        Assert.Equal([a.Id], _lib.Playlists.Get(p.Id)!.TrackIds);
        Assert.Equal("「a」を「P」に加えました", vm.MessageText);

        vm.AddToPlaylistCommand.Execute(f.Id);   // フォルダには入らない
        Assert.Equal("「a」を「P」に加えました", vm.MessageText);
        Assert.Empty(_lib.Playlists.Get(f.Id)!.TrackIds);
    }

    // 判定: プレイリストを選んでいる && 元の並び && 検索なし && プレイリストの曲を選んでいる
    [Theory]
    [InlineData(true, true, "", true, true)]
    [InlineData(false, true, "", true, false)]
    [InlineData(true, false, "", true, false)]
    [InlineData(true, true, "a", true, false)]
    [InlineData(true, true, " ", true, true)]
    [InlineData(true, true, "", false, false)]
    public void 並びを変えられるときの条件(bool playlist, bool natural, string search, bool selected, bool expected)
    {
        var a = AddTrack("a");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, [a.Id]);
        var vm = NewVm();
        vm.SelectedNode = playlist ? vm.PlaylistsNode.Children[0] : vm.AllTracksNode;
        vm.SelectedSort = natural ? vm.SortChoices[0] : vm.SortChoices[1];
        vm.SearchText = search;
        vm.SelectedRow = selected ? vm.Rows.FirstOrDefault() : null;

        Assert.Equal(expected, vm.CanEditPlaylistOrder);
        Assert.Equal(expected, vm.MoveUpCommand.CanExecute(null));
        Assert.Equal(expected, vm.RemoveFromPlaylistCommand.CanExecute(null));
    }

    [Fact]
    public void プレイリストの中で上下に動かし外す()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        var c = AddTrack("c");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, [a.Id, b.Id, c.Id]);
        var vm = NewVm();
        vm.SelectedNode = vm.PlaylistsNode.Children[0];

        vm.SelectedRow = vm.Rows[0];
        vm.MoveUpCommand.Execute(null);    // 一番上はそれ以上動かない
        Assert.Equal(["a", "b", "c"], vm.Rows.Select(r => r.Title));
        vm.MoveDownCommand.Execute(null);
        Assert.Equal(["b", "a", "c"], vm.Rows.Select(r => r.Title));
        Assert.Equal(1, vm.SelectedRow!.PlaylistIndex);
        vm.MoveUpCommand.Execute(null);
        Assert.Equal(["a", "b", "c"], vm.Rows.Select(r => r.Title));

        vm.SelectedRow = vm.Rows[1];
        vm.RemoveFromPlaylistCommand.Execute(null);
        Assert.Equal(["a", "c"], vm.Rows.Select(r => r.Title));
        Assert.Equal(3, _lib.Tracks.All.Count);   // ライブラリの曲は残る
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ライブラリから外すときは確認する(bool confirm, bool removed)
    {
        AddTrack("a");
        var vm = NewVm();
        Assert.False(vm.RemoveFromLibraryCommand.CanExecute(null));
        Assert.False(await vm.RemoveSelectedFromLibraryAsync());
        vm.SelectedRow = vm.Rows[0];
        _dialogs.Confirm = confirm;

        Assert.Equal(removed, await vm.RemoveSelectedFromLibraryAsync());
        Assert.Equal(removed ? 0 : 1, vm.Rows.Count);
        Assert.Contains("「a」をライブラリから外しますか？（曲ファイルは消えません）", _dialogs.Asked);
        vm.RemoveFromLibraryCommand.Execute(null);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData("5", true)]
    [InlineData(0, true)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    [InlineData("x", false)]
    [InlineData(null, false)]
    public void 評価を変える(object? value, bool ok)
    {
        AddTrack("a");
        var vm = NewVm();
        Assert.False(vm.SetRatingCommand.CanExecute(3));
        vm.SelectedRow = vm.Rows[0];

        Assert.Equal(ok, vm.SetRatingCommand.CanExecute(value));
        vm.SetRatingCommand.Execute(value);
        if (ok)
        {
            Assert.Equal(LibraryViewModel.ParseInt(value), _lib.Tracks.All[0].Rating);
        }
    }

    // 判定: 曲を選んでいる && 見つからない印なし && デッキ 1〜4
    [Theory]
    [InlineData(true, false, 1, true)]
    [InlineData(true, false, "4", true)]
    [InlineData(false, false, 1, false)]
    [InlineData(true, true, 1, false)]
    [InlineData(true, false, 0, false)]
    [InlineData(true, false, 5, false)]
    public void デッキへ読み込むと試聴の受け口(bool selected, bool missing, object deck, bool ok)
    {
        var a = AddTrack("a");
        _lib.Tracks.SetMissing(a.Id, missing);
        var vm = NewVm();
        vm.SelectedRow = selected ? vm.Rows[0] : null;
        LoadToDeckEventArgs? loaded = null;
        LibraryTrack? previewed = null;
        vm.LoadToDeckRequested += (_, e) => loaded = e;
        vm.PreviewRequested += (_, t) => previewed = t;

        Assert.Equal(ok, vm.LoadToDeckCommand.CanExecute(deck));
        vm.LoadToDeckCommand.Execute(deck);
        vm.PreviewCommand.Execute(null);

        Assert.Equal(ok ? new LoadToDeckEventArgs(a, LibraryViewModel.ParseInt(deck)!.Value) : null, loaded);
        Assert.Equal(selected && !missing, previewed is not null);
    }

    [Fact]
    public void 受け取る相手がいなくてもデッキへと試聴は落ちない()
    {
        AddTrack("a");
        var vm = NewVm();
        vm.SelectedRow = vm.Rows[0];
        vm.LoadToDeckCommand.Execute(1);
        vm.PreviewCommand.Execute(null);
    }

    [Fact]
    public async Task M3Uを読み込むとプレイリストができて選ばれる()
    {
        Touch("m", "a.mp3");
        string m3u = Path.Combine(_dir, "m", "週末.m3u8");
        File.WriteAllText(m3u, "a.mp3\nnone.mp3\n");
        Playlist f = _lib.Playlists.CreateFolder("箱");
        var vm = NewVm();
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        _dialogs.OpenPath = m3u;

        var r = await vm.ImportPlaylistAsync();

        Assert.Equal(f.Id, r!.Playlist.ParentId);
        Assert.Equal("週末", vm.SelectedNode!.Name);
        Assert.Equal(["a"], vm.Rows.Select(x => x.Title));
        Assert.Equal("「週末」を読み込みました（新しい曲 1・既にある曲 0・見つからない曲 1）", vm.MessageText);

        // 一番上に読み込む（プレイリストを選んでいるとき）
        Assert.Null((await vm.ImportPlaylistAsync())!.Playlist.ParentId);
    }

    [Fact]
    public async Task M3Uを選ばなければ何もせず_読めなければ知らせる()
    {
        var vm = NewVm();
        Assert.Null(await vm.ImportPlaylistAsync());
        vm.ImportPlaylistCommand.Execute(null);

        _dialogs.OpenPath = Path.Combine(_dir, "なし.m3u8");
        Assert.Null(await vm.ImportPlaylistAsync());
        Assert.StartsWith("プレイリストを読み込めませんでした", vm.MessageText, StringComparison.Ordinal);
        Assert.Empty(_lib.Playlists.All);
    }

    [Fact]
    public async Task M3U8に書き出す()
    {
        var a = AddTrack("a");
        Playlist p = _lib.Playlists.CreatePlaylist("金曜");
        _lib.Playlists.AddTracks(p.Id, [a.Id]);
        var vm = NewVm();
        Assert.False(vm.ExportPlaylistCommand.CanExecute(null));
        Assert.False(await vm.ExportPlaylistAsync());
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        Assert.True(vm.ExportPlaylistCommand.CanExecute(null));

        Assert.False(await vm.ExportPlaylistAsync());   // 保存先を選ばなかった
        Assert.Contains("金曜.m3u8", _dialogs.Asked);

        _dialogs.SavePath = Path.Combine(_dir, "out.m3u8");
        Assert.True(await vm.ExportPlaylistAsync());
        Assert.Contains(a.Path, File.ReadAllText(_dialogs.SavePath));
        Assert.Equal("「金曜」を書き出しました（1 曲）", vm.MessageText);

        _dialogs.SavePath = Path.Combine(_dir, "ない場所", "out.m3u8");
        Assert.False(await vm.ExportPlaylistAsync());
        Assert.StartsWith("プレイリストを書き出せませんでした", vm.MessageText, StringComparison.Ordinal);
        vm.ExportPlaylistCommand.Execute(null);
    }

    [Fact]
    public void T_R97_プレイリストをP1のプレイヤーで開く()
    {
        // 判定: プレイリストを選んでいる × P1 の部品がある（録音 テスト仕様書 4.10）
        var a = AddTrack("a");
        Playlist p = _lib.Playlists.CreatePlaylist("金曜/夜");
        _lib.Playlists.AddTracks(p.Id, [a.Id]);
        var started = new List<IReadOnlyList<string>>();
        bool exists = true;
        var launcher = new Dj1.P1Link.Locating.P1Launcher(true, "/l", "/h", (_, args) => started.Add(args), _ => exists);
        var vm = NewVm();
        vm.P1PlaylistFolder = Path.Combine(_dir, "p1");
        Assert.False(vm.OpenPlaylistInP1Command.CanExecute(null));   // 選んでいない・部品なし
        Assert.False(vm.OpenPlaylistInP1());
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        Assert.False(vm.OpenPlaylistInP1Command.CanExecute(null));   // 部品なし
        Assert.False(vm.OpenPlaylistInP1());
        vm.P1 = launcher;
        Assert.Same(launcher, vm.P1);
        Assert.True(vm.OpenPlaylistInP1Command.CanExecute(null));
        vm.OpenPlaylistInP1Command.Execute(null);
        string m3u = Path.Combine(_dir, "p1", "金曜_夜.m3u8");
        Assert.Equal([[m3u]], started);
        Assert.Contains(a.Path, File.ReadAllText(m3u));
        Assert.Equal("「金曜/夜」を P1 で開きました（1 曲）", vm.MessageText);

        exists = false;
        Assert.False(vm.OpenPlaylistInP1());
        Assert.Equal(Dj1.P1Link.Locating.P1Launcher.NotFoundText, vm.MessageText);

        vm.SelectedNode = vm.AllTracksNode;
        Assert.False(vm.OpenPlaylistInP1Command.CanExecute(null));   // プレイリスト以外
        Assert.False(vm.OpenPlaylistInP1());
        vm.SelectedNode = null;
        Assert.False(vm.OpenPlaylistInP1Command.CanExecute(null));
        Assert.False(vm.OpenPlaylistInP1());
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "Music-Player-DJ1"), NewVm().P1PlaylistFolder, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("auth")]
    [InlineData("win32")]
    [InlineData("invalid")]
    public void T_R98_P1で開けなければ理由を出す(string kind)
    {
        Exception error = kind switch
        {
            "io" => new IOException("失敗"),
            "auth" => new UnauthorizedAccessException("失敗"),
            "win32" => new System.ComponentModel.Win32Exception(2, "失敗"),
            _ => new InvalidOperationException("失敗"),
        };
        _lib.Playlists.CreatePlaylist("金曜");
        var vm = NewVm();
        vm.P1PlaylistFolder = Path.Combine(_dir, "p1");
        vm.P1 = new Dj1.P1Link.Locating.P1Launcher(true, "/l", "/h", (_, _) => throw error, _ => true);
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        Assert.False(vm.OpenPlaylistInP1());
        Assert.Equal("P1 で開けませんでした: 失敗", vm.MessageText);
    }

    [Fact]
    public void T_R99_名前が使えない文字だけのプレイリストは既定の名前で書き出す()
    {
        _lib.Playlists.CreatePlaylist("...");
        var vm = NewVm();
        vm.P1PlaylistFolder = Path.Combine(_dir, "p1");
        vm.P1 = new Dj1.P1Link.Locating.P1Launcher(true, "/l", "/h", (_, _) => { }, _ => true);
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        Assert.True(vm.OpenPlaylistInP1());
        Assert.True(File.Exists(Path.Combine(_dir, "p1", "プレイリスト.m3u8")));
    }

    [Fact]
    public void 履歴は日ごとに出て今日の印が付き_再生した順と時刻()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        var vm = NewVm();
        _time.Now = new DateTimeOffset(2026, 12, 14, 22, 0, 0, TimeSpan.FromHours(9));
        _lib.History.Record(a.Id, 1);
        _time.Now = new DateTimeOffset(2026, 12, 15, 21, 5, 0, TimeSpan.FromHours(9));
        _lib.History.Record(b.Id, 2);
        _lib.History.Record("消えた曲", 3);
        _lib.History.Record(a.Id, 1);

        Assert.Equal(["2026/12/15（今日）", "2026/12/14"], vm.HistoryNode.Children.Select(n => n.Name));
        vm.SelectedNode = vm.HistoryNode.Children[0];
        Assert.Equal(["b", "a"], vm.Rows.Select(r => r.Title));
        Assert.Equal("21:05", vm.Rows[0].PlayedText);

        // 履歴が増えても同じ日を選んだまま
        _lib.History.Record(b.Id, 1);
        Assert.Equal(new DateOnly(2026, 12, 15), vm.SelectedNode!.Day);
        Assert.Equal(3, vm.Rows.Count);
    }

    [Theory]
    [InlineData(LibraryNodeKind.PlaylistsRoot)]
    [InlineData(LibraryNodeKind.HistoryRoot)]
    [InlineData(LibraryNodeKind.Folder)]
    public void 曲を持たない項目は空(LibraryNodeKind kind)
    {
        AddTrack("a");
        _lib.Playlists.CreateFolder("F");
        var vm = NewVm();
        vm.SelectedNode = kind switch
        {
            LibraryNodeKind.PlaylistsRoot => vm.PlaylistsNode,
            LibraryNodeKind.HistoryRoot => vm.HistoryNode,
            _ => vm.PlaylistsNode.Children[0],
        };

        Assert.Empty(vm.Rows);
        Assert.Equal("0 曲", vm.StatusText);
    }

    [Fact]
    public async Task 何も選んでいなければ一番上に作り読み込み並べ替えはできない()
    {
        Touch("m", "a.mp3");
        string m3u = Path.Combine(_dir, "m", "x.m3u");
        File.WriteAllText(m3u, "a.mp3\n");
        var vm = NewVm();
        vm.SelectedNode = null;
        Assert.False(vm.CanEditPlaylistOrder);
        Assert.Null((await vm.NewPlaylistAsync(isFolder: false))!.ParentId);
        vm.SelectedNode = null;
        _dialogs.OpenPath = m3u;
        Assert.Null((await vm.ImportPlaylistAsync())!.Playlist.ParentId);
    }

    [Fact]
    public async Task 画面の更新が遅れていても落ちない()
    {
        // 知らせを画面に届けない（届く前の状態を作る）
        var vm = new LibraryViewModel(_lib, () => _folders, _dialogs, _ => { }, _time);
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        vm.RebuildTree();
        vm.SelectedNode = vm.PlaylistsNode.Children[0];
        _lib.Playlists.Delete(p.Id);

        vm.RefreshRows();   // 消えたプレイリストを選んだまま
        Assert.Empty(vm.Rows);

        // 作ったプレイリストがまだツリーにないときは選び直さない
        _lib.Playlists.CreatePlaylist("Q");
        LibraryNodeViewModel before = vm.SelectedNode!;
        Playlist created = (await vm.NewPlaylistAsync(isFolder: false))!;
        Assert.NotEqual(created.Id, before.PlaylistId);
        Assert.Same(before, vm.SelectedNode);
    }

    [Fact]
    public void 何も選んでいなければ空で題も空()
    {
        AddTrack("a");
        var vm = NewVm();
        vm.SelectedNode = null;
        Assert.Empty(vm.Rows);
        Assert.Equal(string.Empty, vm.ListTitle);
        vm.RebuildTree();
        Assert.Same(vm.AllTracksNode, vm.SelectedNode);
    }

    [Fact]
    public void 開いたフォルダは作り直しても開いたまま_消えた項目を選んでいたら全曲()
    {
        Playlist f = _lib.Playlists.CreateFolder("F");
        Playlist inner = _lib.Playlists.CreateFolder("G", f.Id);
        Playlist p = _lib.Playlists.CreatePlaylist("P", inner.Id);
        var vm = NewVm();
        vm.PlaylistsNode.Children[0].IsExpanded = true;
        vm.SelectedNode = vm.PlaylistsNode.Children[0].Children[0].Children[0];

        _lib.Playlists.CreatePlaylist("Q");
        Assert.True(vm.PlaylistsNode.Children[0].IsExpanded);
        Assert.False(vm.PlaylistsNode.Children[0].Children[0].IsExpanded);
        Assert.Equal(p.Id, vm.SelectedNode!.PlaylistId);

        _lib.Playlists.Delete(p.Id);
        Assert.Same(vm.AllTracksNode, vm.SelectedNode);
    }

    [Fact]
    public void ツリーの項目の決まり()
    {
        var folder = new LibraryNodeViewModel(LibraryNodeKind.Folder, "F", 1);
        var playlist = new LibraryNodeViewModel(LibraryNodeKind.Playlist, "P", 2);
        var day = new LibraryNodeViewModel(LibraryNodeKind.HistoryDay, "12/15", day: new DateOnly(2026, 12, 15));
        var root = new LibraryNodeViewModel(LibraryNodeKind.PlaylistsRoot, "プレイリスト");
        folder.Children.Add(playlist);
        root.Children.Add(folder);

        Assert.Equal(("フォルダ F", "プレイリスト P", "履歴 12/15", "プレイリスト"), (folder.AccessibleName, playlist.AccessibleName, day.AccessibleName, root.AccessibleName));
        Assert.Equal((true, true, false, false), (folder.IsEditable, playlist.IsEditable, day.IsEditable, root.IsEditable));
        Assert.Equal((true, false, false, true), (folder.IsContainer, playlist.IsContainer, day.IsContainer, root.IsContainer));
        Assert.Same(playlist, root.Find(n => n.PlaylistId == 2));
        Assert.Null(root.Find(n => n.PlaylistId == 9));
    }

    [Theory]
    [InlineData(0, "--:--")]
    [InlineData(-1, "--:--")]
    [InlineData(59.6, "1:00")]
    [InlineData(61, "1:01")]
    [InlineData(3600, "60:00")]
    public void 長さの表示(double sec, string expected)
    {
        Assert.Equal(expected, TrackRowViewModel.FormatDuration(sec));
    }

    [Fact]
    public void 曲の行の表示()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
        var t = new LibraryTrack
        {
            Id = "x", Title = "曲", Artist = "人", Album = "盤", Bpm = 127.96, Key = "Am", DurationSec = 61, Rating = 2,
            AddedAt = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), Missing = true,
        };
        var row = new TrackRowViewModel(t, "/a.png", zone, 3, new DateTimeOffset(2026, 12, 15, 0, 30, 0, TimeSpan.Zero));

        Assert.Equal(("x", "曲", "人", "盤"), (row.Id, row.Title, row.Artist, row.Album));
        Assert.Equal(("128.0", "Am", "1:01", "★★···"), (row.BpmText, row.KeyText, row.DurationText, row.RatingText));
        Assert.Equal(("2026/12/15", "09:30"), (row.AddedText, row.PlayedText));
        Assert.True(row.IsMissing);
        Assert.True(row.HasArtwork);
        Assert.Equal(3, row.PlaylistIndex);
        Assert.Equal("人 - 曲", row.AccessibleName);

        var plain = new TrackRowViewModel(new LibraryTrack { Title = "曲" }, null, zone);
        Assert.Equal(("", "", "", "曲", false), (plain.BpmText, plain.KeyText, plain.PlayedText, plain.AccessibleName, plain.HasArtwork));
        Assert.Throws<ArgumentNullException>(() => new TrackRowViewModel(null!, null, zone));
        Assert.Throws<ArgumentNullException>(() => new TrackRowViewModel(t, null, null!));
    }

    [Fact]
    public void メイン画面にライブラリを入れると知らせる()
    {
        var main = new MainViewModel(new Dj1.Core.Settings.Dj1Settings(), _ => { }, _time);
        var changed = new List<string?>();
        main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Null(main.Library);

        var vm = NewVm();
        main.Library = vm;

        Assert.Same(vm, main.Library);
        Assert.Equal([nameof(MainViewModel.Library)], changed);
    }

    [Fact]
    public void 引数の確認()
    {
        Func<IReadOnlyList<string>> f = () => _folders;
        Action<Action> post = a => a();
        Assert.Throws<ArgumentNullException>(() => new LibraryViewModel(null!, f, _dialogs, post, _time));
        Assert.Throws<ArgumentNullException>(() => new LibraryViewModel(_lib, null!, _dialogs, post, _time));
        Assert.Throws<ArgumentNullException>(() => new LibraryViewModel(_lib, f, null!, post, _time));
        Assert.Throws<ArgumentNullException>(() => new LibraryViewModel(_lib, f, _dialogs, null!, _time));
        Assert.Throws<ArgumentNullException>(() => new LibraryViewModel(_lib, f, _dialogs, post, null!));
    }
}
