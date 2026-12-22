using Avalonia.Controls;
using Dj1.ViewModels.Recording;

namespace Dj1.App.Views;

/// <summary>録音の保存（W-05）。</summary>
public sealed partial class RecordingSaveWindow : Window
{
    /// <summary>作成する。</summary>
    public RecordingSaveWindow()
    {
        InitializeComponent();
    }

    /// <summary>窓を出し、閉じるまで待つ。×で閉じたときは今の名前で保存する。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    public static Task ShowAsync(Window owner, RecordingSaveViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var window = new RecordingSaveWindow { DataContext = viewModel };
        viewModel.CloseRequested += (_, _) => window.Close();
        window.Closed += (_, _) => viewModel.CloseWithoutChoice();
        return window.ShowDialog(owner);
    }
}
