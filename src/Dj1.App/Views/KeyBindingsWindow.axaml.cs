using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace Dj1.App.Views;

/// <summary>キー割り当て（W-10、F-08）。OK で true を返す。</summary>
public sealed partial class KeyBindingsWindow : Window
{
    /// <summary>注意書き</summary>
    internal const string Note = "検索欄など文字の入力欄にいる間は、Ctrl・Alt の付かないキーと元に戻す・やり直すは働きません。CUE は押している間だけ鳴ります。";

    /// <summary>Mac で足す注意書き</summary>
    internal const string MacNote = "Mac では ⌘（コマンド）キーが Ctrl の代わりになります。";

    private ShortcutSettingsViewModel? _viewModel;

    /// <summary>作成する（Avalonia の読み込み用）。</summary>
    public KeyBindingsWindow()
        : this(null, OsInfo.Current)
    {
    }

    /// <summary>中身と OS を指定して作成する。</summary>
    /// <param name="viewModel">中身</param>
    /// <param name="os">OS（注意書きを合わせる）</param>
    internal KeyBindingsWindow(ShortcutSettingsViewModel? viewModel, OsKind os)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        NoteText.Text = os == OsKind.MacOS ? Note + MacNote : Note;
        OkButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);

        // 「キーを登録」の後に押したキーは、ボタンや入力欄より先に受け取る
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Closing += (_, _) => _viewModel?.Close();
    }

    /// <summary>窓を出し、閉じるまで待つ。OK なら true（×・キャンセルは false）。</summary>
    /// <param name="owner">親の画面</param>
    /// <param name="viewModel">中身</param>
    public static async Task<bool> ShowAsync(Window owner, ShortcutSettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return await new KeyBindingsWindow(viewModel, OsInfo.Current).ShowDialog<bool?>(owner) == true;
    }

    /// <summary>
    /// キーを押した。登録を待っているときだけ、押したキーを割り当てにする（Ctrl と ⌘ はどちらも Ctrl として扱う。メイン画面と同じ）。
    /// </summary>
    internal void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { IsCapturingKey: true } vm)
        {
            return;
        }

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var chord = new KeyChord(KeyMapping.KeyName(e.Key), ctrl, e.KeyModifiers.HasFlag(KeyModifiers.Shift), e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        e.Handled = vm.SubmitKey(chord);
    }
}
