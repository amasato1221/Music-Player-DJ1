using System.Globalization;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Library.Models;

namespace Dj1.ViewModels.Library;

/// <summary>
/// 曲一覧の 1 行（F-42: ジャケット・曲名・アーティスト・BPM・キー・長さ・評価・追加日）。
/// </summary>
public sealed class TrackRowViewModel
{
    /// <summary>作成する。</summary>
    /// <param name="track">曲</param>
    /// <param name="artworkPath">ジャケット画像の場所（なければ null）</param>
    /// <param name="timeZone">日付・時刻を出す地域</param>
    /// <param name="playlistIndex">プレイリストの中の位置（プレイリスト以外は null）</param>
    /// <param name="playedAt">再生した日時（履歴以外は null）</param>
    public TrackRowViewModel(LibraryTrack track, string? artworkPath, TimeZoneInfo timeZone, int? playlistIndex = null, DateTimeOffset? playedAt = null)
    {
        Track = track ?? throw new ArgumentNullException(nameof(track));
        ArgumentNullException.ThrowIfNull(timeZone);
        ArtworkPath = artworkPath;
        PlaylistIndex = playlistIndex;
        AddedText = TimeZoneInfo.ConvertTime(track.AddedAt, timeZone).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        PlayedText = playedAt is DateTimeOffset at ? TimeZoneInfo.ConvertTime(at, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;
    }

    /// <summary>曲</summary>
    public LibraryTrack Track { get; }

    /// <summary>曲の ID</summary>
    public string Id => Track.Id;

    /// <summary>曲名</summary>
    public string Title => Track.Title;

    /// <summary>アーティスト</summary>
    public string Artist => Track.Artist;

    /// <summary>アルバム</summary>
    public string Album => Track.Album;

    /// <summary>失敗の印（解析に失敗した曲の BPM・キー）</summary>
    public const string FailedText = "—";

    /// <summary>キーの表記（設定 display.keyNotation）</summary>
    public KeyNotation KeyNotation { get; init; }

    /// <summary>解析に失敗した曲か（BPM・キーがなければ「—」にする）</summary>
    public bool AnalysisFailed { get; init; }

    /// <summary>BPM（小数 1 桁。まだ解析していなければ空、失敗なら「—」）</summary>
    public string BpmText => Track.Bpm is double bpm
        ? bpm.ToString("0.0", CultureInfo.InvariantCulture)
        : AnalysisFailed ? FailedText : string.Empty;

    /// <summary>キー（設定の表記。読めない文字はそのまま。まだ解析していなければ空、失敗なら「—」）</summary>
    public string KeyText => Track.Key is string key
        ? MusicalKey.ParseName(key)?.Format(KeyNotation) ?? key
        : AnalysisFailed ? FailedText : string.Empty;

    /// <summary>長さ（分:秒。不明なら --:--）</summary>
    public string DurationText => FormatDuration(Track.DurationSec);

    /// <summary>評価（★ がいくつか。残りは ·。☆ は字の形によって ★ と見分けにくいため使わない）</summary>
    public string RatingText => new string('★', Track.Rating) + new string('·', 5 - Track.Rating);

    /// <summary>追加日（yyyy/MM/dd）</summary>
    public string AddedText { get; }

    /// <summary>再生した時刻（履歴のとき HH:mm、ほかは空）</summary>
    public string PlayedText { get; }

    /// <summary>曲ファイルが見つからない（灰色で表示する）</summary>
    public bool IsMissing => Track.Missing;

    /// <summary>パートの状態（「あり」「作成中 40%」「予約」、無ければ空。v0.7）</summary>
    public string StemText { get; init; } = string.Empty;

    /// <summary>ジャケット画像の場所（なければ null）</summary>
    public string? ArtworkPath { get; }

    /// <summary>ジャケットがあるか</summary>
    public bool HasArtwork => ArtworkPath is not null;

    /// <summary>プレイリストの中の位置（プレイリスト以外は null）</summary>
    public int? PlaylistIndex { get; }

    /// <summary>読み上げ用の名前</summary>
    public string AccessibleName => Artist.Length > 0 ? $"{Artist} - {Title}" : Title;

    /// <summary>長さを 分:秒 にする（0 以下は --:--）。</summary>
    /// <param name="seconds">秒</param>
    public static string FormatDuration(double seconds)
    {
        if (seconds <= 0)
        {
            return "--:--";
        }

        int total = (int)Math.Round(seconds);
        return $"{total / 60}:{total % 60:00}";
    }
}
