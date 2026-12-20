using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class TrackRepositoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();
    private readonly FakeTime _time = new();
    private readonly LibraryStore _store;

    public TrackRepositoryTests()
    {
        _store = new LibraryStore(Path.Combine(_dir.Path, "library"), _log);
    }

    public void Dispose() => _dir.Dispose();

    private TrackRepository NewRepo() => new(_store, _time);

    private static TrackTags Tags(string title, double sec = 180, byte[]? art = null)
        => new(title, "アーティスト", "アルバム", "House", sec, art, art is null ? null : "image/png");

    [Fact]
    public void 加えると保存され読み直せる()
    {
        var repo = NewRepo();
        int changed = 0;
        repo.Changed += (_, _) => changed++;
        string path = _dir.Touch("music", "a.mp3");

        LibraryTrack t = repo.Add(path, Tags("曲A"), TrackSources.Local);

        Assert.Equal(1, changed);
        Assert.True(Guid.TryParse(t.Id, out _));
        Assert.Equal(_time.Now, t.AddedAt);
        Assert.Equal("曲A", t.Title);
        Assert.Equal("アーティスト", t.Artist);
        Assert.Equal("アルバム", t.Album);
        Assert.Equal("House", t.Genre);
        Assert.Equal(180, t.DurationSec);
        Assert.Null(t.ArtworkFile);
        var again = NewRepo();
        Assert.Equal(t.Id, Assert.Single(again.All).Id);
        Assert.Same(again.All[0], again.Get(t.Id));
        Assert.Null(again.Get("なし"));
    }

    [Fact]
    public void 同じ場所は大文字小文字を区別せず既にある曲を返す()
    {
        var repo = NewRepo();
        string path = _dir.Touch("music", "a.mp3");
        LibraryTrack first = repo.Add(path, Tags("曲A"), TrackSources.Local);

        Assert.Same(first, repo.Add(path.ToUpperInvariant(), Tags("別"), TrackSources.P1));
        Assert.Same(first, repo.FindByPath(path.ToUpperInvariant()));
        Assert.Null(repo.FindByPath(_dir.File("none.mp3")));
        Assert.Single(repo.All);
    }

    [Fact]
    public void ジャケットがあれば保存する()
    {
        var repo = NewRepo();
        LibraryTrack t = repo.Add(_dir.Touch("a.mp3"), Tags("曲A", art: [9, 9]), TrackSources.Local);

        Assert.Equal(t.Id + ".png", t.ArtworkFile);
        Assert.True(File.Exists(_store.ArtworkPath(t.ArtworkFile)));

        // 外しても画像はすぐには消さない（元に戻すため。起動時・終了時に MusicLibrary.DeleteUnusedArtwork で消す）
        Assert.True(repo.Remove(t.Id));
        Assert.True(File.Exists(_store.ArtworkPath(t.ArtworkFile)));
        Assert.False(repo.Remove(t.Id));
    }

    // 判定: Missing && 曲名が同じ && |長さの差| <= 0.5
    [Theory]
    [InlineData(true, "曲A", 180.5, true)]   // すべて真（差がちょうど 0.5）
    [InlineData(true, "曲a", 179.5, true)]   // 大文字・小文字は区別しない
    [InlineData(false, "曲A", 180.0, false)] // 見つからない印なし
    [InlineData(true, "曲B", 180.0, false)]  // 曲名が違う
    [InlineData(true, "曲A", 180.6, false)]  // 長さの差が 0.5 を超える
    public void 場所が変わった曲を探す(bool missing, string title, double sec, bool found)
    {
        var repo = NewRepo();
        LibraryTrack t = repo.Add(_dir.Touch("a.mp3"), Tags("曲A", 180), TrackSources.Local);
        repo.SetMissing(t.Id, missing);

        Assert.Equal(found, repo.FindRelocated(title, sec) is not null);
    }

    [Fact]
    public void 場所を変えると見つからない印も外す()
    {
        var repo = NewRepo();
        LibraryTrack t = repo.Add(_dir.Touch("a.mp3"), Tags("曲A"), TrackSources.Local);
        repo.SetMissing(t.Id, true);
        string moved = _dir.Touch("new", "a.mp3");

        Assert.True(repo.Relocate(t.Id, moved));
        Assert.Equal(Path.GetFullPath(moved), t.Path);
        Assert.False(t.Missing);
        Assert.False(repo.Relocate("なし", moved));
        Assert.False(repo.SetMissing("なし", true));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    public void 評価は0から5に収める(int input, int expected)
    {
        var repo = NewRepo();
        LibraryTrack t = repo.Add(_dir.Touch("a.mp3"), Tags("曲A"), TrackSources.Local);

        Assert.True(repo.SetRating(t.Id, input));
        Assert.Equal(expected, t.Rating);
        Assert.False(repo.SetRating("なし", 1));
    }

    [Theory]
    [InlineData(128.0, "Am", "Am")]
    [InlineData(null, null, null)]
    [InlineData(null, " ", null)]
    public void 解析の結果を入れる(double? bpm, string? key, string? expectedKey)
    {
        var repo = NewRepo();
        LibraryTrack t = repo.Add(_dir.Touch("a.mp3"), Tags("曲A"), TrackSources.Local);

        Assert.True(repo.SetAnalysis(t.Id, bpm, key));
        Assert.Equal(bpm, t.Bpm);
        Assert.Equal(expectedKey, t.Key);
        Assert.False(repo.SetAnalysis("なし", 1, null));
    }

    [Fact]
    public void まとめて変えると保存は最後の1回_入れ子と二重のDisposeも扱う()
    {
        var repo = NewRepo();
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        using (repo.Defer())
        {
            IDisposable inner = repo.Defer();
            repo.Add(_dir.Touch("a.mp3"), Tags("A"), TrackSources.Local);
            repo.Add(_dir.Touch("b.mp3"), Tags("B"), TrackSources.Local);
            inner.Dispose();
            inner.Dispose();
            Assert.Equal(0, changed);
            Assert.False(File.Exists(Path.Combine(_store.Folder, LibraryStore.TracksFile)));
        }

        Assert.Equal(1, changed);
        Assert.Equal(2, NewRepo().All.Count);

        // 変更がなければ保存しない
        using (repo.Defer())
        {
        }

        Assert.Equal(1, changed);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new TrackRepository(null!, _time));
        Assert.Throws<ArgumentNullException>(() => new TrackRepository(_store, null!));
        var repo = NewRepo();
        Assert.Throws<ArgumentNullException>(() => repo.Add("a.mp3", null!, TrackSources.Local));
        Assert.Throws<ArgumentException>(() => repo.Add("a.mp3", Tags("A"), " "));
    }
}
