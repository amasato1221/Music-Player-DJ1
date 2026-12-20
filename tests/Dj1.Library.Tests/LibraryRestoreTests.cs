using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

/// <summary>元に戻すための入り口（プレイリスト・キュー点・ジャケット画像。曲情報と元に戻す_テスト仕様書 3.3）。</summary>
public sealed class LibraryRestoreTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly LibraryStore _store;

    public LibraryRestoreTests()
    {
        _store = new LibraryStore(Path.Combine(_dir.Path, "library"), new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    // R-01 写しは曲の並びも別物にする
    [Fact]
    public void プレイリストの写しは曲の並びも写す()
    {
        var p = new Playlist { Id = 3, Name = "p", TrackIds = ["a"] };
        Playlist copy = p.Copy();
        copy.TrackIds.Add("b");
        Assert.Equal(["a"], p.TrackIds);
        Assert.Equal(3, copy.Id);
    }

    // R-02 フォルダを消して戻すと中身も同じ ID で戻る。既にある ID は戻さない
    [Fact]
    public void 消したフォルダを中身ごと戻す()
    {
        var repo = new PlaylistRepository(_store);
        Playlist folder = repo.CreateFolder("F");
        Playlist inner = repo.CreatePlaylist("P", folder.Id);
        repo.AddTracks(inner.Id, ["t1", "t2"]);
        Playlist other = repo.CreatePlaylist("O");

        IReadOnlyList<Playlist> saved = repo.CopySubtree(folder.Id);
        Assert.Equal(2, saved.Count);
        Assert.Empty(repo.CopySubtree(999));
        Assert.True(repo.Delete(folder.Id));
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        Assert.Equal(2, repo.Restore(saved));
        Assert.Equal(1, changed);
        var again = new PlaylistRepository(_store);
        Assert.Equal(["t1", "t2"], again.Get(inner.Id)!.TrackIds);
        Assert.Equal(folder.Id, again.Get(inner.Id)!.ParentId);

        Assert.Equal(0, repo.Restore(saved));   // もうある → 何もしない（保存もしない）
        Assert.Equal(1, changed);
        Assert.Equal(3, repo.All.Count);
        Assert.NotNull(repo.Get(other.Id));
        Assert.Throws<ArgumentNullException>(() => repo.Restore(null!));
    }

    // R-03 消した ID はこの起動の間は使い回さない（戻したときにぶつからない）。読み込み直後は一番大きい ID の次から
    [Fact]
    public void 消したIDは使い回さない()
    {
        var repo = new PlaylistRepository(_store);
        Playlist a = repo.CreatePlaylist("A");
        Playlist b = repo.CreatePlaylist("B");
        repo.Delete(b.Id);
        Playlist c = repo.CreatePlaylist("C");
        Assert.Equal(b.Id + 1, c.Id);

        repo.Restore([new Playlist { Id = 10, Name = "戻した" }]);
        Assert.Equal(11, repo.CreatePlaylist("D").Id);
        Assert.Equal(12, new PlaylistRepository(_store).CreatePlaylist("E").Id);
        Assert.Equal(1, a.Id);
    }

    // R-04 曲が入っている場所（プレイリストの ID の順・位置の順）
    [Fact]
    public void 曲が入っているプレイリストと位置を探す()
    {
        var repo = new PlaylistRepository(_store);
        Playlist p1 = repo.CreatePlaylist("1");
        Playlist p2 = repo.CreatePlaylist("2");
        repo.AddTracks(p2.Id, ["x", "t", "t"]);
        repo.AddTracks(p1.Id, ["t"]);

        Assert.Equal([(p1.Id, 0), (p2.Id, 1), (p2.Id, 2)], repo.FindTrack("t"));
        Assert.Empty(repo.FindTrack("なし"));
    }

    // R-05 キュー点も消した ID を使い回さない。戻すと一番大きい ID を覚える
    [Fact]
    public void キュー点の消したIDは使い回さない()
    {
        var repo = new CueRepository(_store);
        CuePoint a = repo.AddMemoryCue("t", 1);
        CuePoint b = repo.AddMemoryCue("t", 2);
        repo.Delete(b.Id);
        Assert.Equal(b.Id + 1, repo.AddMemoryCue("t", 3).Id);

        repo.Restore(new CuePoint { Id = 20, TrackId = "t", Kind = CueKind.Memory, PositionSeconds = 9 });
        Assert.Equal(21, repo.AddMemoryCue("t", 4).Id);
        Assert.Equal(22, new CueRepository(_store).AddMemoryCue("t", 5).Id);
        Assert.Equal(1, a.Id);
    }

    // R-06 判定: 画像のフォルダがない / 使っている画像 / 使っていない画像
    [Fact]
    public void 使っていないジャケット画像だけを消す()
    {
        var lib = new MusicLibrary(Path.Combine(_dir.Path, "lib2"), new RecordingLogger(), new FakeTagReader(), new FakeTime());
        Assert.Equal(0, lib.DeleteUnusedArtwork());   // フォルダがない

        LibraryTrack keep = lib.Tracks.Add(_dir.Touch("k.mp3"), new TrackTags("K", "", "", "", 1, [1], "image/png"), TrackSources.Local);
        LibraryTrack gone = lib.Tracks.Add(_dir.Touch("g.mp3"), new TrackTags("G", "", "", "", 1, [2], "image/jpeg"), TrackSources.Local);
        lib.RemoveTrack(gone.Id);
        string gonePath = lib.Store.ArtworkPath(gone.ArtworkFile)!;
        Assert.True(File.Exists(gonePath));   // 外した直後は残す

        Assert.Equal(1, lib.DeleteUnusedArtwork());
        Assert.False(File.Exists(gonePath));
        Assert.True(File.Exists(lib.Store.ArtworkPath(keep.ArtworkFile)));
    }

    // R-07 起動時（作成時）にも前回外した曲の画像を片付ける
    [Fact]
    public void 起動時に前回外した曲の画像を片付ける()
    {
        string folder = Path.Combine(_dir.Path, "lib3");
        var lib = new MusicLibrary(folder, new RecordingLogger(), new FakeTagReader(), new FakeTime());
        LibraryTrack t = lib.Tracks.Add(_dir.Touch("a.mp3"), new TrackTags("A", "", "", "", 1, [1], "image/png"), TrackSources.Local);
        string art = lib.Store.ArtworkPath(t.ArtworkFile)!;
        lib.RemoveTrack(t.Id);
        Assert.True(File.Exists(art));

        _ = new MusicLibrary(folder, new RecordingLogger(), new FakeTagReader(), new FakeTime());
        Assert.False(File.Exists(art));
    }
}
