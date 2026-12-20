using Dj1.Core.Logging;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class FolderScannerTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();
    private readonly FakeTagReader _tags = new();
    private readonly TrackRepository _tracks;
    private readonly FolderScanner _scanner;

    public FolderScannerTests()
    {
        var store = new LibraryStore(Path.Combine(_dir.Path, "library"), _log);
        _tracks = new TrackRepository(store, new FakeTime());
        _scanner = new FolderScanner(_tracks, _tags, _log);
    }

    public void Dispose() => _dir.Dispose();

    private string Song(string name, string title, double sec = 200, params string[] folders)
    {
        string path = _dir.Touch([.. folders.Length == 0 ? ["music"] : folders, name]);
        _tags.Tags[path] = new TrackTags(title, "A", "", "", sec);
        return path;
    }

    [Fact]
    public void 対応する形式だけを下のフォルダまで取り込み保存は1回()
    {
        Song("a.mp3", "曲A");
        Song("b.FLAC", "曲B", folders: ["music", "sub"]);
        foreach (string ext in new[] { ".wav", ".aif", ".aiff", ".m4a", ".aac", ".ogg" })
        {
            Song("c" + ext, "曲" + ext);
        }

        _dir.Touch("music", "cover.jpg");
        _dir.Touch("music", "readme.txt");
        int changed = 0;
        _tracks.Changed += (_, _) => changed++;

        ScanResult r = _scanner.Scan([Path.Combine(_dir.Path, "music")]);

        Assert.Equal(8, r.Added);
        Assert.Equal(8, _tracks.All.Count);
        Assert.Equal(1, changed);
        Assert.All(_tracks.All, t => Assert.Equal(TrackSources.Local, t.Source));
        Assert.False(r.Cancelled);
        Assert.Contains(_log.Infos, m => m.StartsWith(Dj1Log.Tag, StringComparison.Ordinal) && m.Contains("追加 8"));
    }

    [Fact]
    public void もう一度調べても同じ曲は増えずタグも読み直さない()
    {
        Song("a.mp3", "曲A");
        string folder = Path.Combine(_dir.Path, "music");
        _scanner.Scan([folder]);
        _tags.Reads.Clear();

        ScanResult r = _scanner.Scan([folder, folder.ToUpperInvariant()]);

        Assert.Equal(0, r.Added);
        Assert.Empty(_tags.Reads);
        Assert.Single(_tracks.All);
    }

    [Fact]
    public void タグを読めなければファイル名で入れる()
    {
        string path = _dir.Touch("music", "名前だけ.wav");

        _scanner.Scan([Path.GetDirectoryName(path)!]);

        LibraryTrack t = Assert.Single(_tracks.All);
        Assert.Equal("名前だけ", t.Title);
        Assert.Equal(0, t.DurationSec);
    }

    [Fact]
    public void 消えた曲は消さずに印を付け_戻れば印を外す()
    {
        string path = Song("a.mp3", "曲A");
        string folder = Path.GetDirectoryName(path)!;
        _scanner.Scan([folder]);
        File.Move(path, path + ".away");

        ScanResult gone = _scanner.Scan([folder]);
        Assert.Equal(1, gone.NewlyMissing);
        Assert.True(Assert.Single(_tracks.All).Missing);

        // もう一度調べても「今回見つからなくなった」には数えない
        Assert.Equal(0, _scanner.Scan([folder]).NewlyMissing);

        File.Move(path + ".away", path);
        ScanResult back = _scanner.Scan([folder]);
        Assert.Equal(1, back.Restored);
        Assert.False(_tracks.All[0].Missing);
    }

    [Fact]
    public void 場所が変わった曲は曲名と長さで探し直す()
    {
        string old = Song("a.mp3", "曲A", 200.0);
        _scanner.Scan([Path.Combine(_dir.Path, "music")]);
        string id = _tracks.All[0].Id;
        File.Delete(old);
        string moved = Song("a-renamed.mp3", "曲A", 200.3, "music", "moved");

        ScanResult r = _scanner.Scan([Path.Combine(_dir.Path, "music")]);

        Assert.Equal(1, r.Relocated);
        Assert.Equal(0, r.NewlyMissing);
        Assert.Equal(0, r.Added);
        LibraryTrack t = Assert.Single(_tracks.All);
        Assert.Equal(id, t.Id);
        Assert.Equal(Path.GetFullPath(moved), t.Path);
        Assert.False(t.Missing);
    }

    [Fact]
    public void 長さが違えば別の曲として入れる()
    {
        string old = Song("a.mp3", "曲A", 200.0);
        _scanner.Scan([Path.Combine(_dir.Path, "music")]);
        File.Delete(old);
        Song("b.mp3", "曲A", 201.0);

        ScanResult r = _scanner.Scan([Path.Combine(_dir.Path, "music")]);

        Assert.Equal((0, 1, 1), (r.Relocated, r.Added, r.NewlyMissing));
        Assert.Equal(2, _tracks.All.Count);
    }

    [Fact]
    public void 見つからないフォルダは結果に入れて続ける()
    {
        Song("a.mp3", "曲A");
        string none = Path.Combine(_dir.Path, "なし");

        ScanResult r = _scanner.Scan([none, Path.Combine(_dir.Path, "music")]);

        Assert.Equal([none], r.MissingFolders);
        Assert.Equal(1, r.Added);
    }

    [Fact]
    public void 止めればそこまでで終わる()
    {
        Song("a.mp3", "曲A");
        Song("b.mp3", "曲B", folders: ["music2"]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        ScanResult r = _scanner.Scan([Path.Combine(_dir.Path, "music"), Path.Combine(_dir.Path, "music2")], cts.Token);

        Assert.True(r.Cancelled);
        Assert.Equal(0, r.Added);
        Assert.Contains(_log.Infos, m => m.Contains("途中で中止"));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new FolderScanner(null!, _tags, _log));
        Assert.Throws<ArgumentNullException>(() => new FolderScanner(_tracks, null!, _log));
        Assert.Throws<ArgumentNullException>(() => new FolderScanner(_tracks, _tags, null!));
        Assert.Throws<ArgumentNullException>(() => _scanner.Scan(null!));
        _ = new FolderScanner(_tracks, _tags, new TaggedLogger(_log));
    }

    [Theory]
    [InlineData("a.WAV", true)]
    [InlineData("a.mp3", true)]
    [InlineData("a.txt", false)]
    [InlineData("a", false)]
    public void 形式の判定(string name, bool expected)
    {
        Assert.Equal(expected, SupportedAudioFormats.IsSupported(name));
    }
}

/// <summary>P1 の書き出し先フォルダの取り込み（P1連携_テスト仕様書 3.2、L-02）。</summary>
public sealed class FolderScannerP1Tests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();
    private readonly FakeTagReader _tags = new();
    private readonly TrackRepository _tracks;
    private readonly FolderScanner _scanner;

    public FolderScannerP1Tests()
    {
        var store = new LibraryStore(Path.Combine(_dir.Path, "library"), _log);
        _tracks = new TrackRepository(store, new FakeTime());
        _scanner = new FolderScanner(_tracks, _tags, _log);
    }

    public void Dispose() => _dir.Dispose();

    private string Song(string folder, string name)
    {
        string path = _dir.Touch(folder, name);
        _tags.Tags[path] = new TrackTags(name, "A", "", "", 100 + name.Length);
        return path;
    }

    [Fact]
    public void T_L07_P1のフォルダの曲はP1から_普通のフォルダの曲はローカル()
    {
        string p1 = Song("p1out", "mix.wav");
        string local = Song("music", "a.mp3");
        var result = _scanner.Scan([Path.Combine(_dir.Path, "music")], [Path.Combine(_dir.Path, "p1out")]);
        Assert.Equal(2, result.Added);
        Assert.Equal(TrackSources.P1, _tracks.FindByPath(p1)!.Source);
        Assert.Equal(TrackSources.Local, _tracks.FindByPath(local)!.Source);
    }

    [Fact]
    public void T_L08_同じフォルダが両方にあればP1として1回だけ調べる()
    {
        string p1 = Song("both", "mix.wav");
        string folder = Path.Combine(_dir.Path, "both");
        var result = _scanner.Scan([folder, folder], [folder, folder]);
        Assert.Equal(1, result.Added);
        Assert.Equal(TrackSources.P1, _tracks.FindByPath(p1)!.Source);
        Assert.Single(_tags.Reads);
    }

    [Fact]
    public void T_L09_P1のフォルダが無ければ見つからないフォルダに数え_nullは例外()
    {
        string missing = Path.Combine(_dir.Path, "none");
        var result = _scanner.Scan([], [missing]);
        Assert.Equal([missing], result.MissingFolders);
        Assert.Throws<ArgumentNullException>(() => _scanner.Scan(null!, []));
        Assert.Throws<ArgumentNullException>(() => _scanner.Scan([], null!));
    }
}
