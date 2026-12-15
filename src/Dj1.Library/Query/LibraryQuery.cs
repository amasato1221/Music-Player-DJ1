using System.Globalization;
using Dj1.Library.Models;

namespace Dj1.Library.Query;

/// <summary>曲一覧の並べ替えの列（F-42）。</summary>
public enum TrackSortField
{
    /// <summary>曲名</summary>
    Title,

    /// <summary>アーティスト</summary>
    Artist,

    /// <summary>アルバム</summary>
    Album,

    /// <summary>BPM</summary>
    Bpm,

    /// <summary>キー</summary>
    Key,

    /// <summary>長さ</summary>
    Duration,

    /// <summary>評価</summary>
    Rating,

    /// <summary>追加日</summary>
    AddedAt,
}

/// <summary>
/// 曲一覧の検索と並べ替え（F-42）。
/// </summary>
public static class LibraryQuery
{
    // 大文字・小文字、全角・半角、ひらがな・カタカナを区別しない
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    /// <summary>
    /// 検索する。空白（全角も）で区切った語がすべて、曲名・アーティスト・アルバム・ジャンル・キーのどれかに含まれる曲を返す。
    /// 検索語が空ならすべて。
    /// </summary>
    /// <param name="tracks">曲</param>
    /// <param name="text">検索語</param>
    public static IReadOnlyList<LibraryTrack> Search(IEnumerable<LibraryTrack> tracks, string? text)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        string[] words = (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return [.. tracks.Where(t => words.All(w => Matches(t, w)))];
    }

    /// <summary>
    /// 並べ替える。BPM・キーが空の曲は向きによらず最後。同じ値どうしは曲名順。
    /// </summary>
    /// <param name="tracks">曲</param>
    /// <param name="field">列</param>
    /// <param name="descending">大きい順か</param>
    public static IReadOnlyList<LibraryTrack> Sort(IEnumerable<LibraryTrack> tracks, TrackSortField field, bool descending)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        if (!Enum.IsDefined(field))
        {
            throw new ArgumentOutOfRangeException(nameof(field), field, "並べ替えの列が正しくありません");
        }

        int sign = descending ? -1 : 1;
        var list = tracks.ToList();
        list.Sort((a, b) =>
        {
            int c = field switch
            {
                TrackSortField.Bpm => CompareNullable(a.Bpm, b.Bpm, sign),
                TrackSortField.Key => CompareNullable(a.Key, b.Key, sign),
                _ => sign * CompareValue(a, b, field),
            };
            return c != 0 ? c : CompareText(a.Title, b.Title);
        });
        return list;
    }

    private static bool Matches(LibraryTrack t, string word)
        => Contains(t.Title, word) || Contains(t.Artist, word) || Contains(t.Album, word) || Contains(t.Genre, word) || Contains(t.Key, word);

    private static bool Contains(string? value, string word) => value is not null && Compare.IndexOf(value, word, Loose) >= 0;

    private static int CompareText(string a, string b) => Compare.Compare(a, b, Loose);

    private static int CompareValue(LibraryTrack a, LibraryTrack b, TrackSortField field) => field switch
    {
        TrackSortField.Title => CompareText(a.Title, b.Title),
        TrackSortField.Artist => CompareText(a.Artist, b.Artist),
        TrackSortField.Album => CompareText(a.Album, b.Album),
        TrackSortField.Duration => a.DurationSec.CompareTo(b.DurationSec),
        TrackSortField.Rating => a.Rating.CompareTo(b.Rating),
        _ => a.AddedAt.CompareTo(b.AddedAt),   // TrackSortField.AddedAt（列は Sort の入口で確かめ済み）
    };

    private static int CompareNullable(double? a, double? b, int sign) => (a, b) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => sign * a.Value.CompareTo(b.Value),
    };

    private static int CompareNullable(string? a, string? b, int sign) => (a, b) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => sign * CompareText(a, b),
    };
}
