using Dj1.Library.Models;
using Dj1.Library.Query;

namespace Dj1.Library.Tests;

public sealed class LibraryQueryTests
{
    private static LibraryTrack T(string title, string artist = "", string album = "", string genre = "", string? key = null,
        double? bpm = null, double sec = 0, int rating = 0, int day = 1)
        => new()
        {
            Id = title,
            Title = title,
            Artist = artist,
            Album = album,
            Genre = genre,
            Key = key,
            Bpm = bpm,
            DurationSec = sec,
            Rating = rating,
            AddedAt = new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero),
        };

    private static readonly LibraryTrack[] Songs =
    [
        T("Sunrise", artist: "DJ Alpha", album: "First", genre: "House", key: "Am", bpm: 124),
        T("ゆうやけ", artist: "ベータ", album: "Second", genre: "Techno", key: "C", bpm: 130),
        T("Night Drive", artist: "Gee", album: "Ｔｈｉｒｄ", genre: "House"),
    ];

    [Theory]
    [InlineData(null, new[] { "Sunrise", "ゆうやけ", "Night Drive" })]
    [InlineData("  ", new[] { "Sunrise", "ゆうやけ", "Night Drive" })]
    [InlineData("sun", new[] { "Sunrise" })]               // 曲名（大文字・小文字を区別しない）
    [InlineData("gee", new[] { "Night Drive" })]         // アーティスト
    [InlineData("second", new[] { "ゆうやけ" })]            // アルバム
    [InlineData("house", new[] { "Sunrise", "Night Drive" })] // ジャンル
    [InlineData("am", new[] { "Sunrise" })]                // キー
    [InlineData("ユウヤケ", new[] { "ゆうやけ" })]          // ひらがな・カタカナを区別しない
    [InlineData("third", new[] { "Night Drive" })]         // 全角・半角を区別しない
    [InlineData("house　night", new[] { "Night Drive" })] // 全角の空白で区切ってすべてを含む
    [InlineData("house techno", new string[0])]
    public void 検索(string? text, string[] expected)
    {
        Assert.Equal(expected, LibraryQuery.Search(Songs, text).Select(t => t.Title));
    }

    [Theory]
    [InlineData(TrackSortField.Title, false, new[] { "a", "b", "c" })]
    [InlineData(TrackSortField.Title, true, new[] { "c", "b", "a" })]
    [InlineData(TrackSortField.Artist, false, new[] { "c", "a", "b" })]
    [InlineData(TrackSortField.Album, false, new[] { "b", "c", "a" })]
    [InlineData(TrackSortField.Duration, false, new[] { "b", "a", "c" })]
    [InlineData(TrackSortField.Rating, true, new[] { "c", "a", "b" })]
    [InlineData(TrackSortField.AddedAt, false, new[] { "c", "b", "a" })]
    [InlineData(TrackSortField.Bpm, false, new[] { "b", "a", "c" })]   // 空は最後
    [InlineData(TrackSortField.Bpm, true, new[] { "a", "b", "c" })]    // 大きい順でも空は最後
    [InlineData(TrackSortField.Key, false, new[] { "c", "a", "b" })]
    [InlineData(TrackSortField.Key, true, new[] { "a", "c", "b" })]
    public void 並べ替え(TrackSortField field, bool desc, string[] expected)
    {
        LibraryTrack[] list =
        [
            T("a", artist: "y", album: "z", key: "Cm", bpm: 128, sec: 200, rating: 3, day: 3),
            T("b", artist: "z", album: "x", key: null, bpm: 120, sec: 100, rating: 1, day: 2),
            T("c", artist: "x", album: "y", key: "Am", bpm: null, sec: 300, rating: 5, day: 1),
        ];

        Assert.Equal(expected, LibraryQuery.Sort(list, field, desc).Select(t => t.Title));
    }

    [Fact]
    public void 同じ値は曲名順_空どうしも曲名順()
    {
        LibraryTrack[] list = [T("b", bpm: 120), T("a", bpm: 120), T("d"), T("c")];
        Assert.Equal(["a", "b", "c", "d"], LibraryQuery.Sort(list, TrackSortField.Bpm, false).Select(t => t.Title));
        LibraryTrack[] keys = [T("b"), T("a")];
        Assert.Equal(["a", "b"], LibraryQuery.Sort(keys, TrackSortField.Key, true).Select(t => t.Title));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => LibraryQuery.Search(null!, ""));
        Assert.Throws<ArgumentNullException>(() => LibraryQuery.Sort(null!, TrackSortField.Title, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => LibraryQuery.Sort([T("a"), T("b")], (TrackSortField)99, false));
    }
}
