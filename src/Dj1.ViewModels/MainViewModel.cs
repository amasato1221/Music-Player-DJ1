using System.Globalization;
using Dj1.Core.Settings;
using Dj1.Core.Update;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.ViewModels.Library;
using Dj1.ViewModels.Recording;
using Dj1.ViewModels.Shortcuts;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.Update;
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
    private bool _decksSounding;
    private DeckCount _deckCount;
    private ScreenLayout _layout;
    private bool _isFxOpen;
    private string _clockText = string.Empty;
    private string _outputText = string.Empty;
    private LibraryViewModel? _library;
    private MixRecordingViewModel? _recording;
    private string _windowTitle = Dj1UpdateFeeds.WindowTitle(null);
    private string _updateText = string.Empty;
    private bool _isUpdateReady;
    private bool _isPerforming;
    private string? _noticeText;

    /// <summary>作成する。</summary>
    /// <param name="settings">設定（2/4 デッキと並びを読み、変えたら書く）</param>
    /// <param name="save">設定を保存する処理</param>
    /// <param name="time">時刻</param>
    /// <param name="mixer">エンジンのミキサー（省略時は音を出さない単独のミキサーを作る。画面の確認用）</param>
    /// <param name="decks">エンジンのデッキ 1〜4（省略時は WAV・AIFF だけ読む単独のデッキを作る。画面の確認用）</param>
    public MainViewModel(Dj1Settings settings, Action<Dj1Settings> save, TimeProvider time, DjMixer? mixer = null, IReadOnlyList<DeckPlayer>? decks = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        decks ??= [.. Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new PlatformTrackDecoder(BasicAudioFileReaders.Instance)))];
        if (decks.Count != 4)
        {
            throw new ArgumentException("デッキは 4 台渡してください。", nameof(decks));
        }

        Decks = [.. decks.Select(d => new DeckSlotViewModel(d, settings.Deck, time, () => FilePicker))];
        foreach (DeckSlotViewModel deck in Decks)
        {
            // 再生し始めた曲をライブラリの履歴に残す（F-46。ライブラリにない曲は残さない）
            deck.TrackStarted += (_, _) => _library?.RecordPlayed(deck.TrackPath!, deck.Number);
        }

        mixer ??= new DjMixer();
        Mixer = new MixerViewModel(mixer);
        Sync = new TempoSync(Decks, mixer);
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
        OpenHelpCommand = new RelayCommand(() => HelpRequested?.Invoke(this, EventArgs.Empty));
        RestartToUpdateCommand = new RelayCommand(() => RestartToUpdateRequested?.Invoke(this, EventArgs.Empty), () => CanRestartToUpdate);
        DismissNoticeCommand = new RelayCommand(() => NoticeText = null);
        OpenKeyBindingsCommand = new RelayCommand(() => KeyBindingsRequested?.Invoke(this, EventArgs.Empty));

        // キー割り当て（F-08）。読めない保存値は無視して初期値のままにする
        var bindings = new ShortcutBindings(Dj1Shortcuts.Create(OsInfo.Current));
        bindings.Load(settings.Keys.Bindings, null);
        Keys = new KeyCommandRouter(this, bindings);
        Tick();
    }

    /// <summary>キー割り当ての画面（W-10）を開くよう求められたときに発生する。</summary>
    public event EventHandler? KeyBindingsRequested;

    /// <summary>キーの割り当てと、押したキーの受け口（F-08）</summary>
    public KeyCommandRouter Keys { get; }

    /// <summary>キー割り当てを開く</summary>
    public RelayCommand OpenKeyBindingsCommand { get; }

    /// <summary>キーの入力を受ける（画面のキー入力から呼ぶ）。</summary>
    /// <param name="key">キー（Mac の ⌘ は Ctrl）</param>
    /// <param name="typing">文字の入力欄にいるか</param>
    /// <returns>受け取ったなら true</returns>
    public bool HandleKey(KeyInput key, bool typing) => Keys.Handle(key, typing);

    /// <summary>
    /// キーの割り当てを入れ替えて設定に保存する（キー割り当ての画面の OK）。初期値から変えたキーだけを保存する。
    /// </summary>
    /// <param name="bindings">新しい割り当て</param>
    public void ApplyKeyBindings(ShortcutBindings bindings)
    {
        Keys.SetBindings(bindings);
        _settings.Keys.Bindings = bindings.ExportKeys();
        _save(_settings);
    }

    /// <summary>設定画面を開くよう求められたときに発生する。</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>ヘルプ（バージョン情報・利用上の注意）を開くよう求められたときに発生する。</summary>
    public event EventHandler? HelpRequested;

    /// <summary>「再起動して更新」が押されたときに発生する。</summary>
    public event EventHandler? RestartToUpdateRequested;

    /// <summary>画面のタイトル（開発者版なら「（開発者版）」付き）</summary>
    public string WindowTitle
    {
        get => _windowTitle;
        private set => SetProperty(ref _windowTitle, value);
    }

    /// <summary>上部バーの更新の表示（空なら出さない）</summary>
    public string UpdateText
    {
        get => _updateText;
        private set
        {
            if (SetProperty(ref _updateText, value))
            {
                OnPropertyChanged(nameof(HasUpdateText));
            }
        }
    }

    /// <summary>更新の表示があるか</summary>
    public bool HasUpdateText => UpdateText.Length > 0;

    /// <summary>更新の準備ができているか（「再起動して更新」を出す）</summary>
    public bool IsUpdateReady
    {
        get => _isUpdateReady;
        private set
        {
            if (SetProperty(ref _isUpdateReady, value))
            {
                RaiseRestartChanged();
            }
        }
    }

    /// <summary>
    /// 演奏中か（いずれかのデッキが再生中・CUE で鳴らしている間、録音中）。演奏中は「再起動して更新」を押せない（基本設計書 8章）。
    /// デッキの分は <see cref="RefreshDecks"/> が、録音の分は <see cref="Recording"/> の録音中の変化が書き換える。
    /// </summary>
    public bool IsPerforming
    {
        get => _isPerforming;
        set
        {
            if (SetProperty(ref _isPerforming, value))
            {
                RaiseRestartChanged();
            }
        }
    }

    /// <summary>「再起動して更新」を押せるか（準備ができていて、演奏中でないとき）</summary>
    public bool CanRestartToUpdate => IsUpdateReady && !IsPerforming;

    /// <summary>上部バーのお知らせ（前回の異常終了を送ったときなど。null なら出さない）</summary>
    public string? NoticeText
    {
        get => _noticeText;
        set
        {
            if (SetProperty(ref _noticeText, value))
            {
                OnPropertyChanged(nameof(HasNoticeText));
            }
        }
    }

    /// <summary>お知らせがあるか</summary>
    public bool HasNoticeText => NoticeText is not null;
    /// <summary>曲のファイルを選ぶ画面（メイン画面が開いたときに入れる）</summary>
    public IAudioFilePicker? FilePicker { get; set; }

    /// <summary>デッキ 1〜4 の枠（並びは番号順。画面では左に 1・3、右に 2・4）</summary>
    public IReadOnlyList<DeckSlotViewModel> Decks { get; }

    /// <summary>マスターのデッキと SYNC</summary>
    public TempoSync Sync { get; }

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

    /// <summary>
    /// ライブラリ（画面 5。起動の組み立てで入れる。まだなら null）。
    /// 入れるとライブラリの「デッキへ読み込み」を、その番号のデッキの読み込みにつなぐ（外すと切る）。
    /// </summary>
    public LibraryViewModel? Library
    {
        get => _library;
        set
        {
            LibraryViewModel? old = _library;
            if (!SetProperty(ref _library, value))
            {
                return;
            }

            if (old is not null)
            {
                old.LoadToDeckRequested -= OnLoadToDeckRequested;
            }

            if (value is not null)
            {
                value.LoadToDeckRequested += OnLoadToDeckRequested;
            }
        }
    }

    /// <summary>
    /// ミックス録音（上部バーの録音ボタン、F-53。起動の組み立てで入れる。まだなら null）。
    /// 入れると、録音中も演奏中として扱い、録音の問題を上部バーのお知らせに出す（外すと切る）。
    /// </summary>
    public MixRecordingViewModel? Recording
    {
        get => _recording;
        set
        {
            MixRecordingViewModel? old = _recording;
            if (!SetProperty(ref _recording, value))
            {
                return;
            }

            if (old is not null)
            {
                old.PropertyChanged -= OnRecordingChanged;
                old.Problem -= OnRecordingProblem;
            }

            if (value is not null)
            {
                value.PropertyChanged += OnRecordingChanged;
                value.Problem += OnRecordingProblem;
            }

            UpdatePerforming();
        }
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

    /// <summary>ヘルプを開く</summary>
    public RelayCommand OpenHelpCommand { get; }

    /// <summary>再起動して更新する（準備ができていて、演奏中でないときだけ）</summary>
    public RelayCommand RestartToUpdateCommand { get; }

    /// <summary>お知らせを閉じる</summary>
    public RelayCommand DismissNoticeCommand { get; }
    /// <summary>ライブラリの「デッキへ読み込み」（番号は 1〜4。ライブラリ側で確かめ済み）</summary>
    private void OnLoadToDeckRequested(object? sender, LoadToDeckEventArgs e) =>
        _ = Decks[e.Deck - 1].LoadFileAsync(e.Track.Path, e.Track.Title, e.Track.Artist, e.Track.Id);

    /// <summary>デッキの表示を読み直し、SYNC を合わせ直す（画面が 60 回/秒で呼ぶ）。</summary>
    public void RefreshDecks()
    {
        foreach (var deck in Decks)
        {
            deck.Refresh();
        }

        Sync.Update();
        _recording?.Refresh();

        // デッキが鳴り始めた・全部止まったときだけ書き換える
        bool sounding = Decks.Any(d => d.IsPlaying || d.IsCuePreview);
        if (sounding != _decksSounding)
        {
            _decksSounding = sounding;
            UpdatePerforming();
        }
    }

    private void UpdatePerforming() => IsPerforming = _decksSounding || _recording?.IsRecording == true;

    private void OnRecordingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MixRecordingViewModel.IsRecording))
        {
            UpdatePerforming();
        }
    }

    private void OnRecordingProblem(object? sender, string text) => NoticeText = text;

    /// <summary>時刻の表示を今の時刻にする（画面が定期的に呼ぶ）。</summary>
    public void Tick() => ClockText = _time.GetLocalNow().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// 出力の状態の表示を変える。
    /// </summary>
    /// <param name="masterName">マスター出力の装置名</param>
    /// <param name="cueName">ヘッドホン出力の装置名（鳴らしていなければ null）</param>
    public void SetOutputStatus(string masterName, string? cueName) =>
        OutputText = $"出力: {masterName} ／ 試聴: {cueName ?? "なし"}";

    /// <summary>アプリの版数からタイトルを決める。</summary>
    /// <param name="version">アプリの版数</param>
    public void SetAppVersion(string? version) => WindowTitle = Dj1UpdateFeeds.WindowTitle(version);

    /// <summary>
    /// 更新の状態の表示を変える。上部バーに出すのはダウンロード中・準備完了・適用中だけ
    /// （最新版・失敗・開発中の実行などはヘルプで見られる。演奏の邪魔をしないため）。
    /// </summary>
    /// <param name="state">更新の状態</param>
    /// <param name="text">表示する文</param>
    public void SetUpdateStatus(UpdateState state, string? text)
    {
        bool show = state is UpdateState.Downloading or UpdateState.ReadyToApply or UpdateState.Applying;
        UpdateText = show ? text ?? string.Empty : string.Empty;
        IsUpdateReady = state == UpdateState.ReadyToApply;
    }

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

    private void RaiseRestartChanged()
    {
        OnPropertyChanged(nameof(CanRestartToUpdate));
        RestartToUpdateCommand.RaiseCanExecuteChanged();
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
