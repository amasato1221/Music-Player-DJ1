using Dj1.Core.Help;
using MusicSoftware.Core.Help;

namespace Dj1.ViewModels;

/// <summary>
/// 初回の利用上の注意（W-07）の中身。「同意する」で使い始め、「同意しない」で終了する（画面遷移図 2章）。
/// </summary>
public sealed class UsageNoticeViewModel
{
    /// <summary>題名</summary>
    public string Title => Dj1Notices.Title;

    /// <summary>はじめの説明</summary>
    public string Lead => "DJ1 を使う前に、次の注意を読んでください。同意すると使い始められます。";

    /// <summary>注意書き</summary>
    public IReadOnlyList<UsageNotice> Notices => Dj1Notices.All;
}
