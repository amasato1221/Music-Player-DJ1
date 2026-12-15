using System.Globalization;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.ViewModels.Library;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// メイン画面（W-01）の中身。上部バー（2/4 デッキ・画面の並び・FX・時刻・出力の状態）と、
/// デッキの枠・ミキサー（v0.4）の表示を受け持つ。
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly Dj1Settings _settings;
    private readonly Action<Dj1Settings> _save;
    private readonly TimeProvider _time;
    private DeckCount _deckCount;
    private ScreenLayout _layout;
    private bool _isFxOpen;
    private string _clockText = string.Empty;
    private string _outputText = string.Empty;
    private LibraryViewModel? _library;

    /// <summary>作成する。</summary>
    /// <param name="settings">設定（2/4 デッキと並びを読み、変えたら書く）</param>
    /// <param name="save">設定を保存する処理</param>
    /// <param name="time">時刻</param>
    /// <param name="mixer">エンジンのミキサー（省略時は音を出さない単独のミキサーを作る。画面の確認用）</param>
    public MainViewModel(Dj1Settings settings, Action<Dj1Settings> save, TimeProvider time, DjMixer? mixer = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Decks = [new DeckSlotViewModel(1), new DeckSlotViewModel(2), new DeckSlotViewModel(3), new DeckSlotViewModel(4)];
        Mixer = new MixerViewModel(mixer ?? new DjMixer());
        _deckCount = settings.Deck.Count;
        _layout = settings.Display.Layout;
        Mixer.ShowKnobs = _layout != ScreenLayout.Library;
        UpdateDeckVisibility();

        SetTwoDecksCommand = new RelayCommand(() => DeckCount = DeckCount.Two);
        SetFourDecksCommand = new RelayCommand(() => DeckCount = DeckCount.Four);
        ToggleDeckCountCommand = new RelayCommand(() => DeckCount = DeckCount == DeckCount.Two ? DeckCount.Four : DeckCount.Two);
        SetLayoutCommand = new RelayCommand(
            p =>
            {
                // 実行できるのは正しい指定のときだけ（CanExecute で確かめ済み）
                _ = TryParseLayout(p, out var layout);
                Layout = layout;
            },
            p => TryParseLayout(p, out _));
        ToggleFxCommand = new RelayCommand(() => IsFxOpen = !IsFxOpen);
        OpenSettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke(this, EventArgs.Empty));
        Tick();
    }

    /// <summary>設定画面を開くよう求められたときに発生する。</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>デッキ 1〜4 の枠（並びは番号順。画面では左に 1・3、右に 2・4）</summary>
    public IReadOnlyList<DeckSlotViewModel> Decks { get; }

    /// <summary>デッキ 1</summary>
    public DeckSlotViewModel Deck1 => Decks[0];

    /// <summary>デッキ 2</summary>
    public DeckSlotViewModel Deck2 => Decks[1];

    /// <summary>デッキ 3</summary>
    public DeckSlotViewModel Deck3 => Decks[2];

    /// <summary>デッキ 4</summary>
    public DeckSlotViewModel Deck4 => Decks[3];

    /// <summary>ミキサー欄</summary>
    public MixerViewModel Mixer { get; }

    /// <summary>表示するデッキの数</summary>
    public DeckCount DeckCount
    {
        get => _deckCount;
        set
        {
            if (SetProperty(ref _deckCount, value))
            {
                OnPropertyChanged(nameof(IsFourDecks));
                OnPropertyChanged(nameof(IsTwoDecks));
                UpdateDeckVisibility();
                _settings.Deck.Count = value;
                _save(_settings);
            }
        }
    }

    /// <summary>2 デッキ表示か</summary>
    public bool IsTwoDecks => DeckCount == DeckCount.Two;

    /// <summary>4 デッキ表示か</summary>
    public bool IsFourDecks => DeckCount == DeckCount.Four;

    /// <summary>画面の並び</summary>
    public ScreenLayout Layout
    {
        get => _layout;
        set
        {
            if (SetProperty(ref _layout, value))
            {
                OnPropertyChanged(nameof(IsStandardLayout));
                OnPropertyChanged(nameof(IsWaveformLayout));
                OnPropertyChanged(nameof(IsLibraryLayout));
                Mixer.ShowKnobs = value != ScreenLayout.Library;
                _settings.Display.Layout = value;
                _save(_settings);
            }
        }
    }

    /// <summary>標準の並びか</summary>
    public bool IsStandardLayout => Layout == ScreenLayout.Standard;

    /// <summary>波形大の並びか</summary>
    public bool IsWaveformLayout => Layout == ScreenLayout.Waveform;

    /// <summary>ライブラリ大の並びか</summary>
    public bool IsLibraryLayout => Layout == ScreenLayout.Library;

    /// <summary>FX の帯を開いているか</summary>
    public bool IsFxOpen
    {
        get => _isFxOpen;
        set => SetProperty(ref _isFxOpen, value);
    }

    /// <summary>上部バーの時刻（HH:mm）</summary>
    public string ClockText
    {
        get => _clockText;
        private set => SetProperty(ref _clockText, value);
    }

    /// <summary>上部バーの出力の状態（例「出力: スピーカー ／ 試聴: なし」）</summary>
    public string OutputText
    {
        get => _outputText;
        private set => SetProperty(ref _outputText, value);
    }

    /// <summary>ライブラリ（画面 5。起動の組み立てで入れる。まだなら null）</summary>
    public LibraryViewModel? Library
    {
        get => _library;
        set => SetProperty(ref _library, value);
    }

    /// <summary>2 デッキにする</summary>
    public RelayCommand SetTwoDecksCommand { get; }

    /// <summary>4 デッキにする</summary>
    public RelayCommand SetFourDecksCommand { get; }

    /// <summary>2/4 デッキを切り替える（Tab キー）</summary>
    public RelayCommand ToggleDeckCountCommand { get; }

    /// <summary>画面の並びを変える（引数は "Standard" / "Waveform" / "Library" か ScreenLayout）</summary>
    public RelayCommand SetLayoutCommand { get; }

    /// <summary>FX の帯を開閉する</summary>
    public RelayCommand ToggleFxCommand { get; }

    /// <summary>設定を開く</summary>
    public RelayCommand OpenSettingsCommand { get; }

    /// <summary>時刻の表示を今の時刻にする（画面が定期的に呼ぶ）。</summary>
    public void Tick() => ClockText = _time.GetLocalNow().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// 出力の状態の表示を変える。
    /// </summary>
    /// <param name="masterName">マスター出力の装置名</param>
    /// <param name="cueName">ヘッドホン出力の装置名（鳴らしていなければ null）</param>
    public void SetOutputStatus(string masterName, string? cueName) =>
        OutputText = $"出力: {masterName} ／ 試聴: {cueName ?? "なし"}";

    /// <summary>並びの引数を読む。</summary>
    internal static bool TryParseLayout(object? parameter, out ScreenLayout layout)
    {
        switch (parameter)
        {
            case ScreenLayout value when Enum.IsDefined(value):
                layout = value;
                return true;
            case string text when Enum.TryParse(text, ignoreCase: false, out ScreenLayout parsed) && Enum.IsDefined(parsed):
                layout = parsed;
                return true;
            default:
                layout = ScreenLayout.Standard;
                return false;
        }
    }

    private void UpdateDeckVisibility()
    {
        foreach (var deck in Decks)
        {
            deck.IsVisible = deck.Number <= (int)DeckCount;
        }

        Mixer.ApplyDeckCount((int)DeckCount);
    }
}
