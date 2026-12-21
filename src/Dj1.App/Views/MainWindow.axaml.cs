using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dj1.ViewModels;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Input;

namespace Dj1.App.Views;

/// <summary>メイン画面（W-01）。</summary>
public sealed partial class MainWindow : Window, IAudioFilePicker
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _meters = new() { Interval = TimeSpan.FromSeconds(1.0 / 60) };
    private readonly KeyRepeatTracker _keyRepeat = new();

    /// <summary>作成する。</summary>
    public MainWindow()
    {
        InitializeComponent();

        // キーは画面の部品より先に受け取り、割り当てたコマンドにする（Tab の 2/4 デッキの切替も、F-01・F-08）
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);

        // 裏に回ると離したことが届かないので、押している間の操作（CUE）を離したことにする
        Deactivated += (_, _) => OnDeactivatedKeys();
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
    /// キーを押した。割り当て（<see cref="MainViewModel.Keys"/>）のコマンドにする。Ctrl と ⌘（Meta）はどちらも Ctrl として扱う。
    /// 文字の入力欄にいるときは、Ctrl・Alt の付かないキーと元に戻す・やり直すを欄に任せる。
    /// </summary>
    internal void OnPreviewKeyDown(object? sender, KeyEventArgs e) => e.Handled |= RouteKey(e, isDown: true);

    /// <summary>キーを離した（CUE を離す）。</summary>
    internal void OnPreviewKeyUp(object? sender, KeyEventArgs e) => e.Handled |= RouteKey(e, isDown: false);

    /// <summary>ウィンドウが裏に回った。押している間の操作を離したことにし、繰り返しの見分けも初めに戻す。</summary>
    internal void OnDeactivatedKeys()
    {
        _keyRepeat.Reset();
        (DataContext as MainViewModel)?.Keys.ReleaseAll();
    }

    private bool RouteKey(KeyEventArgs e, bool isDown)
    {
        bool isRepeat = false;
        if (isDown)
        {
            isRepeat = _keyRepeat.OnDown(e.Key);
        }
        else
        {
            _keyRepeat.OnUp(e.Key);
        }

        if (DataContext is not MainViewModel vm)
        {
            return false;
        }

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var input = new KeyInput(KeyMapping.KeyName(e.Key), isDown, isRepeat, ctrl, e.KeyModifiers.HasFlag(KeyModifiers.Shift), e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        return vm.HandleKey(input, IsTyping(e.Source));
    }
}
