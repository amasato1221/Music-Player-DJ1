using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Dj1.App.Views;

/// <summary>名前の入力。OK で入力した名前（前後の空白を取る。空なら null）、キャンセル・× で null。</summary>
public sealed partial class NameInputWindow : Window
{
    /// <summary>作成する。</summary>
    public NameInputWindow()
    {
        InitializeComponent();
        OkButton.Click += OnOk;
        CancelButton.Click += OnCancel;
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>
    /// 窓を出し、閉じるまで待つ。
    /// </summary>
    /// <param name="owner">親の画面</param>
    /// <param name="title">題</param>
    /// <param name="initial">最初に入れておく名前</param>
    public static Task<string?> ShowAsync(Window owner, string title, string initial)
    {
        var window = new NameInputWindow { Title = title };
        window.NameBox.Text = initial;
        return window.ShowDialog<string?>(owner);
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        string text = NameBox.Text?.Trim() ?? string.Empty;
        Close(text.Length == 0 ? null : text);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
