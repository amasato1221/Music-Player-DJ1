using Dj1.Library.Models;
using Dj1.Library.Playlists;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class PlaylistFilesTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeTagReader _tags = new();
    private readonly TrackRepository _tracks;
    private readonly PlaylistRepository _playlists;
    private readonly PlaylistFiles _files;

    public PlaylistFilesTests()
    {
        var store = new LibraryStore(Path.Combine(_dir.Path, "library"), new RecordingLogger());
        _tracks = new TrackRepository(store, new FakeTime());
        _playlists = new PlaylistRepository(store);
        _files = new PlaylistFiles(_tracks, _playlists, _tags);
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 読み込むと曲を加えてプレイリストを作る_既にある曲はそれを使う()
    {
        string a = _dir.Touch("m", "a.mp3");
        string b = _dir.Touch("m", "b.wav");
        _tags.Tags[a] = new TrackTags("曲A", "", "", "", 100);
        LibraryTrack existing = _tracks.Add(b, new TrackTags("曲B", "", "", "", 1), TrackSources.Local);
        _dir.Touch("m", "doc.txt");
        string m3u = _dir.File("m", "金曜.m3u8");
        File.WriteAllText(m3u, "#EXTM3U\na.mp3\nb.wav\nnone.mp3\ndoc.txt\na.mp3\n");
        Playlist folder = _playlists.CreateFolder("P1");

        PlaylistImportResult r = _files.Import(m3u, TrackSources.P1, PlaylistSources.P1, folder.Id);

        Assert.Equal((1, 2, 2), (r.Added, r.Existing, r.Missing));
        Assert.Equal("金曜", r.Playlist.Name);
        Assert.Equal(PlaylistSources.P1, r.Playlist.Source);
        Assert.Equal(folder.Id, r.Playlist.ParentId);
        LibraryTrack added = _tracks.FindByPath(a)!;
        Assert.Equal(TrackSources.P1, added.Source);
        Assert.Equal("曲A", added.Title);
        Assert.Equal([added.Id, existing.Id, added.Id], r.Playlist.TrackIds);
    }

    [Fact]
    public void タグを読めない曲はファイル名で入れる_曲がなければ空のプレイリスト()
    {
        string a = _dir.Touch("x.ogg");
        string m3u = _dir.File("one.m3u");
        File.WriteAllText(m3u, "x.ogg\n");

        PlaylistImportResult r = _files.Import(m3u);
        Assert.Equal("x", _tracks.FindByPath(a)!.Title);
        Assert.Equal(TrackSources.Local, _tracks.FindByPath(a)!.Source);
        Assert.Equal(PlaylistSources.Dj1, r.Playlist.Source);

        string empty = _dir.File("empty.m3u");
        File.WriteAllText(empty, "#EXTM3U\n");
        Assert.Empty(_files.Import(empty).Playlist.TrackIds);
    }

    [Fact]
    public void 書き出すとアーティストつきの名前で外された曲は飛ばす()
    {
        LibraryTrack a = _tracks.Add(_dir.Touch("a.mp3"), new TrackTags("曲A", "DJ", "", "", 215.4), TrackSources.Local);
        LibraryTrack b = _tracks.Add(_dir.Touch("b.mp3"), new TrackTags("曲B", "", "", "", 0), TrackSources.Local);
        Playlist p = _playlists.CreatePlaylist("p");
        _playlists.AddTracks(p.Id, [a.Id, "消えた曲", b.Id]);
        string path = _dir.File("out.m3u8");

        Assert.Equal(2, _files.Export(p.Id, path));
        Assert.Equal($"#EXTM3U\r\n#EXTINF:215,DJ - 曲A\r\n{a.Path}\r\n#EXTINF:-1,曲B\r\n{b.Path}\r\n", File.ReadAllText(path));
        Assert.Throws<ArgumentException>(() => _files.Export(99, path));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new PlaylistFiles(null!, _playlists, _tags));
        Assert.Throws<ArgumentNullException>(() => new PlaylistFiles(_tracks, null!, _tags));
        Assert.Throws<ArgumentNullException>(() => new PlaylistFiles(_tracks, _playlists, null!));
    }
}
