namespace Dj1.Library.Models;

/// <summary>
/// 曲の情報のうち、利用者が手直しできる項目（F-47。曲の情報の画面と元に戻すで使う）。
/// 場所・長さ・追加日・見つからない印などは含めない（取り込みが決める）。
/// </summary>
/// <param name="Title">曲名</param>
/// <param name="Artist">アーティスト</param>
/// <param name="Album">アルバム</param>
/// <param name="Genre">ジャンル</param>
/// <param name="Rating">評価（0〜5）</param>
/// <param name="Bpm">BPM（不明なら null）</param>
/// <param name="FirstBeatSec">最初の拍の位置（秒。手直ししていなければ null）</param>
/// <param name="Key">キー（例 "Am"。不明なら null）</param>
/// <param name="BeatGridEdited">BPM と拍の位置を手直しした</param>
/// <param name="KeyEdited">キーを手直しした</param>
public sealed record TrackInfo(
    string Title,
    string Artist,
    string Album,
    string Genre,
    int Rating,
    double? Bpm,
    double? FirstBeatSec,
    string? Key,
    bool BeatGridEdited,
    bool KeyEdited)
{
    /// <summary>手直しで打ち込める BPM の下限</summary>
    public const double MinBpm = 30;

    /// <summary>手直しで打ち込める BPM の上限</summary>
    public const double MaxBpm = 300;

    /// <summary>曲から作る。</summary>
    /// <param name="track">曲</param>
    public static TrackInfo From(LibraryTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return new TrackInfo(
            track.Title,
            track.Artist,
            track.Album,
            track.Genre,
            track.Rating,
            track.Bpm,
            track.FirstBeatSec,
            track.Key,
            track.BeatGridEdited,
            track.KeyEdited);
    }

    /// <summary>手直しで使える BPM か（<see cref="MinBpm"/>〜<see cref="MaxBpm"/>）。</summary>
    /// <param name="bpm">BPM</param>
    public static bool IsValidBpm(double bpm) => bpm >= MinBpm && bpm <= MaxBpm;
}
