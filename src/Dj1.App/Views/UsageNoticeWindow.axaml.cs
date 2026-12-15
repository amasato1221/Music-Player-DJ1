using Avalonia.Controls;
using Dj1.ViewModels;

namespace Dj1.App.Views;

/// <summary>初回の利用上の注意（W-07）。「同意する」なら true、「同意しない」・× なら false で閉じる。</summary>
public sealed partial class UsageNoticeWindow : Window
{
    /// <summary>作成する。</summary>
    public UsageNoticeWindow()
    {
        InitializeComponent();
        AgreeButton.Click += (_, _) => Close(true);
        DeclineButton.Click += (_, _) => Close(false);
    }

    /// <summary>利用上の注意を出し、閉じるまで待つ。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    /// <returns>「同意する」なら true</returns>
    public static async Task<bool> ShowAsync(Window owner, UsageNoticeViewModel viewModel) =>
        await new UsageNoticeWindow { DataContext = viewModel }.ShowDialog<bool?>(owner) == true;
}
