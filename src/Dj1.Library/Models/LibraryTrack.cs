namespace Dj1.Library.Models;

/// <summary>
/// ライブラリの曲（tracks.json の 1 件。詳細設計書 5.1 の TRACK）。
/// </summary>
public sealed class LibraryTrack
{
    /// <summary>曲の ID（GUID の文字列）</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>曲ファイルの場所（絶対パス）</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>曲名（タグがなければファイル名）</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>アーティスト</summary>
    public string Artist { get; set; } = string.Empty;

    /// <summary>アルバム</summary>
    public string Album { get; set; } = string.Empty;

    /// <summary>ジャンル</summary>
    public string Genre { get; set; } = string.Empty;

    /// <summary>長さ（秒。読めなければ 0）</summary>
    public double DurationSec { get; set; }

    /// <summary>評価（0〜5）</summary>
    public int Rating { get; set; }

    /// <summary>どこから入った曲か（local = フォルダの取り込み、p1 = P1 から）</summary>
    public string Source { get; set; } = TrackSources.Local;

    /// <summary>ライブラリに入れた日時</summary>
    public DateTimeOffset AddedAt { get; set; }

    /// <summary>BPM（解析の結果、または手直しした値。まだなら null）</summary>
    public double? Bpm { get; set; }

    /// <summary>キー（解析の結果、または手直しした値。例 "Am"。まだなら null）</summary>
    public string? Key { get; set; }

    /// <summary>最初の拍の位置（秒。拍の線を手直ししたときだけ入る。解析の結果は解析側の保存にある）</summary>
    public double? FirstBeatSec { get; set; }

    /// <summary>BPM と拍の位置を手直しした（解析の結果で上書きしない。F-47）</summary>
    public bool BeatGridEdited { get; set; }

    /// <summary>キーを手直しした（解析の結果で上書きしない。F-47）</summary>
    public bool KeyEdited { get; set; }

    /// <summary>ジャケット画像のファイル名（library/artwork の中。なければ null）</summary>
    public string? ArtworkFile { get; set; }

    /// <summary>曲ファイルが見つからない（灰色で表示する）</summary>
    public bool Missing { get; set; }

    /// <summary>写しを作る（元に戻す用。中身はすべて値なので浅い写しでよい）。</summary>
    public LibraryTrack Copy() => (LibraryTrack)MemberwiseClone();
}

/// <summary>曲の入り口の値。</summary>
public static class TrackSources
{
    /// <summary>フォルダの取り込み・プレイリストの読み込み</summary>
    public const string Local = "local";

    /// <summary>P1 から</summary>
    public const string P1 = "p1";
}
