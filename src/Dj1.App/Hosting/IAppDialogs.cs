using Dj1.ViewModels;

namespace Dj1.App.Hosting;

/// <summary>
/// アプリが出す小さな画面（設定・利用上の注意・確認・ヘルプ）。本物は Avalonia の画面、テストでは偽物に差し替える。
/// </summary>
public interface IAppDialogs
{
    /// <summary>設定画面を出す。保存なら true。</summary>
    Task<bool> ShowSettingsAsync(SettingsViewModel viewModel);

    /// <summary>初回の利用上の注意を出す。「同意する」なら true。</summary>
    Task<bool> ShowUsageNoticeAsync(UsageNoticeViewModel viewModel);

    /// <summary>はい／いいえで聞く。「はい」なら true。</summary>
    Task<bool> AskAsync(string title, string message);

    /// <summary>お知らせを出して閉じるまで待つ。</summary>
    Task InformAsync(string title, string message);

    /// <summary>ヘルプ（バージョン情報・利用上の注意）を出して閉じるまで待つ。</summary>
    Task ShowHelpAsync(HelpViewModel viewModel);
}
