using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dj1.ViewModels;
using MusicSoftware.Shared.Avalonia.Input;

namespace Dj1.App.Views;

/// <summary>メイン画面（W-01）。</summary>
public sealed partial class MainWindow : Window, IAudioFilePicker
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

        // デッキの欄へファイルを落とすと、そのデッキに読み込む（F-11）
        AddHandler(DragDrop.DragOverEvent, OnDeckDragOver);
        AddHandler(DragDrop.DropEvent, OnDeckDrop);
    }

    /// <summary>曲のファイルの絞り込み</summary>
    internal static readonly FilePickerFileType[] AudioFileTypes =
    [
        new("音声ファイル") { Patterns = ["*.mp3", "*.wav", "*.aif", "*.aiff", "*.flac", "*.m4a", "*.aac", "*.ogg", "*.wma"] },
        new("すべてのファイル") { Patterns = ["*"] },
    ];

    /// <inheritdoc />
    [ExcludeFromCodeCoverage(Justification = "OS のファイル選択の画面を出す。ヘッドレスでは出せない")]
    public async Task<string?> PickAudioFileAsync(string title)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = AudioFileTypes,
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <summary>
    /// 落とされた先のデッキ（デッキの欄の中でなければ null）。
    /// ホットキューのボタンのように別の DataContext を持つ部品の上なら、親をたどってデッキを探す。
    /// </summary>
    internal static DeckSlotViewModel? DeckAt(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<StyledElement>()
            .Select(e => e.DataContext).OfType<DeckSlotViewModel>().FirstOrDefault();

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainViewModel vm)
        {
            vm.FilePicker = this;
        }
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

    /// <summary>60 回/秒でミキサーのメーターとデッキの表示を進める。</summary>
    internal void OnMeterTick()
    {
        if (DataContext is MainViewModel vm)
        {
            vm.Mixer.RefreshMeters();
            vm.RefreshDecks();
        }
    }

    private static void OnDeckDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DropEffectsFor(e.Source, e.DataTransfer);
        e.Handled = true;
    }

    /// <summary>落とせるか（デッキの欄の上にファイルを持ってきたときだけコピー）。</summary>
    internal static DragDropEffects DropEffectsFor(object? source, IDataTransfer data) =>
        DeckAt(source) is not null ? FileDrop.EffectsFor(data) : DragDropEffects.None;

    private async void OnDeckDrop(object? sender, DragEventArgs e)
    {
        var load = LoadDropped(e.Source, FileDrop.GetPaths(e.DataTransfer));
        if (load is not null)
        {
            e.Handled = true;
            await load;
        }
    }

    /// <summary>落とされたファイルの 1 つ目をその先のデッキに読み込む（デッキの外・ファイルなしなら null）。</summary>
    /// <param name="source">落とされた先</param>
    /// <param name="files">ファイル</param>
    internal static Task? LoadDropped(object? source, IReadOnlyList<string> files) =>
        DeckAt(source) is { } deck && files.Count > 0 ? deck.LoadFileAsync(files[0]) : null;

    /// <summary>文字の入力欄でキーを押しているか（そのときは欄の Ctrl+Z を優先する）。</summary>
    /// <param name="source">キーを受けた部品</param>
    internal static bool IsTyping(object? source) => source is TextBox;

    /// <summary>1 秒ごとに時刻の表示を進める。</summary>
    internal void OnClockTick() => (DataContext as MainViewModel)?.Tick();

    /// <summary>
    /// キー操作（Tab で 2/4 デッキ、Ctrl+, または ⌘+, で設定、F1 でヘルプ、
    /// Ctrl+Z（⌘+Z）でライブラリの編集を元に戻す、Ctrl+Y・Ctrl+Shift+Z（⌘+Shift+Z）でやり直す。文字の入力欄にいるときは欄の Ctrl+Z を優先する）。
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
        else if (command && (e.Key is Key.Z or Key.Y) && vm.Library is { } library && !IsTyping(e.Source))
        {
            bool redo = e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            _ = redo ? library.Redo() : library.Undo();
            e.Handled = true;
        }
    }
}
