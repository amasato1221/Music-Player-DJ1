using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;

namespace Dj1.P1Link.Locating;

/// <summary>P1 の場所を調べた結果（詳細設計書 6.1）。</summary>
/// <param name="IsInstalled">P1 の設定ファイルがある（P1 を使ったことがある）</param>
/// <param name="SettingsFile">P1 の設定ファイル</param>
/// <param name="ModelFolder">P1 がパート分離の AI モデルを置くフォルダ</param>
/// <param name="StemSaveFolder">P1 のパート分離の結果の保存先（P1 の設定の値。空なら P1 の既定のフォルダ）</param>
public sealed record P1Environment(bool IsInstalled, string SettingsFile, string ModelFolder, string StemSaveFolder);

/// <summary>
/// P1 の保存場所を探す（詳細設計書 6.1）。P1 の <see cref="AppPaths"/> で P1 の保存場所を求め、設定ファイルがあれば「P1 あり」とする。
/// P1 の設定は読むだけで書かない（P1 は変更しない）。
/// </summary>
public sealed class P1Locator
{
    /// <summary>P1 の設定ファイルの名前</summary>
    public const string SettingsFileName = "settings.json";

    /// <summary>P1 のパート分離の設定の区画（P1 の StemSeparationViewModel.SettingsSection と同じ）</summary>
    public const string StemSettingsSection = "player.stems";

    /// <summary>P1 のパート分離の結果の既定のフォルダ名（P1 のミュージックの下。P1 の PlayerModeViewFactory と同じ）</summary>
    public const string DefaultStemFolderName = "パート分離";

    private readonly AppPaths _paths;
    private readonly Func<string, bool> _fileExists;

    /// <summary>作成する。</summary>
    /// <param name="paths">P1 の保存場所（通常は AppPaths.Current）</param>
    /// <param name="fileExists">ファイルがあるか（null なら File.Exists）</param>
    public P1Locator(AppPaths paths, Func<string, bool>? fileExists = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _fileExists = fileExists ?? File.Exists;
    }

    /// <summary>調べる（呼ぶたびに設定ファイルを読み直す）。</summary>
    public P1Environment Locate()
    {
        string settingsFile = Path.Combine(_paths.RoamingData, SettingsFileName);
        string modelFolder = Path.Combine(_paths.LocalData, "models");
        string defaultStems = Path.Combine(_paths.Music, DefaultStemFolderName);
        if (!_fileExists(settingsFile))
        {
            return new P1Environment(false, settingsFile, modelFolder, defaultStems);
        }

        var store = new JsonSettingsStore(settingsFile);
        string saved = store.Load<StemSeparationSettings>(StemSettingsSection).SaveFolder?.Trim() ?? string.Empty;
        return new P1Environment(true, settingsFile, modelFolder, saved.Length > 0 ? saved : defaultStems);
    }

    /// <summary>
    /// パート分離の AI モデルを置くフォルダを決める。P1 が 4 パートのモデルを取得済みなら P1 のフォルダを使い（二重に取らない、詳細設計書 4.4）、
    /// なければ DJ1 のフォルダを使う。
    /// </summary>
    /// <param name="p1">P1 の場所</param>
    /// <param name="dj1ModelFolder">DJ1 のモデルのフォルダ</param>
    public string ChooseModelFolder(P1Environment p1, string dj1ModelFolder)
    {
        ArgumentNullException.ThrowIfNull(p1);
        ArgumentException.ThrowIfNullOrWhiteSpace(dj1ModelFolder);
        return _fileExists(Path.Combine(p1.ModelFolder, StemModelInfo.FileName)) ? p1.ModelFolder : dj1ModelFolder;
    }
}
