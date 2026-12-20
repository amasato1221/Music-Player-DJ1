using Avalonia.Controls;
using Dj1.ViewModels.P1;

namespace Dj1.App.Views;

/// <summary>P1 から取り込み（W-03）。</summary>
public sealed partial class P1ImportWindow : Window
{
    /// <summary>作成する。</summary>
    public P1ImportWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }

    /// <summary>窓を出し、閉じるまで待つ。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    public static Task ShowAsync(Window owner, P1ImportViewModel viewModel) =>
        new P1ImportWindow { DataContext = viewModel }.ShowDialog(owner);
}
