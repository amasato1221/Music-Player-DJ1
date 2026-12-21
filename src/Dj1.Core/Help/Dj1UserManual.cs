using MusicSoftware.Core.Help;

namespace Dj1.Core.Help;

/// <summary>
/// アプリに同梱した説明書（PDF）を開く（「ヘルプ → 説明書（PDF）」、v1.0、詳細設計書 9.3）。
/// 説明書はリリースのときに tools/Dj1.ManualBuilder が作り、アプリのフォルダの Manual/UserManual.pdf に入れる（Windows 版・Mac 版で別の中身）。
/// 決まりは P1 の <see cref="UserManual"/> と同じで、ない・開けないときの案内だけ DJ1 のリリースのページにする。
/// </summary>
public static class Dj1UserManual
{
    /// <summary>最新の説明書を取れる場所（リリースの資産に添付している）</summary>
    public const string ReleasesUrl = "https://github.com/amasato1221/Music-Player-DJ1/releases/latest";

    /// <summary>窓の題名</summary>
    public const string Title = UserManual.Title;

    /// <summary>PDF がないときの案内</summary>
    public const string NotFoundMessage =
        "説明書（PDF）が見つかりませんでした。\n最新の説明書は、リリースのページの「Assets」からダウンロードできます。\n" + ReleasesUrl;

    /// <summary>アプリのフォルダの中の PDF の場所（P1 と同じ Manual/UserManual.pdf）。</summary>
    /// <param name="appDirectory">アプリのフォルダ</param>
    public static string PathIn(string appDirectory) => UserManual.PathIn(appDirectory);

    /// <summary>
    /// 説明書を開く。PDF がなければ <see cref="UserManualOpenResult.NotFound"/>、開く処理が例外を出したら <see cref="UserManualOpenResult.Failed"/>。
    /// どちらの場合も <paramref name="showMessage"/> で案内を出す。
    /// </summary>
    /// <param name="appDirectory">アプリのフォルダ（AppContext.BaseDirectory）</param>
    /// <param name="exists">ファイルがあるか</param>
    /// <param name="open">PDF を既定のアプリで開く</param>
    /// <param name="showMessage">案内を出す（題名, 本文）</param>
    public static UserManualOpenResult Open(string appDirectory, Func<string, bool> exists, Action<string> open, Action<string, string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(showMessage);
        string path = PathIn(appDirectory);
        if (!exists(path))
        {
            showMessage(Title, NotFoundMessage);
            return UserManualOpenResult.NotFound;
        }

        try
        {
            open(path);
            return UserManualOpenResult.Opened;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            showMessage(Title, UserManual.FailedMessage(path));
            return UserManualOpenResult.Failed;
        }
    }
}
