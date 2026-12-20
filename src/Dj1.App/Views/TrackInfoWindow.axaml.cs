using Avalonia.Controls;
using Avalonia.Interactivity;
using Dj1.ViewModels.Library;

namespace Dj1.App.Views;

/// <summary>曲の情報（W-04）。OK で入力が正しければ true、誤りがあれば窓に残して理由を出す。キャンセル・× で false。</summary>
public sealed partial class TrackInfoWindow : Window
{
    /// <summary>作成する。</summary>
    public TrackInfoWindow()
    {
        InitializeComponent();
        OkButton.Click += OnOk;
        CancelButton.Click += (_, _) => Close(false);
        Opened += (_, _) => TitleBox.Focus();
    }

    /// <summary>窓を出し、閉じるまで待つ。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="info">中身</param>
    public static Task<bool> ShowAsync(Window owner, TrackInfoViewModel info) => new TrackInfoWindow { DataContext = info }.ShowDialog<bool>(owner);

    /// <summary>OK: 入力から値を作れたら閉じる。</summary>
    internal void OnOk(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TrackInfoViewModel info && info.TryBuild())
        {
            Close(true);
        }
    }
}
