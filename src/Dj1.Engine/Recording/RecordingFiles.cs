using System.Globalization;

namespace Dj1.Engine.Recording;

/// <summary>
/// 録音のファイルの名前・保存先・破棄（W-05「録音の保存」の裏側）。録音中は仮の名前で書き、保存のときに名前と場所を決める。
/// </summary>
public static class RecordingFiles
{
    /// <summary>保存先のフォルダの名前（ミュージックの中）</summary>
    public const string FolderName = "DJ1 録音";

    /// <summary>名前に使えない文字の置き換え</summary>
    public const char Replacement = '_';

    /// <summary>名前の長さの上限（文字）</summary>
    public const int MaxNameLength = 100;

    /// <summary>保存先の既定（ミュージック\DJ1 録音）。</summary>
    /// <param name="musicFolder">ミュージックのフォルダ</param>
    public static string DefaultFolder(string musicFolder) => Path.Combine(musicFolder, FolderName);

    /// <summary>名前の既定（「DJ1 録音 2026-12-21 15-04」）。</summary>
    /// <param name="startedAt">録音を始めた時刻（その PC の時刻）</param>
    public static string DefaultName(DateTime startedAt) =>
        string.Create(CultureInfo.InvariantCulture, $"DJ1 録音 {startedAt:yyyy-MM-dd HH-mm}");

    /// <summary>録音中の仮の名前（「録音中 20261221-150405」）。</summary>
    /// <param name="startedAt">録音を始めた時刻</param>
    public static string TemporaryName(DateTime startedAt) =>
        string.Create(CultureInfo.InvariantCulture, $"録音中 {startedAt:yyyyMMdd-HHmmss}");

    /// <summary>
    /// ファイル名に使える形にする（使えない文字は「_」、前後の空白と末尾の「.」は取る、長すぎれば切る）。空になれば null。
    /// </summary>
    /// <param name="name">入力された名前</param>
    public static string? Sanitize(string? name)
    {
        if (name is null)
        {
            return null;
        }

        var invalid = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var chars = name.Select(c => invalid.Contains(c) || char.IsControl(c) ? Replacement : c).ToArray();
        string clean = new string(chars).Trim().TrimEnd('.').Trim();
        if (clean.Length > MaxNameLength)
        {
            clean = clean[..MaxNameLength].TrimEnd();
        }

        return clean.Length == 0 ? null : clean;
    }

    /// <summary>
    /// 録音のファイルを保存先へ名前を付けて移す。同じ名前のファイル（.wav・.cue・.txt のどれか）があれば「名前 (2)」…と番号を足す。
    /// </summary>
    /// <param name="recording">録音の結果（仮の名前）</param>
    /// <param name="folder">保存先（無ければ作る）</param>
    /// <param name="name">名前（<see cref="Sanitize"/> 済み）</param>
    /// <param name="exists">ファイルがあるか（テストで差し替える。既定は File.Exists）</param>
    /// <returns>移した後の録音の結果</returns>
    public static RecordingResult MoveTo(RecordingResult recording, string folder, string name, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(recording);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        exists ??= File.Exists;
        Directory.CreateDirectory(folder);
        string baseName = UniqueBaseName(folder, name, recording.Files.Count, exists);
        var moved = new List<string>();
        for (int i = 0; i < recording.Files.Count; i++)
        {
            string target = MixWavWriter.FilePath(folder, baseName, i + 1);
            if (!string.Equals(Path.GetFullPath(recording.Files[i]), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Move(recording.Files[i], target);
            }

            moved.Add(target);
        }

        return recording with { Files = moved };
    }

    /// <summary>録音のファイルを消す（無いファイルは飛ばす）。</summary>
    /// <param name="recording">録音の結果</param>
    public static void Discard(RecordingResult recording)
    {
        ArgumentNullException.ThrowIfNull(recording);
        foreach (string file in recording.Files)
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>番号を足さなくても重ならない名前、または「名前 (n)」。</summary>
    internal static string UniqueBaseName(string folder, string name, int fileCount, Func<string, bool> exists)
    {
        for (int n = 1; ; n++)
        {
            string candidate = n == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name} ({n})");
            if (!Taken(folder, candidate, fileCount, exists))
            {
                return candidate;
            }
        }
    }

    private static bool Taken(string folder, string baseName, int fileCount, Func<string, bool> exists)
    {
        if (exists(Path.Combine(folder, baseName + ".cue")) || exists(Path.Combine(folder, baseName + ".txt")))
        {
            return true;
        }

        for (int i = 1; i <= Math.Max(1, fileCount); i++)
        {
            if (exists(MixWavWriter.FilePath(folder, baseName, i)))
            {
                return true;
            }
        }

        return false;
    }
}
