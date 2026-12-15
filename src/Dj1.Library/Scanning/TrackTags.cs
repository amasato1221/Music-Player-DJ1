namespace Dj1.Library.Scanning;

/// <summary>曲ファイルから読んだタグ。</summary>
/// <param name="Title">曲名（タグがなければファイル名）</param>
/// <param name="Artist">アーティスト</param>
/// <param name="Album">アルバム</param>
/// <param name="Genre">ジャンル</param>
/// <param name="DurationSec">長さ（秒）</param>
/// <param name="Artwork">ジャケット画像（なければ null）</param>
/// <param name="ArtworkMimeType">ジャケット画像の種類（例 image/jpeg）</param>
public sealed record TrackTags(
    string Title,
    string Artist,
    string Album,
    string Genre,
    double DurationSec,
    byte[]? Artwork = null,
    string? ArtworkMimeType = null)
{
    /// <summary>タグを読めなかったときの値（曲名はファイル名、長さは 0）。</summary>
    /// <param name="path">曲ファイルの場所</param>
    public static TrackTags FromFileName(string path)
        => new(Path.GetFileNameWithoutExtension(path), string.Empty, string.Empty, string.Empty, 0);
}

/// <summary>曲ファイルのタグを読む部品（テストで差し替える）。</summary>
public interface ITagReader
{
    /// <summary>タグを読む。読めなければ null。</summary>
    /// <param name="path">曲ファイルの場所</param>
    TrackTags? Read(string path);
}
