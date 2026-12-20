using Avalonia.Controls;
using Dj1.ViewModels.P1;

namespace Dj1.App.Views;

/// <summary>パート分離の準備（W-06、AI モデルの取得）。</summary>
public sealed partial class StemModelWindow : Window
{
    /// <summary>作成する。</summary>
    public StemModelWindow()
    {
        InitializeComponent();
    }

    /// <summary>窓を出し、閉じるまで待つ。取得できたら true。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    public static Task<bool> ShowAsync(Window owner, StemModelViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var window = new StemModelWindow { DataContext = viewModel };
        viewModel.Finished += (_, installed) => window.Close(installed);
        return window.ShowDialog<bool>(owner);
    }
}
