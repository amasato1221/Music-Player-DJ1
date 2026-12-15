using System.Globalization;
using System.Text;

namespace Dj1.Library.Playlists;

/// <summary>M3U / M3U8 の 1 曲分。</summary>
/// <param name="Path">曲ファイルの絶対パス</param>
/// <param name="Title">#EXTINF に書かれた表示名（なければ null）</param>
/// <param name="DurationSec">#EXTINF に書かれた長さ（秒。なければ -1）</param>
public sealed record M3uEntry(string Path, string? Title, int DurationSec = -1);

/// <summary>
/// M3U / M3U8 を読む（P1 のプレイヤーが保存する形と同じ読み方、L-01）。文字コードは UTF-8。
/// 相対パスはプレイリストのあるフォルダから、file:// は場所に直し、http などのネット上の場所は読み飛ばす。
/// </summary>
public static class M3uReader
{
    private const string ExtInf = "#EXTINF:";

    /// <summary>中身を読む。</summary>
    /// <param name="text">ファイルの中身</param>
    /// <param name="playlistDirectory">プレイリストのあるフォルダ（相対パスの基準）</param>
    public static IReadOnlyList<M3uEntry> Parse(string text, string playlistDirectory)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(playlistDirectory);
        var result = new List<M3uEntry>();
        string? pendingTitle = null;
        int pendingDuration = -1;

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith(ExtInf, StringComparison.OrdinalIgnoreCase))
            {
                (pendingDuration, pendingTitle) = ParseExtInf(line[ExtInf.Length..]);
                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            string? path = ResolvePath(line, playlistDirectory);
            if (path is not null)
            {
                result.Add(new M3uEntry(path, pendingTitle, pendingDuration));
            }

            pendingTitle = null;
            pendingDuration = -1;
        }

        return result;
    }

    /// <summary>ファイルを読む（UTF-8。先頭の BOM はあってもなくてもよい）。</summary>
    /// <param name="path">プレイリストの場所</param>
    public static IReadOnlyList<M3uEntry> ReadFile(string path)
    {
        string full = System.IO.Path.GetFullPath(path);
        return Parse(File.ReadAllText(full, Encoding.UTF8), System.IO.Path.GetDirectoryName(full)!);   // 絶対パスなので必ずフォルダがある
    }

    private static (int Duration, string? Title) ParseExtInf(string body)
    {
        int comma = body.IndexOf(',');
        string secondsText = comma >= 0 ? body[..comma] : body;
        int seconds = int.TryParse(secondsText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : -1;
        string? title = comma >= 0 ? body[(comma + 1)..].Trim() : null;
        return (seconds, string.IsNullOrEmpty(title) ? null : title);
    }

    private static string? ResolvePath(string line, string directory)
    {
        if (line.Contains("://", StringComparison.Ordinal))
        {
            return Uri.TryCreate(line, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.LocalPath : null;
        }

        return System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(line) ? line : System.IO.Path.Combine(directory, line));
    }
}

/// <summary>
/// M3U8 を書く（L-05: UTF-8・絶対パス。P1 のプレイヤーでそのまま開ける形）。改行は CRLF。
/// </summary>
public static class M3uWriter
{
    /// <summary>中身を作る。</summary>
    /// <param name="entries">曲（長さが 0 以下なら -1 と書く）</param>
    public static string Serialize(IEnumerable<M3uEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sb = new StringBuilder("#EXTM3U\r\n");
        foreach (M3uEntry e in entries)
        {
            int seconds = e.DurationSec > 0 ? e.DurationSec : -1;
            string title = e.Title ?? System.IO.Path.GetFileNameWithoutExtension(e.Path);
            sb.Append("#EXTINF:").Append(seconds.ToString(CultureInfo.InvariantCulture)).Append(',').Append(title).Append("\r\n");
            sb.Append(System.IO.Path.GetFullPath(e.Path)).Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>ファイルに書く（UTF-8、BOM なし。一時ファイルに書いてから置き換える）。</summary>
    /// <param name="path">保存先</param>
    /// <param name="entries">曲</param>
    public static void WriteFile(string path, IEnumerable<M3uEntry> entries)
    {
        string text = Serialize(entries);
        string temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, path, overwrite: true);
    }
}
