using Dj1.Library.Models;
using Dj1.Library.Scanning;

namespace Dj1.Library.Tests;

public sealed class MusicLibraryTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 曲を外すとプレイリストからも外れる()
    {
        var lib = new MusicLibrary(_dir.Path, new RecordingLogger(), new FakeTagReader(), new FakeTime());
        LibraryTrack t = lib.Tracks.Add(_dir.Touch("a.mp3"), TrackTags.FromFileName("a.mp3"), TrackSources.Local);
        Playlist p = lib.Playlists.CreatePlaylist("p");
        lib.Playlists.AddTracks(p.Id, [t.Id]);

        Assert.True(lib.RemoveTrack(t.Id));
        Assert.Empty(lib.Tracks.All);
        Assert.Empty(p.TrackIds);
        Assert.False(lib.RemoveTrack(t.Id));
        Assert.True(File.Exists(_dir.File("a.mp3")));   // 曲ファイルは消さない
    }

    [Fact]
    public void 部品を省くと本物の部品を使う()
    {
        var log = new RecordingLogger();
        var lib = new MusicLibrary(_dir.Path, log);

        Assert.IsType<TagLibTagReader>(lib.TagReader);
        Assert.Equal(_dir.Path, lib.Store.Folder);
        Assert.NotNull(lib.Scanner);
        Assert.NotNull(lib.PlaylistFiles);
        Assert.NotNull(lib.History);
        Assert.Throws<ArgumentNullException>(() => new MusicLibrary(_dir.Path, null!));
    }
}
