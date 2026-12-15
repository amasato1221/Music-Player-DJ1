using Avalonia.Controls;
using Avalonia.Interactivity;
using Dj1.ViewModels;

namespace Dj1.App.Views;

/// <summary>設定（W-02）。保存なら true、キャンセル・× なら false で閉じる。</summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>作成する。</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        SaveButton.Click += OnSave;
        CancelButton.Click += OnCancel;
    }

    /// <summary>
    /// 設定画面を出し、閉じるまで待つ。
    /// </summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">設定画面の中身</param>
    /// <returns>保存なら true</returns>
    public static Task<bool> ShowAsync(Window owner, SettingsViewModel viewModel) =>
        new SettingsWindow { DataContext = viewModel }.ShowDialog<bool>(owner);

    private void OnSave(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
