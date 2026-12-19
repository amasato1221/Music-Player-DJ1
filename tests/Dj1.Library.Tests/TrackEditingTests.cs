using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

/// <summary>曲の情報の手直し（曲情報と元に戻す_テスト仕様書 3.1・3.2）。</summary>
public sealed class TrackEditingTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly LibraryStore _store;

    public TrackEditingTests()
    {
        _store = new LibraryStore(Path.Combine(_dir.Path, "library"), new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    private TrackRepository NewRepo() => new(_store, new FakeTime());

    private LibraryTrack AddTrack(TrackRepository repo, string file = "曲.mp3")
        => repo.Add(_dir.Touch("music", file), new TrackTags("曲A", "人", "盤", "House", 200, null, null), TrackSources.Local);

    private static TrackInfo Info(
        string title = "新しい曲名",
        double? bpm = 128,
        double? first = 0.25,
        string? key = "Am",
        bool gridEdited = true,
        bool keyEdited = true,
        int rating = 4)
        => new(title, " アーティスト ", " アルバム ", " ジャンル ", rating, bpm, first, key, gridEdited, keyEdited);

    // E-01 TrackInfo.From は手直しできる項目をすべて写す
    [Fact]
    public void 曲から手直しできる項目を作る()
    {
        var t = new LibraryTrack
        {
            Title = "T", Artist = "A", Album = "B", Genre = "G", Rating = 3,
            Bpm = 120, FirstBeatSec = 0.1, Key = "C", BeatGridEdited = true, KeyEdited = true,
        };

        Assert.Equal(new TrackInfo("T", "A", "B", "G", 3, 120, 0.1, "C", true, true), TrackInfo.From(t));
        Assert.Throws<ArgumentNullException>(() => TrackInfo.From(null!));
    }

    // E-02 BPM の範囲（境界値）
    [Theory]
    [InlineData(29.99, false)]
    [InlineData(30, true)]
    [InlineData(300, true)]
    [InlineData(300.01, false)]
    [InlineData(double.NaN, false)]
    public void 手直しで使えるBPMの範囲(double bpm, bool valid) => Assert.Equal(valid, TrackInfo.IsValidBpm(bpm));

    // E-03 書き換えると保存され、文字は前後の空白を除き、BPM は小数 2 桁
    [Fact]
    public void 手直しを書き込むと保存され読み直せる()
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        Assert.True(repo.SetInfo(t.Id, Info(title: "  新しい曲名 ", bpm: 127.456)));

        Assert.Equal(1, changed);
        TrackInfo again = new TrackRepository(_store, new FakeTime()).GetInfo(t.Id)!;
        Assert.Equal(new TrackInfo("新しい曲名", "アーティスト", "アルバム", "ジャンル", 4, 127.46, 0.25, "Am", true, true), again);
    }

    // E-04 曲がなければ false・null。値が null なら例外
    [Fact]
    public void 曲がないときは書き換えない()
    {
        var repo = NewRepo();
        Assert.Null(repo.GetInfo("なし"));
        Assert.False(repo.SetInfo("なし", Info()));
        Assert.Throws<ArgumentNullException>(() => repo.SetInfo("なし", null!));
    }

    // E-05 判定: 曲名が空白だけ → ファイル名（拡張子なし）
    [Theory]
    [InlineData("", "曲")]
    [InlineData("   ", "曲")]
    [InlineData("X", "X")]
    public void 曲名が空ならファイル名にする(string title, string expected)
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        repo.SetInfo(t.Id, Info(title: title));
        Assert.Equal(expected, t.Title);
    }

    // E-06 null の文字は空にする、評価は 0〜5 に収める（境界値）
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    public void 評価は範囲に収め文字のnullは空にする(int rating, int expected)
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        repo.SetInfo(t.Id, new TrackInfo("T", null!, null!, null!, rating, null, null, null, false, false));
        Assert.Equal(expected, t.Rating);
        Assert.Equal(string.Empty, t.Artist);
        Assert.Equal(string.Empty, t.Album);
        Assert.Equal(string.Empty, t.Genre);
    }

    // E-07 複数条件: 手直し(真/偽) × BPM(範囲内/範囲外/null) × 最初の拍(0 以上/null/負/無限)
    [Theory]
    [InlineData(true, 128.0, 0.5, true, 0.5)]           // 手直し・範囲内・0 以上 → 書く
    [InlineData(true, 128.0, null, true, 0.0)]          // 最初の拍が null → 0
    [InlineData(true, 128.0, 0.0, true, 0.0)]           // 境界 0
    [InlineData(true, 29.0, 0.5, false, null)]          // BPM が範囲外 → 例外
    [InlineData(true, null, 0.5, false, null)]          // BPM が null → 例外
    [InlineData(true, 128.0, -0.001, false, null)]      // 最初の拍が負 → 例外
    [InlineData(true, 128.0, double.PositiveInfinity, false, null)] // 無限 → 例外
    [InlineData(true, 128.0, double.NaN, false, null)]  // 数でない → 例外
    [InlineData(false, 29.0, 0.5, true, null)]          // 手直しでなければ BPM はそのまま、最初の拍は持たない
    [InlineData(false, null, null, true, null)]
    public void BPMと拍の手直しの条件(bool edited, double? bpm, double? first, bool ok, double? expectedFirst)
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        TrackInfo info = Info(bpm: bpm, first: first, gridEdited: edited);
        if (!ok)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => repo.SetInfo(t.Id, info));
            Assert.Equal("曲A", t.Title);   // 例外のときは何も変えない
            return;
        }

        Assert.True(repo.SetInfo(t.Id, info));
        Assert.Equal(bpm, t.Bpm);
        Assert.Equal(expectedFirst, t.FirstBeatSec);
        Assert.Equal(edited, t.BeatGridEdited);
    }

    // E-08 判定: キーが空白なら null、手直しの印はそのまま
    [Theory]
    [InlineData(null, true, null)]
    [InlineData(" ", false, null)]
    [InlineData(" F#m ", true, "F#m")]
    public void キーの書き込み(string? key, bool edited, string? expected)
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        repo.SetInfo(t.Id, Info(key: key, keyEdited: edited));
        Assert.Equal(expected, t.Key);
        Assert.Equal(edited, t.KeyEdited);
    }

    // E-09 複数条件: 解析の結果は手直しした項目を上書きしない（BPM の手直し × キーの手直し）
    [Theory]
    [InlineData(false, false, 140.0, "C")]
    [InlineData(true, false, 128.0, "C")]
    [InlineData(false, true, 140.0, "Am")]
    [InlineData(true, true, 128.0, "Am")]
    public void 解析の結果は手直しを上書きしない(bool gridEdited, bool keyEdited, double bpm, string key)
    {
        var repo = NewRepo();
        LibraryTrack t = AddTrack(repo);
        repo.SetInfo(t.Id, Info(bpm: 128, key: "Am", gridEdited: gridEdited, keyEdited: keyEdited));

        Assert.True(repo.SetAnalysis(t.Id, 140, "C"));

        Assert.Equal(bpm, t.Bpm);
        Assert.Equal(key, t.Key);
    }

    // E-10 外した曲を同じ位置に戻す。同じ ID・同じ場所があれば戻さない。範囲外の位置は最後
    [Fact]
    public void 外した曲を元の位置に戻す()
    {
        var repo = NewRepo();
        LibraryTrack a = AddTrack(repo, "a.mp3");
        LibraryTrack b = AddTrack(repo, "b.mp3");
        LibraryTrack c = AddTrack(repo, "c.mp3");
        Assert.Equal(1, repo.IndexOf(b.Id));
        Assert.Equal(-1, repo.IndexOf("なし"));
        LibraryTrack saved = b.Copy();
        Assert.NotSame(b, saved);
        Assert.Equal(b.Path, saved.Path);

        Assert.True(repo.Remove(b.Id));
        Assert.True(repo.Restore(saved, 1));
        Assert.Equal([a.Id, b.Id, c.Id], repo.All.Select(t => t.Id));
        Assert.False(repo.Restore(saved, 0));                             // 同じ ID がある
        Assert.False(repo.Restore(new LibraryTrack { Id = "x", Path = a.Path.ToUpperInvariant() }, 0)); // 同じ場所がある

        repo.Remove(a.Id);
        Assert.True(repo.Restore(a, 99));                                  // 範囲外 → 最後
        Assert.True(repo.Restore(new LibraryTrack { Id = "y", Path = _dir.File("y.mp3") }, -1)); // 負 → 最後
        Assert.Equal([b.Id, c.Id, a.Id, "y"], new TrackRepository(_store, new FakeTime()).All.Select(t => t.Id));
        Assert.Throws<ArgumentNullException>(() => repo.Restore(null!, 0));
    }
}
