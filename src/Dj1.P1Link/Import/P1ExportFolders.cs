using Dj1.Core.Settings;

namespace Dj1.P1Link.Import;

/// <summary>P1 の書き出し先フォルダを登録した結果。</summary>
public enum P1FolderAddResult
{
    /// <summary>「P1 から」のフォルダとして加えた</summary>
    Added,

    /// <summary>普通の登録フォルダだったものを「P1 から」に変えた</summary>
    Converted,

    /// <summary>もう「P1 から」として登録してある</summary>
    AlreadyRegistered,
}

/// <summary>
/// P1 のシーケンサーで書き出した曲のフォルダを「P1 から」としてライブラリの登録フォルダに加える（L-02）。
/// 登録したフォルダは起動時と再読み込みで調べ、新しい曲は「P1 から」の曲になる（FolderScanner）。
/// </summary>
public static class P1ExportFolders
{
    /// <summary>加える（前後の空白は取る。普通の登録フォルダにあれば、そちらからは外して「P1 から」にする）。</summary>
    /// <param name="settings">ライブラリの設定（書き換える）</param>
    /// <param name="folder">フォルダ</param>
    public static P1FolderAddResult Add(LibrarySettings settings, string folder)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string text = folder.Trim();
        if (settings.P1Folders.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            return P1FolderAddResult.AlreadyRegistered;
        }

        int removed = settings.Folders.RemoveAll(f => string.Equals(f, text, StringComparison.OrdinalIgnoreCase));
        settings.P1Folders.Add(text);
        return removed > 0 ? P1FolderAddResult.Converted : P1FolderAddResult.Added;
    }

    /// <summary>外す（曲はライブラリに残る）。外したら true。</summary>
    /// <param name="settings">ライブラリの設定（書き換える）</param>
    /// <param name="folder">フォルダ</param>
    public static bool Remove(LibrarySettings settings, string folder)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string text = folder.Trim();
        return settings.P1Folders.RemoveAll(f => string.Equals(f, text, StringComparison.OrdinalIgnoreCase)) > 0;
    }
}
