using Avalonia.Controls;
using Dj1.ViewModels;

namespace Dj1.App.Views;

/// <summary>ヘルプ（W-09 バージョン情報・利用上の注意）。</summary>
public sealed partial class HelpWindow : Window
{
    /// <summary>作成する。</summary>
    public HelpWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();

        // キー割り当ては、ヘルプを閉じてから開く（2 つの窓を重ねない。Click はボタンのコマンドより先に届く）
        KeyBindingsButton.Click += (_, _) => Close();
    }

    /// <summary>ヘルプを出し、閉じるまで待つ。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    public static Task ShowAsync(Window owner, HelpViewModel viewModel) =>
        new HelpWindow { DataContext = viewModel }.ShowDialog(owner);
}
