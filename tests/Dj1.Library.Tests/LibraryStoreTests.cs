using Dj1.Core.Logging;
using Dj1.Library.Models;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class LibraryStoreTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();

    public void Dispose() => _dir.Dispose();

    private LibraryStore NewStore() => new(_dir.Path, _log);

    private string FilePath(string name) => Path.Combine(_dir.Path, name);

    [Fact]
    public void ファイルがなければ空()
    {
        Assert.Empty(NewStore().Load<LibraryTrack>(LibraryStore.TracksFile));
        Assert.Empty(_log.Warns);
    }

    [Fact]
    public void 保存して読み直すと同じ中身で日本語はそのまま書く()
    {
        var store = NewStore();
        Assert.True(store.Save(LibraryStore.TracksFile, [new LibraryTrack { Id = "a", Title = "夜明けの曲", Bpm = 128.5 }]));

        var loaded = NewStore().Load<LibraryTrack>(LibraryStore.TracksFile);
        Assert.Equal("夜明けの曲", Assert.Single(loaded).Title);
        Assert.Equal(128.5, loaded[0].Bpm);
        string text = File.ReadAllText(FilePath(LibraryStore.TracksFile));
        Assert.Contains("夜明けの曲", text);
        Assert.Contains("\"version\": 1", text);
        Assert.False(File.Exists(FilePath(LibraryStore.TracksFile) + ".tmp"));
    }

    [Theory]
    [InlineData("{ これは壊れている")]
    [InlineData("null")]
    public void 壊れていればbrokenに移して空で始め保存はできる(string content)
    {
        File.WriteAllText(FilePath(LibraryStore.TracksFile), content);
        var store = NewStore();

        Assert.Empty(store.Load<LibraryTrack>(LibraryStore.TracksFile));
        Assert.Equal(content, File.ReadAllText(FilePath(LibraryStore.TracksFile) + ".broken"));
        Assert.Contains(_log.Warns, m => m.StartsWith(Dj1Log.Tag, StringComparison.Ordinal) && m.Contains(".broken"));
        Assert.True(store.Save(LibraryStore.TracksFile, new List<LibraryTrack>()));
    }

    [Fact]
    public void 壊れたファイルを移せなければ保存を止める()
    {
        File.WriteAllText(FilePath(LibraryStore.TracksFile), "{ 壊れている");
        Directory.CreateDirectory(FilePath(LibraryStore.TracksFile) + ".broken");
        File.WriteAllText(Path.Combine(FilePath(LibraryStore.TracksFile) + ".broken", "x"), "x");
        var store = NewStore();

        Assert.Empty(store.Load<LibraryTrack>(LibraryStore.TracksFile));
        Assert.Single(_log.Errors);
        Assert.False(store.Save(LibraryStore.TracksFile, new List<LibraryTrack>()));
        Assert.Equal("{ 壊れている", File.ReadAllText(FilePath(LibraryStore.TracksFile)));
    }

    [Fact]
    public void 項目がnullなら空()
    {
        File.WriteAllText(FilePath(LibraryStore.TracksFile), "{\"version\":1,\"items\":null}");
        Assert.Empty(NewStore().Load<LibraryTrack>(LibraryStore.TracksFile));
        Assert.False(File.Exists(FilePath(LibraryStore.TracksFile) + ".v1.bak"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    public void 版が違えば控えを作り中身は使う(int version, bool newer)
    {
        File.WriteAllText(FilePath(LibraryStore.TracksFile), $"{{\"version\":{version},\"items\":[{{\"id\":\"a\"}}]}}");

        var loaded = NewStore().Load<LibraryTrack>(LibraryStore.TracksFile);

        Assert.Equal("a", Assert.Single(loaded).Id);
        Assert.True(File.Exists(FilePath(LibraryStore.TracksFile) + $".v{version}.bak"));
        Assert.Equal(newer, _log.Warns.Count == 1);
        Assert.Equal(!newer, _log.Infos.Count == 1);
    }

    [Fact]
    public void 控えを作れなくても読み込む()
    {
        File.WriteAllText(FilePath(LibraryStore.TracksFile), "{\"version\":0,\"items\":[{\"id\":\"a\"}]}");
        Directory.CreateDirectory(FilePath(LibraryStore.TracksFile) + ".v0.bak");

        Assert.Single(NewStore().Load<LibraryTrack>(LibraryStore.TracksFile));
        Assert.Single(_log.Warns);
    }

    [Fact]
    public void 読めなければ空で保存を止める()
    {
        string path = FilePath(LibraryStore.TracksFile);
        File.WriteAllText(path, "{\"version\":1,\"items\":[]}");
        var store = NewStore();
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Empty(store.Load<LibraryTrack>(LibraryStore.TracksFile));
        }

        Assert.Single(_log.Errors);
        Assert.False(store.Save(LibraryStore.TracksFile, new List<LibraryTrack>()));
        Assert.Single(_log.Warns);
        // ほかのファイルは保存できる
        Assert.True(store.Save(LibraryStore.PlaylistsFile, new List<Playlist>()));
    }

    [Fact]
    public void 保存できなければfalseでログに残す()
    {
        string notFolder = _dir.Touch("file-not-folder");
        var store = new LibraryStore(Path.Combine(notFolder, "library"), _log);

        Assert.False(store.Save(LibraryStore.TracksFile, new List<LibraryTrack>()));
        Assert.Single(_log.Errors);
    }

    [Theory]
    [InlineData("image/png", ".png")]
    [InlineData("IMAGE/PNG", ".png")]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData(null, ".jpg")]
    public void ジャケットは種類に合う拡張子で保存する(string? mime, string ext)
    {
        var store = NewStore();
        string? name = store.SaveArtwork("t1", [1, 2, 3], mime);

        Assert.Equal("t1" + ext, name);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(store.ArtworkPath(name)!));
    }

    [Fact]
    public void ジャケットを保存できなければnull()
    {
        var store = NewStore();
        File.WriteAllText(store.ArtworkFolder, "フォルダではない");

        Assert.Null(store.SaveArtwork("t1", [1], "image/png"));
        Assert.Single(_log.Warns);
    }

    [Fact]
    public void ジャケットの場所と削除()
    {
        var store = NewStore();
        Assert.Null(store.ArtworkPath(null));
        store.DeleteArtwork(null);

        string name = store.SaveArtwork("t1", [1], null)!;
        store.DeleteArtwork(name);
        Assert.False(File.Exists(store.ArtworkPath(name)));

        // 消せないもの（フォルダ）でも例外にしない
        Directory.CreateDirectory(Path.Combine(store.ArtworkFolder, "dir.jpg"));
        store.DeleteArtwork("dir.jpg");
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentException>(() => new LibraryStore(" ", _log));
        Assert.Throws<ArgumentNullException>(() => new LibraryStore(_dir.Path, null!));
        var store = NewStore();
        Assert.Throws<ArgumentNullException>(() => store.Save<LibraryTrack>(LibraryStore.TracksFile, null!));
        Assert.Throws<ArgumentException>(() => store.SaveArtwork("", [1], null));
        Assert.Throws<ArgumentNullException>(() => store.SaveArtwork("a", null!, null));
    }

    [Fact]
    public void ログに印を付ける_既に印付きのログはそのまま使う()
    {
        var tagged = new TaggedLogger(_log);
        File.WriteAllText(FilePath(LibraryStore.TracksFile), "{ 壊れている");
        new LibraryStore(_dir.Path, tagged).Load<LibraryTrack>(LibraryStore.TracksFile);

        Assert.StartsWith(Dj1Log.Tag, Assert.Single(_log.Warns), StringComparison.Ordinal);
        Assert.False(Assert.Single(_log.Warns).StartsWith(Dj1Log.Tag + Dj1Log.Tag, StringComparison.Ordinal));
    }
}
