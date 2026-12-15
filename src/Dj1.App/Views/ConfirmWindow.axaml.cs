using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Dj1.App.Views;

/// <summary>確認。はいで true、いいえ・× で false（Enter は安全な「いいえ」）。</summary>
public sealed partial class ConfirmWindow : Window
{
    /// <summary>作成する。</summary>
    public ConfirmWindow()
    {
        InitializeComponent();
        YesButton.Click += OnYes;
        NoButton.Click += OnNo;
    }

    /// <summary>窓を出し、閉じるまで待つ。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="message">確認の文</param>
    public static Task<bool> ShowAsync(Window owner, string message)
    {
        var window = new ConfirmWindow();
        window.MessageText.Text = message;
        return window.ShowDialog<bool>(owner);
    }

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);

    private void OnNo(object? sender, RoutedEventArgs e) => Close(false);
}
