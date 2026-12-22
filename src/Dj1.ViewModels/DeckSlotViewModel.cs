using System.Globalization;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Storage;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// デッキ 1 台分の欄（F-11〜F-21。詳細設計書 7 章の DeckViewModel）。曲名・時間・全体波形・ジョグ・PLAY/CUE・テンポ・キー固定・
/// SYNC・ループ・ホットキュー・メモリーキュー・ビートジャンプ・移調。
/// 再生の状態は画面が 60 回/秒で <see cref="Refresh"/> を呼んでデッキから読み直す。
/// </summary>
public sealed class DeckSlotViewModel : ObservableObject
{
    /// <summary>全体波形の区間の数</summary>
    public const int OverviewBins = 600;

    /// <summary>読み込めなかった知らせを出しておく時間</summary>
    public static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(5);

    /// <summary>停止中のジョグで 1 ピクセル動かしたときに動く秒数</summary>
    public const double JogSecondsPerPixel = 0.002;

    /// <summary>再生中のジョグで 1 ピクセル動かしたときの揺らし（%）</summary>
    public const double JogBendPerPixel = 0.5;

    /// <summary>ジョグを止めたときに揺らしが戻る割合（1 回の更新ごと）</summary>
    public const double JogBendDecay = 0.8;

    /// <summary>曲が無いときの表示</summary>
    public const string NoTrackText = "曲が載っていません（開く・ドラッグで読み込み）";

    /// <summary>読み込み中の表示</summary>
    public const string LoadingText = "読み込み中…";

    /// <summary>値が無いときの表示（BPM・キー）</summary>
    public const string NoValueText = "—";

    /// <summary>ビートジャンプの拍の数として選べる値</summary>
    public static readonly IReadOnlyList<int> BeatJumpSizes = [1, 4, 16];

    /// <summary>メモリーキューを消すときに「今の位置にある」とみなす差（秒）</summary>
    public const double MemoryCueTolerance = 0.05;

    /// <summary>自動ループの拍の数の初期値</summary>
    public const double DefaultLoopBeats = 4;

    private readonly DeckPlayer _deck;
    private readonly TimeProvider _time;
    private readonly Func<IAudioFilePicker?> _picker;
    private bool _isVisible;
    private DeckState _state;
    private TrackAudio? _shownTrack;
    private bool _startedThisTrack;
    private string _trackTitle = NoTrackText;
    private string _artist = string.Empty;
    private string? _pendingTitle;
    private string? _pendingArtist;
    private string? _pendingPath;
    private string? _trackPath;
    private WaveformData? _bandWaveform;
    private BeatGrid? _grid;
    private double _trackDuration;
    private string _currentTitle = string.Empty;
    private string _currentArtist = string.Empty;
    private string _elapsedText = FormatTime(0);
    private string _remainingText = "-" + FormatTime(0);
    private double _progress;
    private double _cueProgress;
    private float[] _peaks = [];
    private double? _bpm;
    private string _keyText = NoValueText;
    private string? _errorText;
    private DateTimeOffset _errorUntil;
    private double _jogAngle;
    private bool _isMaster;
    private bool _isSyncOn;
    private bool _isLooping;
    private double _loopBeats = DefaultLoopBeats;
    private double? _pendingLoopIn;
    private double _loopStartProgress;
    private double _loopEndProgress;
    private string? _pendingTrackId;
    private string? _trackId;
    private CueRepository? _cueStore;
    private bool _hasStems;
    private List<CuePoint> _localCues = [];
    private IReadOnlyList<CuePoint> _cues = [];
    private IReadOnlyList<double> _memoryCues = [];
    private MusicalKey? _key;
    private bool _isKeyCompatible;
    private int _beatJumpBeats = 4;

    /// <summary>作成する。</summary>
    /// <param name="deck">エンジンのデッキ</param>
    /// <param name="settings">デッキの設定（テンポの幅とキー固定の初期値を読む）</param>
    /// <param name="time">時刻（知らせを消す時刻）</param>
    /// <param name="picker">ファイルを選ぶ画面を返す処理（まだ無ければ null を返す）</param>
    public DeckSlotViewModel(DeckPlayer deck, DeckSettings settings, TimeProvider time, Func<IAudioFilePicker?> picker)
    {
        _deck = deck ?? throw new ArgumentNullException(nameof(deck));
        ArgumentNullException.ThrowIfNull(settings);
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _picker = picker ?? throw new ArgumentNullException(nameof(picker));
        _deck.TempoRange = DeckPlayer.TempoRanges.Contains(settings.TempoRange) ? settings.TempoRange : 10;
        _deck.KeyLock = settings.KeyLockDefault;

        PlayPauseCommand = new RelayCommand(() => _deck.PlayPause());
        CueDownCommand = new RelayCommand(() => _deck.CueDown());
        CueUpCommand = new RelayCommand(() => _deck.CueUp());
        SeekCommand = new RelayCommand(p => _deck.Seek((double)p! * _deck.DurationSeconds), p => p is double && _deck.Track is not null);
        JogCommand = new RelayCommand(p => Jog((double)p!), p => p is double);
        JogEndCommand = new RelayCommand(() => _deck.BendPercent = 0);
        ToggleKeyLockCommand = new RelayCommand(() => KeyLock = !KeyLock);
        CycleTempoRangeCommand = new RelayCommand(CycleTempoRange);
        ResetTempoCommand = new RelayCommand(() => TempoPercent = 0);
        OpenFileCommand = new RelayCommand(async () => await OpenFileAsync());
        EjectCommand = new RelayCommand(() => _deck.Eject());
        ToggleSyncCommand = new RelayCommand(() => IsSyncOn = !IsSyncOn);
        SetMasterCommand = new RelayCommand(() => MasterRequested?.Invoke(this, EventArgs.Empty), () => HasTrack && Grid is not null);
        AutoLoopCommand = new RelayCommand(ToggleAutoLoop, () => IsLooping || (HasTrack && Grid is not null));
        HalveLoopCommand = new RelayCommand(() => ResizeLoop(0.5));
        DoubleLoopCommand = new RelayCommand(() => ResizeLoop(2));
        LoopInCommand = new RelayCommand(SetLoopIn, () => HasTrack);
        LoopOutCommand = new RelayCommand(SetLoopOut, () => HasTrack && (_pendingLoopIn is not null || IsLooping));
        HotCues = [.. Enumerable.Range(1, CueRepository.HotCueCount).Select(n => new HotCueViewModel(n, PressHotCue, DeleteHotCue))];
        MemoryCueCommand = new RelayCommand(ToggleMemoryCue, () => HasTrack);
        PreviousCueCommand = new RelayCommand(() => JumpToMemoryCue(-1), () => HasTrack);
        NextCueCommand = new RelayCommand(() => JumpToMemoryCue(1), () => HasTrack);
        BeatJumpBackCommand = new RelayCommand(() => BeatJump(-1), () => HasTrack && Grid is not null);
        BeatJumpForwardCommand = new RelayCommand(() => BeatJump(1), () => HasTrack && Grid is not null);
        CycleBeatJumpCommand = new RelayCommand(CycleBeatJump);
        KeyUpCommand = new RelayCommand(() => KeyShift++);
        KeyDownCommand = new RelayCommand(() => KeyShift--);
        ResetKeyCommand = new RelayCommand(() => KeyShift = 0);
        StemParts = [.. Enumerable.Range(0, StemAudio.PartCount).Select(i => new StemPartViewModel(i, _deck.SetStemLevel))];
    }

    /// <summary>パートのファイルが見つからないときの知らせ</summary>
    public const string StemFilesMissingText = "パートのファイルが見つからないため、元の曲で鳴らします";

    /// <summary>パートの組（ライブラリの stems.json。パートがある曲はパートで鳴らす。F-22）</summary>
    public StemRepository? StemStore { get; set; }

    /// <summary>パート欄（ボーカル・ドラム・ベース・その他）</summary>
    public IReadOnlyList<StemPartViewModel> StemParts { get; }

    /// <summary>載っている曲をパートで鳴らしているか（パート欄を出す）</summary>
    public bool HasStems
    {
        get => _hasStems;
        private set => SetProperty(ref _hasStems, value);
    }

    /// <summary>「マスターにする」が押されたときに発生する（<see cref="TempoSync"/> が受ける）。</summary>
    public event EventHandler? MasterRequested;

    /// <summary>SYNC を入れた・切ったときに発生する（<see cref="TempoSync"/> がすぐ合わせ直す）。</summary>
    public event EventHandler? SyncChanged;

    /// <summary>デッキ番号（1〜4）</summary>
    public int Number => _deck.Number;

    /// <summary>エンジンのデッキ</summary>
    public DeckPlayer Deck => _deck;

    /// <summary>表示名</summary>
    public string Title => $"デッキ {Number}";

    /// <summary>読み上げソフト用の名前</summary>
    public string AccessibleName => $"デッキ {Number}";

    /// <summary>表示するか（2 デッキ表示ではデッキ 3・4 を隠す）</summary>
    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }

    /// <summary>今の状態</summary>
    public DeckState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsPlaying));
                OnPropertyChanged(nameof(IsCuePreview));
                OnPropertyChanged(nameof(IsLoading));
                OnPropertyChanged(nameof(HasTrack));
                RaiseDeckCommands();
            }
        }
    }

    /// <summary>再生中か（PLAY ボタンを光らせる）</summary>
    public bool IsPlaying => State == DeckState.Playing;

    /// <summary>CUE で鳴らしている間か（CUE ボタンを光らせる）</summary>
    public bool IsCuePreview => State == DeckState.CuePreview;

    /// <summary>読み込み中か</summary>
    public bool IsLoading => State == DeckState.Loading;

    /// <summary>曲が載っているか</summary>
    public bool HasTrack => State is DeckState.Paused or DeckState.Playing or DeckState.CuePreview;

    /// <summary>曲名（曲が無いときは案内、読み込み中は「読み込み中…」）</summary>
    public string TrackTitle
    {
        get => _trackTitle;
        private set => SetProperty(ref _trackTitle, value);
    }

    /// <summary>アーティスト</summary>
    public string Artist
    {
        get => _artist;
        private set => SetProperty(ref _artist, value);
    }

    /// <summary>経過時間（m:ss.f）</summary>
    public string ElapsedText
    {
        get => _elapsedText;
        private set => SetProperty(ref _elapsedText, value);
    }

    /// <summary>残り時間（-m:ss.f）</summary>
    public string RemainingText
    {
        get => _remainingText;
        private set => SetProperty(ref _remainingText, value);
    }

    /// <summary>再生位置（0〜1、全体波形の線）</summary>
    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    /// <summary>CUE 点（0〜1）</summary>
    public double CueProgress
    {
        get => _cueProgress;
        private set => SetProperty(ref _cueProgress, value);
    }

    /// <summary>ジョグの目印の角度（度。1 回転 = 1.8 秒、レコードの 33 回転と同じ速さ）</summary>
    public double JogAngle
    {
        get => _jogAngle;
        private set => SetProperty(ref _jogAngle, value);
    }

    /// <summary>全体波形（区間ごとの大きさ 0〜1）</summary>
    public float[] Peaks
    {
        get => _peaks;
        private set => SetProperty(ref _peaks, value);
    }

    /// <summary>曲が替わった（載せた・下ろした。解析とのつなぎが結果を探す）</summary>
    public event EventHandler? TrackChanged;

    /// <summary>
    /// 載せた曲を初めて再生し始めた（曲ごとに 1 回。CUE を押している間の試聴は数えない）。再生の履歴に残すのに使う（F-46）。
    /// </summary>
    public event EventHandler? TrackStarted;

    /// <summary>載っている曲のファイル（曲が無ければ null）</summary>
    public string? TrackPath
    {
        get => _trackPath;
        private set => SetProperty(ref _trackPath, value);
    }

    /// <summary>キーの表記（設定 display.keyNotation。次に結果を入れたときから使う）</summary>
    public KeyNotation KeyNotation { get; set; }

    /// <summary>解析の波形（3 帯域。まだ解析していなければ null で、1 色の全体波形を出す）</summary>
    public WaveformData? BandWaveform
    {
        get => _bandWaveform;
        private set
        {
            if (SetProperty(ref _bandWaveform, value))
            {
                OnPropertyChanged(nameof(HasBandWaveform));
            }
        }
    }

    /// <summary>解析の波形があるか</summary>
    public bool HasBandWaveform => _bandWaveform is { Count: > 0 };

    /// <summary>拍の線（まだ解析していない・拍が見つからなければ null）</summary>
    public BeatGrid? Grid
    {
        get => _grid;
        private set => SetProperty(ref _grid, value);
    }

    /// <summary>曲の長さ（秒。拍の線を置く場所を求める）</summary>
    public double TrackDuration
    {
        get => _trackDuration;
        private set => SetProperty(ref _trackDuration, value);
    }

    /// <summary>
    /// 解析の結果を入れる（BPM・キー・波形・拍の線）。null か失敗なら「—」に戻し、1 色の全体波形にする。
    /// </summary>
    /// <param name="result">解析の結果</param>
    public void ApplyAnalysis(AnalysisResult? result)
    {
        bool done = result is { Status: AnalysisStatus.Done };
        Bpm = done ? result!.Bpm : null;
        _key = done ? result!.Key : null;
        UpdateKeyText();
        Grid = done ? result!.Grid : null;
        BandWaveform = done ? result!.Waveform : null;
        RaiseDeckCommands();
    }

    /// <summary>曲の BPM（解析が無ければ null）</summary>
    public double? Bpm
    {
        get => _bpm;
        set
        {
            if (SetProperty(ref _bpm, value))
            {
                OnPropertyChanged(nameof(BpmText));
            }
        }
    }

    /// <summary>テンポを反映した BPM の表示（解析が無ければ「—」）</summary>
    public string BpmText => _bpm is double bpm ? (bpm * (1 + (TempoPercent / 100))).ToString("0.0", CultureInfo.InvariantCulture) : NoValueText;

    /// <summary>キーの表示（解析が無ければ「—」）</summary>
    public string KeyText
    {
        get => _keyText;
        set => SetProperty(ref _keyText, string.IsNullOrEmpty(value) ? NoValueText : value);
    }

    /// <summary>テンポ（%）。幅に収める</summary>
    public double TempoPercent
    {
        get => _deck.TempoPercent;
        set
        {
            double before = _deck.TempoPercent;
            _deck.TempoPercent = value;
            if (_deck.TempoPercent != before)
            {
                // 手でテンポを動かしたら SYNC はやめる（マスターは SYNC を入れたままでよい）
                if (_isSyncOn && !_isMaster)
                {
                    IsSyncOn = false;
                }

                OnTempoChanged();
            }
        }
    }

    /// <summary>曲のキー（解析が無ければ null。移調する前）</summary>
    public MusicalKey? Key => _key;

    /// <summary>移調した後のキー（曲のキーが無ければ null）</summary>
    public MusicalKey? ShiftedKey => _key is null ? null : new MusicalKey(_key.Tonic + KeyShift, _key.IsMinor);

    /// <summary>移調（±12 半音）。キーの表示も変える</summary>
    public int KeyShift
    {
        get => _deck.KeyShift;
        set
        {
            int before = _deck.KeyShift;
            _deck.KeyShift = value;
            if (_deck.KeyShift != before)
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(KeyShiftText));
                OnPropertyChanged(nameof(ShiftedKey));
                UpdateKeyText();
            }
        }
    }

    /// <summary>移調の表示（例「±0」「+2」「-1」）</summary>
    public string KeyShiftText => KeyShift == 0 ? "±0" : KeyShift.ToString("+0;-0", CultureInfo.InvariantCulture);

    /// <summary>マスターのキーと相性が良いか（<see cref="TempoSync"/> が決める。マスター自身・キーが無いときは偽）</summary>
    public bool IsKeyCompatible
    {
        get => _isKeyCompatible;
        internal set => SetProperty(ref _isKeyCompatible, value);
    }

    /// <summary>キュー点の保存先（ライブラリ。無ければキュー点は曲を載せている間だけ持つ）</summary>
    public CueRepository? CueStore
    {
        get => _cueStore;
        set
        {
            if (_cueStore is not null)
            {
                _cueStore.Changed -= OnCuesChanged;
            }

            _cueStore = value;
            if (value is not null)
            {
                // 元に戻す・別のデッキからの書き換えも映す
                value.Changed += OnCuesChanged;
            }

            LoadCues();
        }
    }

    /// <summary>載っている曲のライブラリの ID（ライブラリから読み込んでいなければ null）</summary>
    public string? TrackId => _trackId;

    /// <summary>
    /// ライブラリの編集の入り口（あれば、ライブラリの曲のキュー点の削除を元に戻せるようにする。F-07）。
    /// <see cref="CueStore"/> と同じライブラリのものを渡す。
    /// </summary>
    public LibraryEditor? Editor { get; set; }

    /// <summary>ホットキュー（A〜H）</summary>
    public IReadOnlyList<HotCueViewModel> HotCues { get; }

    /// <summary>メモリーキューの位置（秒、早い順）</summary>
    public IReadOnlyList<double> MemoryCues
    {
        get => _memoryCues;
        private set => SetProperty(ref _memoryCues, value);
    }

    /// <summary>全体波形に描くキュー点（位置は 0〜1）</summary>
    public IReadOnlyList<CueMark> CueMarks { get; private set; } = [];

    /// <summary>ビートジャンプの拍の数（1・4・16）</summary>
    public int BeatJumpBeats => _beatJumpBeats;

    /// <summary>ビートジャンプの拍の数の表示</summary>
    public string BeatJumpText => _beatJumpBeats.ToString(CultureInfo.InvariantCulture);

    /// <summary>マスターのデッキか（<see cref="TempoSync"/> が決める）</summary>
    public bool IsMaster
    {
        get => _isMaster;
        internal set => SetProperty(ref _isMaster, value);
    }

    /// <summary>SYNC 中か（マスターの BPM と拍に合わせ続ける）</summary>
    public bool IsSyncOn
    {
        get => _isSyncOn;
        set
        {
            if (SetProperty(ref _isSyncOn, value))
            {
                if (!value)
                {
                    _deck.SyncBendPercent = 0;
                }

                SyncChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>ループ中か</summary>
    public bool IsLooping
    {
        get => _isLooping;
        private set
        {
            if (SetProperty(ref _isLooping, value))
            {
                RaiseDeckCommands();
            }
        }
    }

    /// <summary>自動ループの拍の数（1/4〜32）</summary>
    public double LoopBeats => _loopBeats;

    /// <summary>自動ループの拍の数の表示（1/4・1/2・1・2…）</summary>
    public string LoopBeatsText => BeatMath.FormatBeats(_loopBeats);

    /// <summary>ループの IN を押してまだ OUT を押していないか</summary>
    public bool IsLoopInSet => _pendingLoopIn is not null;

    /// <summary>ループの始めの位置（0〜1。ループ中でなければ 0）</summary>
    public double LoopStartProgress
    {
        get => _loopStartProgress;
        private set => SetProperty(ref _loopStartProgress, value);
    }

    /// <summary>ループの終わりの位置（0〜1。ループ中でなければ 0）</summary>
    public double LoopEndProgress
    {
        get => _loopEndProgress;
        private set => SetProperty(ref _loopEndProgress, value);
    }

    /// <summary>テンポの表示（例「+1.50%」）</summary>
    public string TempoText => FormatTempo(TempoPercent);

    /// <summary>テンポの幅（±%）</summary>
    public int TempoRange => _deck.TempoRange;

    /// <summary>テンポのスライダーの下端（-幅）</summary>
    public int TempoMinimum => -_deck.TempoRange;

    /// <summary>テンポの幅の表示（例「±10%」）</summary>
    public string TempoRangeText => $"±{TempoRange}%";

    /// <summary>キー固定（オンならテンポを変えても音程を保つ）</summary>
    public bool KeyLock
    {
        get => _deck.KeyLock;
        set
        {
            if (_deck.KeyLock != value)
            {
                _deck.KeyLock = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>読み込めなかった知らせ（無ければ null）</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>知らせを出しているか</summary>
    public bool HasError => _errorText is not null;

    /// <summary>再生／一時停止</summary>
    public RelayCommand PlayPauseCommand { get; }

    /// <summary>SYNC の入・切</summary>
    public RelayCommand ToggleSyncCommand { get; }

    /// <summary>メモリーキュー（今の位置に無ければ置き、あれば消す）</summary>
    public RelayCommand MemoryCueCommand { get; }

    /// <summary>前のメモリーキューへ移る</summary>
    public RelayCommand PreviousCueCommand { get; }

    /// <summary>次のメモリーキューへ移る</summary>
    public RelayCommand NextCueCommand { get; }

    /// <summary>ビートジャンプで戻る（解析済みの曲だけ）</summary>
    public RelayCommand BeatJumpBackCommand { get; }

    /// <summary>ビートジャンプで進む（解析済みの曲だけ）</summary>
    public RelayCommand BeatJumpForwardCommand { get; }

    /// <summary>ビートジャンプの拍の数を 1 → 4 → 16 と替える</summary>
    public RelayCommand CycleBeatJumpCommand { get; }

    /// <summary>半音上げる</summary>
    public RelayCommand KeyUpCommand { get; }

    /// <summary>半音下げる</summary>
    public RelayCommand KeyDownCommand { get; }

    /// <summary>移調を 0 に戻す</summary>
    public RelayCommand ResetKeyCommand { get; }

    /// <summary>マスターにする（曲と拍の線があるときだけ）</summary>
    public RelayCommand SetMasterCommand { get; }

    /// <summary>自動ループ（今の位置から <see cref="LoopBeats"/> 拍）の入・切。ループ中なら切る</summary>
    public RelayCommand AutoLoopCommand { get; }

    /// <summary>ループの拍の数を半分にする（ループ中ならループも縮める）</summary>
    public RelayCommand HalveLoopCommand { get; }

    /// <summary>ループの拍の数を倍にする（ループ中ならループも伸ばす）</summary>
    public RelayCommand DoubleLoopCommand { get; }

    /// <summary>手動ループの IN（拍の線があれば一番近い拍に揃える）</summary>
    public RelayCommand LoopInCommand { get; }

    /// <summary>手動ループの OUT（IN から今の位置までをループにする。ループ中なら終わりを動かす）</summary>
    public RelayCommand LoopOutCommand { get; }

    /// <summary>CUE を押した</summary>
    public RelayCommand CueDownCommand { get; }

    /// <summary>CUE を離した</summary>
    public RelayCommand CueUpCommand { get; }

    /// <summary>全体波形のクリックで移動（引数は 0〜1 の double）</summary>
    public RelayCommand SeekCommand { get; }

    /// <summary>ジョグを回した（引数は動かしたピクセル数の double。右回りが正）</summary>
    public RelayCommand JogCommand { get; }

    /// <summary>ジョグから手を離した</summary>
    public RelayCommand JogEndCommand { get; }

    /// <summary>キー固定の切り替え</summary>
    public RelayCommand ToggleKeyLockCommand { get; }

    /// <summary>テンポの幅を順に変える（6 → 10 → 16 → 50 → 6）</summary>
    public RelayCommand CycleTempoRangeCommand { get; }

    /// <summary>テンポを 0 に戻す</summary>
    public RelayCommand ResetTempoCommand { get; }

    /// <summary>ファイルを選んで読み込む</summary>
    public RelayCommand OpenFileCommand { get; }

    /// <summary>曲を下ろす</summary>
    public RelayCommand EjectCommand { get; }

    /// <summary>秒を「m:ss.f」にする（負は 0）。</summary>
    /// <param name="seconds">秒</param>
    public static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(seconds * 10) / 10));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";
    }

    /// <summary>テンポを「+1.50%」の形にする（0 は「0.00%」）。</summary>
    /// <param name="percent">%</param>
    public static string FormatTempo(double percent) =>
        percent.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// 曲を読み込む（ファイルを開く・ドラッグ・ライブラリから）。曲名を渡さなければファイル名を曲名にする。
    /// 読めなければ理由を 5 秒出す。
    /// </summary>
    /// <param name="path">ファイル</param>
    /// <param name="title">曲名</param>
    /// <param name="artist">アーティスト</param>
    /// <param name="trackId">ライブラリの曲の ID（キュー点を保存する。ライブラリの曲でなければ null）</param>
    public async Task LoadFileAsync(string path, string? title = null, string? artist = null, string? trackId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _pendingTrackId = trackId;
        _pendingTitle = string.IsNullOrEmpty(title) ? Path.GetFileNameWithoutExtension(path) : title;
        _pendingArtist = artist ?? string.Empty;
        _pendingPath = path;
        StemSet? stems = trackId is not null ? StemStore?.Get(trackId) : null;
        string? note = null;
        Task<LoadOutcome> loading;
        if (stems is not null && stems.AllFiles.All(File.Exists))
        {
            loading = _deck.LoadStemsAsync(StemFiles(stems));
        }
        else
        {
            note = stems is not null ? StemFilesMissingText : null;
            loading = _deck.LoadAsync(path);
        }

        foreach (StemPartViewModel part in StemParts)
        {
            part.Reset();
        }

        Refresh();
        var outcome = await loading;
        if (stems is not null && note is null && outcome.Status == LoadStatus.Failed)
        {
            // パートを読めなければ元の曲で鳴らす
            note = $"パートを読めないため、元の曲で鳴らします（{outcome.Error}）";
            outcome = await _deck.LoadAsync(path);
        }

        if (note is not null && outcome.Status == LoadStatus.Loaded)
        {
            ShowError(note);
        }
        switch (outcome.Status)
        {
            case LoadStatus.Busy:
                ShowError("再生中は読み込めません（止めてから読み込んでください）");
                break;
            case LoadStatus.Failed:
                ShowError($"読み込めませんでした（{outcome.Error}）");
                break;
            default:
                // 読み込めた（載せ替えは次の Refresh で表示）・次の読み込みで取りやめた
                break;
        }

        Refresh();
    }

    /// <summary>パートの組を、デッキに渡すパートごとのファイル（ボーカル・ドラム・ベース・その他の 4 個）にする。</summary>
    /// <param name="stems">パートの組</param>
    internal static IReadOnlyList<IReadOnlyList<string>?> StemFiles(StemSet stems)
    {
        var parts = new IReadOnlyList<string>?[StemAudio.PartCount];
        foreach (StemPart part in stems.Parts)
        {
            int index = StemPartKinds.IndexOf(part.Kind);
            if (index >= 0)
            {
                parts[index] = part.Files;
            }
        }

        return parts;
    }

    /// <summary>デッキの状態を読み直して表示を変える（画面が 60 回/秒で呼ぶ）。</summary>
    public void Refresh()
    {
        State = _deck.State;
        var track = _deck.Track;
        if (!ReferenceEquals(track, _shownTrack))
        {
            // 曲が替わった。波形を作り直し、読み込みを頼んだときの曲名を付ける（BPM・キーは解析が入れる）
            _shownTrack = track;
            Peaks = track?.BuildOverview(OverviewBins) ?? [];
            ApplyAnalysis(null);
            _currentTitle = _pendingTitle ?? string.Empty;
            _currentArtist = _pendingArtist ?? string.Empty;
            TrackPath = track is null ? null : _pendingPath;
            _trackId = track is null ? null : _pendingTrackId;
            _localCues = [];
            LoadCues();
            TrackDuration = track?.DurationSeconds ?? 0;
            HasStems = track?.HasStems ?? false;
            foreach (StemPartViewModel part in StemParts)
            {
                part.IsAvailable = track?.Stems?.HasPart(part.Index) ?? false;
            }

            _startedThisTrack = false;
            TrackChanged?.Invoke(this, EventArgs.Empty);
        }

        // 再生中なら曲は載っている（DeckPlayer は曲が無いと再生しない）
        if (State == DeckState.Playing && !_startedThisTrack)
        {
            _startedThisTrack = true;
            TrackStarted?.Invoke(this, EventArgs.Empty);
        }

        if (State == DeckState.Loading)
        {
            TrackTitle = LoadingText;
            Artist = string.Empty;
        }
        else if (track is null)
        {
            TrackTitle = NoTrackText;
            Artist = string.Empty;
        }
        else
        {
            TrackTitle = _currentTitle;
            Artist = _currentArtist;
        }

        double duration = _deck.DurationSeconds;
        double position = _deck.PositionSeconds;
        ElapsedText = FormatTime(position);
        RemainingText = "-" + FormatTime(duration - position);
        Progress = duration > 0 ? position / duration : 0;
        CueProgress = duration > 0 ? _deck.CuePointSeconds / duration : 0;
        IsLooping = _deck.IsLooping;
        // ループ中なら曲があるので長さは 0 より大きい
        LoopStartProgress = IsLooping ? _deck.LoopInSeconds / duration : 0;
        LoopEndProgress = IsLooping ? _deck.LoopOutSeconds / duration : 0;
        JogAngle = position / 1.8 * 360 % 360;

        // 再生中のジョグの揺らしは、手を止めると少しずつ戻る
        _deck.BendPercent *= JogBendDecay;

        if (_errorText is not null && _time.GetUtcNow() >= _errorUntil)
        {
            ErrorText = null;
        }
    }

    /// <summary>
    /// SYNC でテンポを合わせる（<see cref="TempoSync"/> から）。幅に入らなければ幅を広げる。手で動かしたことにはしない。
    /// </summary>
    /// <param name="percent">テンポ（%）</param>
    /// <param name="range">テンポが入る一番狭い幅（±%）</param>
    internal void ApplySyncTempo(double percent, int range)
    {
        if (range > _deck.TempoRange)
        {
            _deck.TempoRange = range;
            OnTempoRangeChanged();
        }

        double before = _deck.TempoPercent;
        _deck.TempoPercent = percent;
        if (_deck.TempoPercent != before)
        {
            OnTempoChanged();
        }
    }

    private void ToggleAutoLoop()
    {
        if (_deck.IsLooping)
        {
            _deck.ExitLoop();
            return;
        }

        // 実行できるのは曲と拍の線があるときだけ（CanExecute で確かめ済み）
        var grid = _grid!;
        double start = BeatMath.LoopStart(grid, _deck.PositionSeconds, _loopBeats);
        _deck.SetLoop(start, start + (_loopBeats * grid.BeatSeconds));
    }

    private void ResizeLoop(double factor)
    {
        double beats = Math.Clamp(_loopBeats * factor, BeatMath.MinLoopBeats, BeatMath.MaxLoopBeats);
        if (beats == _loopBeats)
        {
            // 端まで来ていれば何もしない
            return;
        }

        _loopBeats = beats;
        OnPropertyChanged(nameof(LoopBeats));
        OnPropertyChanged(nameof(LoopBeatsText));
        if (_deck.IsLooping)
        {
            double loopIn = _deck.LoopInSeconds;
            _deck.SetLoop(loopIn, loopIn + ((_deck.LoopOutSeconds - loopIn) * factor));
        }
    }

    private void SetLoopIn()
    {
        _pendingLoopIn = Snap(_deck.PositionSeconds);
        OnPropertyChanged(nameof(IsLoopInSet));
        LoopOutCommand.RaiseCanExecuteChanged();
    }

    private void SetLoopOut()
    {
        double loopIn = _pendingLoopIn ?? _deck.LoopInSeconds;
        double loopOut = Snap(_deck.PositionSeconds);
        if (loopOut - loopIn < DeckPlayer.MinLoopSeconds && _grid is not null)
        {
            // 拍に揃えたら IN と同じ（または前）になった。1 拍のループにする
            loopOut = loopIn + _grid.BeatSeconds;
        }

        _deck.SetLoop(loopIn, loopOut);
        _pendingLoopIn = null;
        OnPropertyChanged(nameof(IsLoopInSet));
    }

    /// <summary>拍の線があれば一番近い拍の位置に揃える。</summary>
    private double Snap(double seconds) => _grid is null ? seconds : Math.Max(0, _grid.NearestBeatTime(seconds));

    /// <summary>キーの表示を、移調した後のキーと表記で作り直す。</summary>
    private void UpdateKeyText() =>
        KeyText = ShiftedKey is MusicalKey k ? k.Format(KeyNotation) + (KeyShift == 0 ? string.Empty : $"（{KeyShiftText}）") : NoValueText;

    /// <summary>キュー点を読み直す（ライブラリの曲ならライブラリから、そうでなければ手元の分）。</summary>
    private void LoadCues()
    {
        _cues = _cueStore is not null && _trackId is not null ? _cueStore.Cues(_trackId) : [.. _localCues];
        foreach (var hot in HotCues)
        {
            hot.Position = _cues.FirstOrDefault(c => c.Kind == CueKind.Hot && c.Slot == hot.Slot)?.PositionSeconds;
        }

        MemoryCues = [.. _cues.Where(c => c.Kind == CueKind.Memory).Select(c => c.PositionSeconds).Order()];
        double duration = _deck.DurationSeconds;
        CueMarks = duration > 0
            ? [.. _cues.Select(c => new CueMark(c.PositionSeconds / duration, c.Kind == CueKind.Hot ? c.Color : -1))]
            : [];
        OnPropertyChanged(nameof(CueMarks));
    }

    /// <summary>ライブラリのキュー点が変わった（載っている曲の分だけ読み直す）。</summary>
    private void OnCuesChanged(object? sender, string trackId)
    {
        if (trackId == _trackId)
        {
            LoadCues();
        }
    }

    /// <summary>ライブラリの曲ならライブラリへ、そうでなければ手元へ書く。</summary>
    private void EditCues(Action<CueRepository, string> stored, Action<List<CuePoint>> local)
    {
        if (_cueStore is not null && _trackId is not null)
        {
            stored(_cueStore, _trackId);
        }
        else
        {
            local(_localCues);
        }

        LoadCues();
    }

    /// <summary>ライブラリのキュー点を消す（編集の入り口があれば元に戻せる形で）。</summary>
    private void DeleteStoredCue(CueRepository store, int id)
    {
        if (Editor is not null)
        {
            Editor.DeleteCue(id);
        }
        else
        {
            store.Delete(id);
        }
    }

    private void PressHotCue(HotCueViewModel hot)
    {
        if (_deck.Track is null)
        {
            return;
        }

        if (hot.Position is double at)
        {
            // 置いてあればその位置から再生（止まっていれば鳴らし始める）
            _deck.Seek(at);
            if (_deck.State != DeckState.Playing)
            {
                _deck.PlayPause();
            }

            return;
        }

        double now = _deck.PositionSeconds;
        EditCues(
            (store, id) => store.SetHotCue(id, hot.Slot, now),
            list => list.Add(new CuePoint { Kind = CueKind.Hot, Slot = hot.Slot, Color = hot.Color, PositionSeconds = now }));
    }

    private void DeleteHotCue(HotCueViewModel hot)
    {
        // 消せるのは置いてあるときだけ（CanExecute で確かめ済み）
        var cue = _cues.First(c => c.Kind == CueKind.Hot && c.Slot == hot.Slot);
        EditCues((store, _) => DeleteStoredCue(store, cue.Id), list => list.Remove(cue));
    }

    private void ToggleMemoryCue()
    {
        double now = _deck.PositionSeconds;
        var near = _cues.FirstOrDefault(c => c.Kind == CueKind.Memory && Math.Abs(c.PositionSeconds - now) <= MemoryCueTolerance);
        if (near is not null)
        {
            EditCues((store, _) => DeleteStoredCue(store, near.Id), list => list.Remove(near));
        }
        else
        {
            EditCues(
                (store, id) => store.AddMemoryCue(id, now),
                list => list.Add(new CuePoint { Kind = CueKind.Memory, PositionSeconds = now }));
        }
    }

    /// <summary>前（-1）・次（+1）のメモリーキューへ移る（無ければ何もしない。再生・停止はそのまま）。</summary>
    private void JumpToMemoryCue(int direction)
    {
        double now = _deck.PositionSeconds;
        double? target = direction < 0
            ? _memoryCues.Where(p => p < now - MemoryCueTolerance).Select(p => (double?)p).LastOrDefault()
            : _memoryCues.Where(p => p > now + MemoryCueTolerance).Select(p => (double?)p).FirstOrDefault();
        if (target is double t)
        {
            _deck.Seek(t);
        }
    }

    private void BeatJump(int direction)
    {
        // 実行できるのは曲と拍の線があるときだけ（CanExecute で確かめ済み）
        double delta = direction * _beatJumpBeats * _grid!.BeatSeconds;
        if (_deck.IsLooping)
        {
            // ループ中はループごと動かす（移動先がループの中に入るので、ループは続く）
            _deck.SetLoop(_deck.LoopInSeconds + delta, _deck.LoopOutSeconds + delta);
        }

        _deck.Seek(Math.Max(0, _deck.PositionSeconds + delta));
    }

    private void CycleBeatJump()
    {
        int next = (BeatJumpSizes.ToList().IndexOf(_beatJumpBeats) + 1) % BeatJumpSizes.Count;
        _beatJumpBeats = BeatJumpSizes[next];
        OnPropertyChanged(nameof(BeatJumpBeats));
        OnPropertyChanged(nameof(BeatJumpText));
    }

    private void RaiseDeckCommands()
    {
        SetMasterCommand.RaiseCanExecuteChanged();
        AutoLoopCommand.RaiseCanExecuteChanged();
        LoopInCommand.RaiseCanExecuteChanged();
        LoopOutCommand.RaiseCanExecuteChanged();
        MemoryCueCommand.RaiseCanExecuteChanged();
        PreviousCueCommand.RaiseCanExecuteChanged();
        NextCueCommand.RaiseCanExecuteChanged();
        BeatJumpBackCommand.RaiseCanExecuteChanged();
        BeatJumpForwardCommand.RaiseCanExecuteChanged();
    }


    private void Jog(double pixels)
    {
        if (_deck.State is DeckState.Playing or DeckState.CuePreview)
        {
            _deck.BendPercent = pixels * JogBendPerPixel;
        }
        else
        {
            _deck.Nudge(pixels * JogSecondsPerPixel);
        }
    }

    private void CycleTempoRange()
    {
        var ranges = DeckPlayer.TempoRanges;
        int next = (ranges.ToList().IndexOf(_deck.TempoRange) + 1) % ranges.Count;
        double before = _deck.TempoPercent;
        _deck.TempoRange = ranges[next];
        OnTempoRangeChanged();
        if (_deck.TempoPercent != before)
        {
            OnTempoChanged();
        }
    }

    private void OnTempoRangeChanged()
    {
        OnPropertyChanged(nameof(TempoRange));
        OnPropertyChanged(nameof(TempoMinimum));
        OnPropertyChanged(nameof(TempoRangeText));
    }

    private void OnTempoChanged()
    {
        OnPropertyChanged(nameof(TempoPercent));
        OnPropertyChanged(nameof(TempoText));
        OnPropertyChanged(nameof(BpmText));
    }

    private async Task OpenFileAsync()
    {
        var picker = _picker();
        string? path = picker is null ? null : await picker.PickAudioFileAsync($"デッキ {Number} に読み込む曲");
        if (path is not null)
        {
            await LoadFileAsync(path);
        }
    }

    private void ShowError(string message)
    {
        ErrorText = message;
        _errorUntil = _time.GetUtcNow() + ErrorDuration;
    }
}
