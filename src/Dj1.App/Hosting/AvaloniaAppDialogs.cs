using Avalonia.Controls;
using Dj1.App.Views;
using Dj1.ViewModels;
using MusicSoftware.Shared.Avalonia.Services;

namespace Dj1.App.Hosting;

/// <summary>
/// 小さな画面の本物（Avalonia）。はい／いいえ・お知らせは P1 の MessageWindow を使う。
/// </summary>
public sealed class AvaloniaAppDialogs : IAppDialogs
{
    private readonly Window _owner;

    /// <summary>作成する。</summary>
    /// <param name="owner">親の画面（メイン画面）</param>
    public AvaloniaAppDialogs(Window owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    /// <inheritdoc />
    public Task<bool> ShowSettingsAsync(SettingsViewModel viewModel) => SettingsWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task<bool> ShowUsageNoticeAsync(UsageNoticeViewModel viewModel) => UsageNoticeWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task<bool> AskAsync(string title, string message) => MessageWindow.ShowAsync(_owner, title, message, MessageKind.Question);

    /// <inheritdoc />
    public Task InformAsync(string title, string message) => MessageWindow.ShowAsync(_owner, title, message, MessageKind.Information);

    /// <inheritdoc />
    public Task ShowHelpAsync(HelpViewModel viewModel) => HelpWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task ShowP1ImportAsync(Dj1.ViewModels.P1.P1ImportViewModel viewModel) => P1ImportWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task<bool> ShowStemModelAsync(Dj1.ViewModels.P1.StemModelViewModel viewModel) => StemModelWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task ShowRecordingSaveAsync(Dj1.ViewModels.Recording.RecordingSaveViewModel viewModel) => RecordingSaveWindow.ShowAsync(_owner, viewModel);

    /// <inheritdoc />
    public Task<bool> ShowKeyBindingsAsync(MusicSoftware.Core.ViewModels.ShortcutSettingsViewModel viewModel) => KeyBindingsWindow.ShowAsync(_owner, viewModel);
}
