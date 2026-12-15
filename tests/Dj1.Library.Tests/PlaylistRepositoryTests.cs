using Dj1.Library.Models;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class PlaylistRepositoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly LibraryStore _store;

    public PlaylistRepositoryTests()
    {
        _store = new LibraryStore(_dir.Path, new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    private PlaylistRepository NewRepo() => new(_store);

    [Fact]
    public void 作ると保存され読み直せる_IDは続き番号()
    {
        var repo = NewRepo();
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        Playlist a = repo.CreatePlaylist(" 金曜の夜 ");
        Playlist f = repo.CreateFolder(null);
        Playlist b = repo.CreatePlaylist("", f.Id, PlaylistSources.P1);

        Assert.Equal((1, 2, 3), (a.Id, f.Id, b.Id));
        Assert.Equal("金曜の夜", a.Name);
        Assert.Equal(PlaylistRepository.DefaultFolderName, f.Name);
        Assert.True(f.IsFolder);
        Assert.Equal(PlaylistRepository.DefaultPlaylistName, b.Name);
        Assert.Equal(f.Id, b.ParentId);
        Assert.Equal(PlaylistSources.P1, b.Source);
        Assert.Equal(3, changed);

        var again = NewRepo();
        Assert.Equal(3, again.All.Count);
        Assert.Equal("金曜の夜", again.Get(1)!.Name);
        Assert.Null(again.Get(99));
    }

    [Fact]
    public void フォルダの中身はフォルダが先で名前順()
    {
        var repo = NewRepo();
        repo.CreatePlaylist("b");
        repo.CreateFolder("z");
        repo.CreatePlaylist("a");
        Playlist inner = repo.CreateFolder("y");
        repo.CreatePlaylist("中", inner.Id);

        Assert.Equal(["y", "z", "a", "b"], repo.Children(null).Select(p => p.Name));
        Assert.Equal(["中"], repo.Children(inner.Id).Select(p => p.Name));
    }

    [Fact]
    public void プレイリストの中や無いフォルダには入れられない()
    {
        var repo = NewRepo();
        Playlist p = repo.CreatePlaylist("p");

        Assert.Throws<ArgumentException>(() => repo.CreatePlaylist("x", p.Id));
        Assert.Throws<ArgumentException>(() => repo.CreateFolder("x", 99));
    }

    [Theory]
    [InlineData("新しい名前", true)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void 名前を変える(string? name, bool ok)
    {
        var repo = NewRepo();
        Playlist p = repo.CreatePlaylist("元");

        Assert.Equal(ok, repo.Rename(p.Id, name));
        Assert.Equal(ok ? name : "元", p.Name);
        Assert.False(repo.Rename(99, "x"));
    }

    [Fact]
    public void フォルダを消すと中身もまとめて消える()
    {
        var repo = NewRepo();
        Playlist top = repo.CreateFolder("上");
        Playlist mid = repo.CreateFolder("中", top.Id);
        repo.CreatePlaylist("下", mid.Id);
        Playlist other = repo.CreatePlaylist("別");

        Assert.True(repo.Delete(top.Id));
        Assert.Equal([other.Id], repo.All.Select(p => p.Id));
        Assert.False(repo.Delete(top.Id));
        Assert.Single(NewRepo().All);
    }

    [Fact]
    public void 壊れたファイルで親子が輪になっていても消せる()
    {
        File.WriteAllText(Path.Combine(_dir.Path, LibraryStore.PlaylistsFile),
            "{\"version\":1,\"items\":[{\"id\":1,\"parentId\":2,\"isFolder\":true},{\"id\":2,\"parentId\":1,\"isFolder\":true},{\"id\":3}]}");
        var repo = NewRepo();

        Assert.True(repo.Delete(1));
        Assert.Equal([3], repo.All.Select(p => p.Id));
    }

    [Fact]
    public void 移す_自分の中や自分自身やプレイリストの中へは移せない()
    {
        var repo = NewRepo();
        Playlist a = repo.CreateFolder("A");
        Playlist b = repo.CreateFolder("B", a.Id);
        Playlist p = repo.CreatePlaylist("P");

        Assert.False(repo.Move(a.Id, b.Id));   // 自分の中のフォルダ
        Assert.False(repo.Move(a.Id, a.Id));   // 自分自身
        Assert.False(repo.Move(b.Id, p.Id));   // プレイリスト
        Assert.False(repo.Move(99, null));     // ない
        Assert.True(repo.Move(p.Id, b.Id));
        Assert.Equal(b.Id, p.ParentId);
        Assert.True(repo.Move(b.Id, null));
        Assert.Null(b.ParentId);
    }

    [Theory]
    [InlineData(null, new[] { "1", "2", "x", "y" })]
    [InlineData(0, new[] { "x", "y", "1", "2" })]
    [InlineData(1, new[] { "1", "x", "y", "2" })]
    [InlineData(2, new[] { "1", "2", "x", "y" })]
    [InlineData(3, new[] { "1", "2", "x", "y" })]
    [InlineData(-1, new[] { "1", "2", "x", "y" })]
    public void 曲を加える位置(int? index, string[] expected)
    {
        var repo = NewRepo();
        Playlist p = repo.CreatePlaylist("p");
        repo.AddTracks(p.Id, ["1", "2"]);

        Assert.True(repo.AddTracks(p.Id, ["x", "y"], index));
        Assert.Equal(expected, p.TrackIds);
    }

    [Fact]
    public void フォルダや空の曲や無いプレイリストには加えない()
    {
        var repo = NewRepo();
        Playlist f = repo.CreateFolder("f");
        Playlist p = repo.CreatePlaylist("p");

        Assert.False(repo.AddTracks(f.Id, ["1"]));
        Assert.False(repo.AddTracks(p.Id, []));
        Assert.False(repo.AddTracks(99, ["1"]));
        Assert.Throws<ArgumentNullException>(() => repo.AddTracks(p.Id, null!));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void 位置を指定して外す(int index, bool ok)
    {
        var repo = NewRepo();
        Playlist p = repo.CreatePlaylist("p");
        repo.AddTracks(p.Id, ["a", "b", "c"]);

        Assert.Equal(ok, repo.RemoveAt(p.Id, index));
        Assert.Equal(ok ? 2 : 3, p.TrackIds.Count);
    }

    // 判定: from<0 || from>=count || to<0 || to>=count || from==to のどれかが真なら動かさない
    [Theory]
    [InlineData(0, 2, true, new[] { "b", "c", "a" })]
    [InlineData(2, 0, true, new[] { "c", "a", "b" })]
    [InlineData(-1, 0, false, new[] { "a", "b", "c" })]
    [InlineData(3, 0, false, new[] { "a", "b", "c" })]
    [InlineData(0, -1, false, new[] { "a", "b", "c" })]
    [InlineData(0, 3, false, new[] { "a", "b", "c" })]
    [InlineData(1, 1, false, new[] { "a", "b", "c" })]
    public void 曲の並びを変える(int from, int to, bool ok, string[] expected)
    {
        var repo = NewRepo();
        Playlist p = repo.CreatePlaylist("p");
        repo.AddTracks(p.Id, ["a", "b", "c"]);

        Assert.Equal(ok, repo.MoveTrack(p.Id, from, to));
        Assert.Equal(expected, p.TrackIds);
    }

    [Fact]
    public void 曲をすべてのプレイリストから外す()
    {
        var repo = NewRepo();
        Playlist p1 = repo.CreatePlaylist("1");
        Playlist p2 = repo.CreatePlaylist("2");
        repo.AddTracks(p1.Id, ["a", "b", "a"]);
        repo.AddTracks(p2.Id, ["a"]);
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        Assert.Equal(3, repo.RemoveTrackEverywhere("a"));
        Assert.Equal(["b"], p1.TrackIds);
        Assert.Empty(p2.TrackIds);
        Assert.Equal(1, changed);
        Assert.Equal(0, repo.RemoveTrackEverywhere("a"));
        Assert.Equal(1, changed);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new PlaylistRepository(null!));
    }
}
