using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Tests;
using Dj1.P1Link.Import;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Tests;

/// <summary>P1 のプレイリスト（L-01）と書き出し先フォルダ（L-02）とパートの種類（P1連携_テスト仕様書 3.4〜3.6）。</summary>
public sealed class PlaylistAndFolderTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void T_I01_P1のプレイリストはP1からの曲とプレイリストになり見つからない曲は数える()
    {
        var lib = new MusicLibrary(Path.Combine(_dir.Path, "lib"), new RecordingLogger(), new FakeTagReader(), new FakeTime());
        string song = _dir.Touch("music", "a.mp3");
        string list = _dir.File("p1", "練習.m3u8");
        File.WriteAllText(list, $"#EXTM3U\n{song}\n{Path.Combine(_dir.Path, "none.mp3")}\n");
        var result = new P1PlaylistImporter(lib).Import(list);
        Assert.Equal(1, result.Added);
        Assert.Equal(1, result.Missing);
        Assert.Equal("練習", result.Playlist.Name);
        Assert.Equal(PlaylistSources.P1, result.Playlist.Source);
        Assert.Equal(TrackSources.P1, lib.Tracks.FindByPath(song)!.Source);
        Assert.Throws<ArgumentNullException>(() => new P1PlaylistImporter(null!));
        Assert.ThrowsAny<ArgumentException>(() => new P1PlaylistImporter(lib).Import(" "));
    }

    [Fact]
    public void T_I02_書き出し先は加える_もうあれば何もしない_普通の登録からは移す()
    {
        var s = new LibrarySettings { Folders = ["/music", "/P1/Out"] };
        Assert.Equal(P1FolderAddResult.Added, P1ExportFolders.Add(s, " /p1/new "));
        Assert.Equal(P1FolderAddResult.AlreadyRegistered, P1ExportFolders.Add(s, "/P1/NEW"));
        Assert.Equal(P1FolderAddResult.Converted, P1ExportFolders.Add(s, "/p1/out"));
        Assert.Equal(["/music"], s.Folders);
        Assert.Equal(["/p1/new", "/p1/out"], s.P1Folders);
        Assert.True(P1ExportFolders.Remove(s, " /P1/NEW "));
        Assert.False(P1ExportFolders.Remove(s, "/p1/new"));
        Assert.Equal(["/p1/out"], s.P1Folders);
    }

    [Fact]
    public void T_I03_書き出し先の引数の誤りは例外()
    {
        Assert.Throws<ArgumentNullException>(() => P1ExportFolders.Add(null!, "x"));
        Assert.ThrowsAny<ArgumentException>(() => P1ExportFolders.Add(new LibrarySettings(), " "));
        Assert.Throws<ArgumentNullException>(() => P1ExportFolders.Remove(null!, "x"));
        Assert.ThrowsAny<ArgumentException>(() => P1ExportFolders.Remove(new LibrarySettings(), ""));
    }

    [Theory]
    [InlineData(StemKind.Vocals, StemPartKinds.Vocals)]
    [InlineData(StemKind.Drums, StemPartKinds.Drums)]
    [InlineData(StemKind.Bass, StemPartKinds.Bass)]
    [InlineData(StemKind.Other, StemPartKinds.Other)]
    [InlineData(StemKind.Guitar, StemPartKinds.Other)]
    [InlineData(StemKind.Piano, StemPartKinds.Other)]
    public void T_I04_P1の種類をDJ1の4パートに直す(StemKind kind, string expected) =>
        Assert.Equal(expected, StemParts.ToPartKind(kind));

    [Fact]
    public void T_I05_6パートはギターとピアノをその他に足しボーカルから並べる()
    {
        var parts = StemParts.Build([
            (StemKind.Piano, "piano.wav"), (StemKind.Drums, "drums.wav"), (StemKind.Vocals, "vocals.wav"),
            (StemKind.Guitar, "guitar.wav"), (StemKind.Other, "other.wav"), (StemKind.Bass, "bass.wav"),
        ]);
        Assert.Equal(StemPartKinds.All, parts.Select(p => p.Kind));
        Assert.Equal(["other.wav", "guitar.wav", "piano.wav"], parts[3].Files);
    }

    [Fact]
    public void T_I06_無いパートは入れずギターだけでもその他になる()
    {
        var parts = StemParts.Build([(StemKind.Guitar, "g.wav"), (StemKind.Drums, "d.wav")]);
        Assert.Equal([StemPartKinds.Drums, StemPartKinds.Other], parts.Select(p => p.Kind));
        Assert.Empty(StemParts.Build([]));
        Assert.Throws<ArgumentNullException>(() => StemParts.Build(null!));
    }
}
