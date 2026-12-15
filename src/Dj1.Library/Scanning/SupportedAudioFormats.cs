namespace Dj1.Library.Scanning;

/// <summary>ライブラリに取り込む曲の形式（F-41: WAV・AIFF・FLAC・MP3・AAC/M4A・OGG）。</summary>
public static class SupportedAudioFormats
{
    /// <summary>拡張子（小文字、点つき）</summary>
    public static IReadOnlySet<string> Extensions { get; } =
        new HashSet<string>([".wav", ".aif", ".aiff", ".flac", ".mp3", ".m4a", ".aac", ".ogg"], StringComparer.OrdinalIgnoreCase);

    /// <summary>取り込む形式か（大文字・小文字は区別しない）。</summary>
    /// <param name="path">ファイルの場所</param>
    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path));
}
