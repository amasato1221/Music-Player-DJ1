using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Dj1.ViewModels;

namespace Dj1.App.Views;

/// <summary>メイン画面（W-01）。</summary>
public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _meters = new() { Interval = TimeSpan.FromSeconds(1.0 / 60) };

    /// <summary>作成する。</summary>
    public MainWindow()
    {
        InitializeComponent();

        // Tab は画面の部品の移動より先に受け取り、2/4 デッキの切替にする（F-01）
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        _clock.Tick += (_, _) => OnClockTick();
        _meters.Tick += (_, _) => OnMeterTick();
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _clock.Start();
        _meters.Start();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _clock.Stop();
        _meters.Stop();
        base.OnClosed(e);
    }

    /// <summary>時計が動いているか（確認用）</summary>
    internal bool IsClockRunning => _clock.IsEnabled;

    /// <summary>メーターが動いているか（確認用）</summary>
    internal bool IsMeterRunning => _meters.IsEnabled;

    /// <summary>60 回/秒でミキサーのメーターを進める。</summary>
    internal void OnMeterTick() => (DataContext as MainViewModel)?.Mixer.RefreshMeters();

    /// <summary>1 秒ごとに時刻の表示を進める。</summary>
    internal void OnClockTick() => (DataContext as MainViewModel)?.Tick();

    /// <summary>
    /// キー操作（Tab で 2/4 デッキ、Ctrl+, または ⌘+, で設定、F1 でヘルプ）。
    /// </summary>
    internal void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        bool command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None)
        {
            vm.ToggleDeckCountCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.OemComma && command)
        {
            vm.OpenSettingsCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F1)
        {
            vm.OpenHelpCommand.Execute(null);
            e.Handled = true;
        }
    }
}
