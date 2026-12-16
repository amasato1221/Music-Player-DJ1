using System.Globalization;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// デッキ 1 台分の欄（F-11〜F-16。詳細設計書 7 章の DeckViewModel）。曲名・時間・全体波形・ジョグ・PLAY/CUE・テンポ・キー固定。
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

    private readonly DeckPlayer _deck;
    private readonly TimeProvider _time;
    private readonly Func<IAudioFilePicker?> _picker;
    private bool _isVisible;
    private DeckState _state;
    private TrackAudio? _shownTrack;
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
    }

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
        KeyText = done ? result!.Key?.Format(KeyNotation) ?? NoValueText : NoValueText;
        Grid = done ? result!.Grid : null;
        BandWaveform = done ? result!.Waveform : null;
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
                OnTempoChanged();
            }
        }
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
    public async Task LoadFileAsync(string path, string? title = null, string? artist = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _pendingTitle = string.IsNullOrEmpty(title) ? Path.GetFileNameWithoutExtension(path) : title;
        _pendingArtist = artist ?? string.Empty;
        _pendingPath = path;
        var loading = _deck.LoadAsync(path);
        Refresh();
        var outcome = await loading;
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
            TrackDuration = track?.DurationSeconds ?? 0;
            TrackChanged?.Invoke(this, EventArgs.Empty);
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
        JogAngle = position / 1.8 * 360 % 360;

        // 再生中のジョグの揺らしは、手を止めると少しずつ戻る
        _deck.BendPercent *= JogBendDecay;

        if (_errorText is not null && _time.GetUtcNow() >= _errorUntil)
        {
            ErrorText = null;
        }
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
        OnPropertyChanged(nameof(TempoRange));
        OnPropertyChanged(nameof(TempoMinimum));
        OnPropertyChanged(nameof(TempoRangeText));
        if (_deck.TempoPercent != before)
        {
            OnTempoChanged();
        }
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
