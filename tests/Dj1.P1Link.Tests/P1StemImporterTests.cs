using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Tests;
using Dj1.P1Link.Import;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Tests;

/// <summary>P1 のパート分離の結果の取り込み（L-03、P1連携_テスト仕様書 3.7、T-S01〜S16）。</summary>
public sealed class P1StemImporterTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeTagReader _tags = new();
    private readonly MusicLibrary _lib;
    private readonly StemResultCatalog _catalog;
    private readonly Dictionary<string, double?> _lengths = new(StringComparer.OrdinalIgnoreCase);
    private readonly P1StemImporter _importer;
    private readonly string _saveFolder;

    public P1StemImporterTests()
    {
        _lib = new MusicLibrary(Path.Combine(_dir.Path, "lib"), new RecordingLogger(), _tags, new FakeTime());
        _catalog = new StemResultCatalog(P1Deps.Create(Path.Combine(_dir.Path, "models")));
        _importer = new P1StemImporter(_lib, _catalog, p => _lengths.TryGetValue(p, out double? v) ? v : null, time: new FakeTime());
        _saveFolder = Path.Combine(_dir.Path, "p1stems");
    }

    public void Dispose() => _dir.Dispose();

    /// <summary>元の曲（ファイル）を作る</summary>
    private string Song(string name, double sec = 10)
    {
        string path = _dir.Touch("music", name);
        _tags.Tags[path] = new TrackTags(name, "A", "", "", sec);
        _lengths[path] = sec;
        return path;
    }

    /// <summary>P1 の結果のフォルダを作る（source が null なら記録なし）</summary>
    private string Result(string name, string? source, double sec = 10, params StemKind[] kinds)
    {
        string folder = Path.Combine(_saveFolder, name);
        Directory.CreateDirectory(folder);
        foreach (StemKind kind in kinds.Length == 0 ? StemKinds.All : kinds)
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

    private LibraryTrack AddToLibrary(string path) => _lib.Tracks.Add(path, _tags.Read(path)!, TrackSources.Local);

    [Fact]
    public void T_S01_パートのファイルが無いフォルダはnull()
    {
        Directory.CreateDirectory(Path.Combine(_saveFolder, "empty"));
        Assert.Null(_importer.Inspect(Path.Combine(_saveFolder, "empty")));
    }

    [Fact]
    public void T_S02_記録の曲がライブラリにあればその曲を元にする()
    {
        string song = Song("a.mp3");
        var track = AddToLibrary(song);
        var c = _importer.Inspect(Result("a", song))!;
        Assert.Same(track, c.Track);
        Assert.Equal(song, c.SourcePath);
        Assert.True(c.HasKnownSource);
        Assert.Equal("a", c.SongName);
        Assert.Equal(StemPartKinds.All, c.Parts.Select(p => p.Kind));
    }

    [Fact]
    public void T_S03_記録の曲がライブラリに無くファイルがあれば元の曲は分かる()
    {
        string song = Song("b.mp3");
        var c = _importer.Inspect(Result("b", song))!;
        Assert.Null(c.Track);
        Assert.Equal(song, c.SourcePath);
        Assert.True(c.HasKnownSource);
    }

    [Fact]
    public void T_S04_記録の曲のファイルが無ければ元の曲は分からない()
    {
        var c = _importer.Inspect(Result("c", Path.Combine(_dir.Path, "gone.mp3")))!;
        Assert.Null(c.SourcePath);
        Assert.False(c.HasKnownSource);
    }

    [Fact]
    public void T_S05_記録が無ければ元の曲は分からずフォルダ名が曲名()
    {
        var c = _importer.Inspect(Result("記録なし", null))!;
        Assert.Null(c.SourcePath);
        Assert.Null(c.Track);
        Assert.Equal("記録なし", c.SongName);
    }

    [Fact]
    public void T_S06_一覧は保存先の結果を新しい順に返し保存先が無ければ空()
    {
        Assert.Empty(_importer.List(_saveFolder));
        Result("x", null);
        Result("y", Song("y.mp3"));
        Assert.Equal(2, _importer.List(_saveFolder).Count);
    }

    [Fact]
    public void T_S07_曲を指定して取り込むとP1の組になり既存の組は置き換える()
    {
        var track = AddToLibrary(Song("d.mp3"));
        _lib.Stems.Set(new StemSet { TrackId = track.Id, Parts = [new StemPart { Kind = "drums", Files = ["old"] }] });
        var c = _importer.Inspect(Result("d", null))!;
        var r = _importer.Import(c, track.Id);
        Assert.Equal(StemImportStatus.Imported, r.Status);
        Assert.Same(track, r.Track);
        Assert.Null(r.ProblemFile);
        StemSet set = _lib.Stems.Get(track.Id)!;
        Assert.Same(r.Set, set);
        Assert.Equal(StemCreators.P1, set.CreatedBy);
        Assert.Equal(c.Folder, set.Folder);
        Assert.Equal(4, set.Parts.Count);
        Assert.Equal(new FakeTime().GetLocalNow(), set.CreatedAt);
    }

    [Fact]
    public void T_S08_指定した曲がライブラリに無ければ見つからない()
    {
        var c = _importer.Inspect(Result("e", null))!;
        var r = _importer.Import(c, "nothing");
        Assert.Equal(StemImportStatus.TrackNotFound, r.Status);
        Assert.Null(r.Track);
        Assert.Null(r.Set);
    }

    [Fact]
    public void T_S09_曲を指定せず元の曲も分からなければ見つからない()
    {
        var c = _importer.Inspect(Result("f", null))!;
        Assert.Equal(StemImportStatus.TrackNotFound, _importer.Import(c).Status);
    }

    [Fact]
    public void T_S10_元の曲がライブラリに無くファイルがあればP1からの曲として加える()
    {
        string song = Song("g.mp3");
        var c = _importer.Inspect(Result("g", song))!;
        var r = _importer.Import(c);
        Assert.Equal(StemImportStatus.Imported, r.Status);
        Assert.Equal(TrackSources.P1, r.Track!.Source);
        Assert.Same(r.Track, _lib.Tracks.FindByPath(song));
    }

    [Fact]
    public void T_S11_一覧の後にライブラリへ入った元の曲はそれを使う()
    {
        string song = Song("h.mp3");
        var c = _importer.Inspect(Result("h", song))!;
        var track = AddToLibrary(song);
        var r = _importer.Import(c);
        Assert.Same(track, r.Track);
        Assert.Single(_lib.Tracks.All);
    }

    [Fact]
    public void T_S12_元の曲のファイルが消えた_対応しない形式なら見つからない()
    {
        string song = Song("i.mp3");
        var c = _importer.Inspect(Result("i", song))!;
        File.Delete(song);
        Assert.Equal(StemImportStatus.TrackNotFound, _importer.Import(c).Status);

        string text = _dir.Touch("music", "j.txt");
        var c2 = _importer.Inspect(Result("j", text))!;
        Assert.Equal(StemImportStatus.TrackNotFound, _importer.Import(c2).Status);
        Assert.Empty(_lib.Tracks.All);
    }

    [Theory]
    [InlineData(10.1, StemImportStatus.Imported)]
    [InlineData(9.9, StemImportStatus.Imported)]
    [InlineData(10.11, StemImportStatus.LengthMismatch)]
    [InlineData(9.89, StemImportStatus.LengthMismatch)]
    public void T_S13_長さは元の曲と0点1秒以内だけ受け付ける(double stemSec, StemImportStatus expected)
    {
        var track = AddToLibrary(Song("k.mp3", 10));
        string folder = Result("k", null, 10);
        string vocals = Path.Combine(folder, "vocals.wav");
        _lengths[vocals] = stemSec;
        var r = _importer.Import(_importer.Inspect(folder)!, track.Id);
        Assert.Equal(expected, r.Status);
        Assert.Equal(expected == StemImportStatus.Imported ? null : vocals, r.ProblemFile);
        Assert.Equal(expected == StemImportStatus.Imported, _lib.Stems.Has(track.Id));
    }

    [Fact]
    public void T_S14_曲の長さが不明なら曲ファイルから読み_読めなければ読めない()
    {
        string song = _dir.Touch("music", "l.mp3");
        var track = _lib.Tracks.Add(song, new TrackTags("l", "", "", "", 0), TrackSources.Local);
        string folder = Result("l", null, 7);
        _lengths[song] = 7;
        Assert.Equal(StemImportStatus.Imported, _importer.Import(_importer.Inspect(folder)!, track.Id).Status);

        _lengths.Remove(song);
        var r = _importer.Import(_importer.Inspect(folder)!, track.Id);
        Assert.Equal(StemImportStatus.Unreadable, r.Status);
        Assert.Equal(song, r.ProblemFile);
    }

    [Fact]
    public void T_S15_パートの長さが読めなければ読めない()
    {
        var track = AddToLibrary(Song("m.mp3"));
        string folder = Result("m", null, 10, StemKind.Drums);
        string drums = Path.Combine(folder, "drums.wav");
        _lengths.Remove(drums);
        var r = _importer.Import(_importer.Inspect(folder)!, track.Id);
        Assert.Equal(StemImportStatus.Unreadable, r.Status);
        Assert.Equal(drums, r.ProblemFile);
    }

    [Fact]
    public void T_S16_6パートの結果はその他に3つのファイル_引数の誤りは例外()
    {
        var track = AddToLibrary(Song("n.mp3"));
        string folder = Result("n", null, 10, StemKinds.Six.ToArray());
        var r = _importer.Import(_importer.Inspect(folder)!, track.Id);
        Assert.Equal(3, r.Set!.Find(StemPartKinds.Other)!.Files.Count);

        Assert.Throws<ArgumentNullException>(() => new P1StemImporter(null!, _catalog, _ => 1));
        Assert.Throws<ArgumentNullException>(() => new P1StemImporter(_lib, null!, _ => 1));
        Assert.Throws<ArgumentNullException>(() => new P1StemImporter(_lib, _catalog, null!));
        Assert.ThrowsAny<ArgumentException>(() => _importer.List(" "));
        Assert.ThrowsAny<ArgumentException>(() => _importer.Inspect(""));
        Assert.Throws<ArgumentNullException>(() => _importer.Import(null!));
        _ = new P1StemImporter(_lib, _catalog, _ => 1);   // 既定のファイル確認・時刻
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void T_S17_記録の曲の場所が空なら記録なしと同じ(string value)
    {
        string folder = Result("空の記録", null);
        File.WriteAllText(Path.Combine(folder, StemResultCatalog.RecordFileName), $$"""{ "version": 1, "sourcePath": {{value}} }""");
        var c = _importer.Inspect(folder)!;
        Assert.Null(c.SourcePath);
        Assert.Equal("空の記録", c.SongName);
    }

    [Fact]
    public void T_S18_タグが読めない元の曲はファイル名を曲名にして加える_ファイルの有無を差し替えられる()
    {
        string song = _dir.Touch("music", "タグなし.wav");
        _lengths[song] = 10;
        var importer = new P1StemImporter(_lib, _catalog, p => _lengths.TryGetValue(p, out double? v) ? v : 10, p => File.Exists(p));
        var r = importer.Import(importer.Inspect(Result("o", song))!);
        Assert.Equal(StemImportStatus.Imported, r.Status);
        Assert.Equal("タグなし", r.Track!.Title);
    }
}
