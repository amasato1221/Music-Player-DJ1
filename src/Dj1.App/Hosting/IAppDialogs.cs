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

    /// <summary>「P1 から取り込み」の窓（W-03）を出す。閉じたら終わる。</summary>
    Task ShowP1ImportAsync(Dj1.ViewModels.P1.P1ImportViewModel viewModel);

    /// <summary>パート分離の準備の窓（W-06、AI モデルの取得）を出す。取得できたら true。</summary>
    Task<bool> ShowStemModelAsync(Dj1.ViewModels.P1.StemModelViewModel viewModel);

    /// <summary>録音の保存の窓（W-05）を出す。閉じたら終わる（×で閉じたら今の名前で保存される）。</summary>
    Task ShowRecordingSaveAsync(Dj1.ViewModels.Recording.RecordingSaveViewModel viewModel);

    /// <summary>キー割り当ての窓（W-10）を出す。OK なら true（編集した割り当ては <c>viewModel.Bindings</c>）。</summary>
    Task<bool> ShowKeyBindingsAsync(MusicSoftware.Core.ViewModels.ShortcutSettingsViewModel viewModel);
}
