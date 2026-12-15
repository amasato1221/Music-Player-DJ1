using MusicSoftware.Core.Platform;

namespace Dj1.Core.Platform;

/// <summary>
/// DJ1 のデータの保存場所（基本設計書 10章）。P1 の AppPaths と同じ決まりで、フォルダ名だけ DJ1 用にする。
/// </summary>
public sealed class Dj1Paths
{
    /// <summary>データを置くフォルダ名</summary>
    public const string DataFolderName = "Music-Player-DJ1";

    /// <summary>ミックス録音を置くフォルダ名（ミュージックの下）</summary>
    public const string RecordingFolderName = "DJ1 録音";

    /// <summary>設定ファイルの名前</summary>
    public const string SettingsFileName = "settings.json";

    private Dj1Paths(string roamingData, string localData, string logs, string recordings)
    {
        RoamingData = roamingData;
        LocalData = localData;
        Logs = logs;
        Recordings = recordings;
    }

    /// <summary>今動いている OS の保存場所</summary>
    public static Dj1Paths Current { get; } = Create(OsInfo.Current, Environment.GetFolderPath);

    /// <summary>設定など（Windows は %APPDATA%\Music-Player-DJ1）</summary>
    public string RoamingData { get; }

    /// <summary>ライブラリ・解析結果・パートなど（Windows は %LOCALAPPDATA%\Music-Player-DJ1）</summary>
    public string LocalData { get; }

    /// <summary>ログ</summary>
    public string Logs { get; }

    /// <summary>ミックス録音（Windows は ミュージック\DJ1 録音）</summary>
    public string Recordings { get; }

    /// <summary>設定ファイル</summary>
    public string SettingsFile => Path.Combine(RoamingData, SettingsFileName);

    /// <summary>解析結果（波形）</summary>
    public string Analysis => Path.Combine(LocalData, "analysis");

    /// <summary>パート（ステム）</summary>
    public string Stems => Path.Combine(LocalData, "stems");

    /// <summary>ライブラリ（JSON、2026-12-15 本人決定）</summary>
    public string Library => Path.Combine(LocalData, "library");

    /// <summary>
    /// 保存場所を決める。
    /// </summary>
    /// <param name="os">OS の種類</param>
    /// <param name="getFolder">OS の特別なフォルダの場所を返す関数（通常は Environment.GetFolderPath）</param>
    public static Dj1Paths Create(OsKind os, Func<Environment.SpecialFolder, string> getFolder)
    {
        ArgumentNullException.ThrowIfNull(getFolder);
        if (os == OsKind.MacOS)
        {
            // Mac は P1 と同じく Application Support の下にまとめる（基本設計書 10章）
            string home = getFolder(Environment.SpecialFolder.UserProfile);
            string support = Path.Combine(home, "Library", "Application Support", DataFolderName);
            return new Dj1Paths(
                support,
                support,
                Path.Combine(home, "Library", "Logs", DataFolderName),
                Path.Combine(home, "Music", RecordingFolderName));
        }

        string local = Path.Combine(getFolder(Environment.SpecialFolder.LocalApplicationData), DataFolderName);
        return new Dj1Paths(
            Path.Combine(getFolder(Environment.SpecialFolder.ApplicationData), DataFolderName),
            local,
            Path.Combine(local, "logs"),
            Path.Combine(getFolder(Environment.SpecialFolder.MyMusic), RecordingFolderName));
    }
}
