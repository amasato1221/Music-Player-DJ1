using System.Globalization;
using System.Text;

namespace Dj1.Engine.Recording;

/// <summary>
/// 録音の曲目リストを書く（詳細設計書 3.6・6.3、L-04）。WAV と同じ名前の <c>.cue</c>（CUE シート）と <c>.txt</c>（「00:00 アーティスト - 曲名」）。
/// 文字コードは UTF-8（BOM 付き。メモ帳・CUE を読むソフトで文字化けしにくいため）。
/// 録音が複数のファイルに分かれたときは、CUE は曲が始まったファイルの中の時刻、.txt は録音全体の時刻で書く。
/// </summary>
public static class MixTracklistWriter
{
    /// <summary>CUE の 1 秒のフレーム数</summary>
    public const int CueFramesPerSecond = 75;

    private static readonly Encoding Utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    /// <summary>
    /// 曲目リストを 2 つ書く（同じ名前があれば上書きする）。
    /// </summary>
    /// <param name="recording">録音の結果（ファイルが 1 つ以上）</param>
    /// <param name="title">録音の名前（CUE の TITLE）</param>
    /// <param name="entries">曲目</param>
    /// <returns>書いた .cue と .txt の場所</returns>
    public static (string CuePath, string TextPath) Write(RecordingResult recording, string title, IReadOnlyList<TracklistEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(recording);
        ArgumentNullException.ThrowIfNull(entries);
        if (recording.Files.Count == 0)
        {
            throw new ArgumentException("録音のファイルがありません。", nameof(recording));
        }

        string first = recording.Files[0];
        string cuePath = Path.ChangeExtension(first, ".cue");
        string textPath = Path.ChangeExtension(first, ".txt");
        File.WriteAllText(cuePath, BuildCue(recording, title, entries), Utf8Bom);
        File.WriteAllText(textPath, BuildText(entries), Utf8Bom);
        return (cuePath, textPath);
    }

    /// <summary>CUE シートの中身。</summary>
    public static string BuildCue(RecordingResult recording, string title, IReadOnlyList<TracklistEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(recording);
        ArgumentNullException.ThrowIfNull(entries);
        var text = new StringBuilder();
        text.Append("PERFORMER \"DJ1\"\r\n");
        text.Append(CultureInfo.InvariantCulture, $"TITLE \"{Quote(title)}\"\r\n");
        int currentFile = -1;
        for (int n = 0; n < entries.Count; n++)
        {
            var entry = entries[n];
            (int file, TimeSpan offset) = Locate(recording.FileDurations, entry.Start);
            if (file != currentFile)
            {
                // 曲が無いファイルは CUE に載せない（そのファイルの途中から鳴っている曲は前のファイルの行のまま）
                currentFile = file;
                text.Append(CultureInfo.InvariantCulture, $"FILE \"{Quote(Path.GetFileName(recording.Files[file]))}\" WAVE\r\n");
            }

            text.Append(CultureInfo.InvariantCulture, $"  TRACK {n + 1:00} AUDIO\r\n");
            text.Append(CultureInfo.InvariantCulture, $"    TITLE \"{Quote(entry.Title)}\"\r\n");
            if (entry.Artist.Length > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $"    PERFORMER \"{Quote(entry.Artist)}\"\r\n");
            }

            text.Append(CultureInfo.InvariantCulture, $"    INDEX 01 {CueTime(offset)}\r\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// 文字の曲目の中身（1 行 1 曲、改行は CRLF）。どれかが 1 時間を超えたら全行を「時:分:秒」、そうでなければ「分:秒」で書く。
    /// アーティストが不明なら曲名だけ。
    /// </summary>
    public static string BuildText(IReadOnlyList<TracklistEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        bool hours = entries.Any(e => e.Start >= TimeSpan.FromHours(1));
        var text = new StringBuilder();
        foreach (var entry in entries)
        {
            string time = hours
                ? string.Create(CultureInfo.InvariantCulture, $"{(int)entry.Start.TotalHours}:{entry.Start.Minutes:00}:{entry.Start.Seconds:00}")
                : string.Create(CultureInfo.InvariantCulture, $"{entry.Start.Minutes:00}:{entry.Start.Seconds:00}");
            string name = entry.Artist.Length > 0 ? $"{entry.Artist} - {entry.Title}" : entry.Title;
            text.Append(time).Append(' ').Append(OneLine(name)).Append("\r\n");
        }

        return text.ToString();
    }

    /// <summary>CUE の時刻「分:秒:フレーム」（分は 100 を超えてもそのまま）。</summary>
    internal static string CueTime(TimeSpan time)
    {
        long frames = (long)Math.Floor(Math.Max(0d, time.TotalSeconds) * CueFramesPerSecond);
        long seconds = frames / CueFramesPerSecond;
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60:00}:{seconds % 60:00}:{frames % CueFramesPerSecond:00}");
    }

    /// <summary>録音全体の時刻が、何番目のファイルのどの位置か（最後のファイルを超えたら最後のファイル）。</summary>
    internal static (int File, TimeSpan Offset) Locate(IReadOnlyList<TimeSpan> durations, TimeSpan start)
    {
        TimeSpan offset = start;
        for (int i = 0; i < durations.Count - 1; i++)
        {
            if (offset < durations[i])
            {
                return (i, offset);
            }

            offset -= durations[i];
        }

        return (Math.Max(0, durations.Count - 1), offset);
    }

    private static string Quote(string value) => OneLine(value).Replace('"', '\'');

    private static string OneLine(string value) => value.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
