using System.ComponentModel;
using System.Globalization;
using Dj1.Engine.Recording;
using Dj1.P1Link.Locating;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Recording;

/// <summary>曲目の 1 行の表示。</summary>
/// <param name="TimeText">録音の中の時刻（「05:48」、1 時間を超える録音では「1:05:48」）</param>
/// <param name="Text">「アーティスト - 曲名」（アーティストが不明なら曲名だけ）</param>
public sealed record TracklistRow(string TimeText, string Text);

/// <summary>
/// 録音の保存（W-05、画面遷移図 6章）。名前・保存先を決めて保存し（WAV と曲目リスト .cue・.txt）、望めば P1 の録音・エフェクトで開く（L-04）。
/// 破棄は確かめてから消す。窓を×で閉じたときは、録音を失わないよう今の名前で保存する（<see cref="CloseWithoutChoice"/>）。
/// </summary>
public sealed class RecordingSaveViewModel : ObservableObject
{
    /// <summary>破棄の確認の題</summary>
    public const string DiscardTitle = "録音の破棄";

    /// <summary>破棄の確認の文</summary>
    public const string DiscardMessage = "この録音を消します。元に戻せません。よろしいですか？";

    private readonly RecordingResult _recording;
    private readonly IReadOnlyList<TracklistEntry> _entries;
    private readonly string _defaultName;
    private string _name;
    private string _folder;
    private bool _openInP1;
    private bool _isDone;
    private bool _isSaved;
    private string? _errorText;
    private IReadOnlyList<string> _savedFiles = [];

    /// <summary>作成する。</summary>
    /// <param name="recording">録音の結果（仮の名前のファイル）</param>
    /// <param name="entries">曲目</param>
    /// <param name="defaultName">名前の既定（空にされたときもこれを使う）</param>
    /// <param name="folder">保存先の既定</param>
    public RecordingSaveViewModel(RecordingResult recording, IReadOnlyList<TracklistEntry> entries, string defaultName, string folder)
    {
        _recording = recording ?? throw new ArgumentNullException(nameof(recording));
        _entries = entries ?? throw new ArgumentNullException(nameof(entries));
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultName);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _defaultName = defaultName;
        _name = defaultName;
        _folder = folder;
        bool hours = entries.Any(e => e.Start >= TimeSpan.FromHours(1));
        Tracklist = [.. entries.Select(e => new TracklistRow(FormatTime(e.Start, hours), e.Artist.Length > 0 ? $"{e.Artist} - {e.Title}" : e.Title))];
        SaveCommand = new RelayCommand(() => _ = SaveAsync(), () => !IsDone);
        DiscardCommand = new RelayCommand(() => _ = DiscardAsync(), () => !IsDone);
        PickFolderCommand = new RelayCommand(() => _ = PickFolderAsync(), () => !IsDone && PickFolder is not null);
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>窓を閉じてよいとき。</summary>
    public event EventHandler? CloseRequested;

    /// <summary>保存先を選ぶ窓を出す処理（null なら選べない）</summary>
    public Func<Task<string?>>? PickFolder { get; init; }

    /// <summary>はい／いいえで聞く処理（null なら確かめずに消す。テスト用）</summary>
    public Func<string, string, Task<bool>>? Confirm { get; init; }

    /// <summary>P1 を起動する部品（null なら「P1 で開く」は灰色）</summary>
    public P1Launcher? P1 { get; init; }

    /// <summary>録音のファイルを消す処理（テストで失敗を起こすために差し替える）</summary>
    internal Action<RecordingResult> DiscardFiles { get; init; } = RecordingFiles.Discard;

    /// <summary>名前（ファイル名。使えない文字は保存のときに「_」にする）</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value ?? string.Empty);
    }

    /// <summary>保存先</summary>
    public string Folder
    {
        get => _folder;
        private set => SetProperty(ref _folder, value);
    }

    /// <summary>形式と長さ・大きさ（「WAV 48 kHz / 24 bit（58:12・約 1.0 GB）＋ 曲目リスト（.cue と .txt）」）</summary>
    public string FormatText =>
        $"WAV 48 kHz / 24 bit（{FormatTime(_recording.Duration, _recording.Duration >= TimeSpan.FromHours(1))}・{FormatSize(_recording.Duration)}）＋ 曲目リスト（.cue と .txt）";

    /// <summary>ファイルが分かれたときの説明（分かれていなければ null）</summary>
    public string? SplitText => _recording.Files.Count > 1
        ? string.Create(CultureInfo.InvariantCulture, $"長い録音のため {_recording.Files.Count} つのファイルに分かれています（「名前 (2).wav」…）")
        : null;

    /// <summary>録音の途中の問題（書けなくなった・音が欠けた。なければ null）</summary>
    public string? WarningText
    {
        get
        {
            var parts = new List<string>();
            if (_recording.Failure is not null)
            {
                parts.Add($"途中で書けなくなったため、そこまでの録音です（{_recording.Failure.Message}）");
            }

            if (_recording.DroppedFrames > 0)
            {
                double seconds = _recording.DroppedFrames / (double)MixWavWriter.SampleRate;
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"書き込みが追いつかず、合わせて {seconds:0.0} 秒の音が欠けています"));
            }

            return parts.Count == 0 ? null : string.Join("。", parts) + "。";
        }
    }

    /// <summary>曲目（30 秒以上鳴った曲）</summary>
    public IReadOnlyList<TracklistRow> Tracklist { get; }

    /// <summary>曲目があるか</summary>
    public bool HasTracklist => Tracklist.Count > 0;

    /// <summary>保存したら P1 で開くか（P1 が見つからなければ選べない）</summary>
    public bool OpenInP1
    {
        get => _openInP1 && CanOpenInP1;
        set => SetProperty(ref _openInP1, value);
    }

    /// <summary>P1 で開けるか（P1 が見つかったか）</summary>
    public bool CanOpenInP1 => P1?.FindExecutable() is not null;

    /// <summary>P1 で開けない理由（開けるなら null）</summary>
    public string? P1UnavailableText => CanOpenInP1 ? null : P1Launcher.NotFoundText;

    /// <summary>保存・破棄が終わったか（もう押せない）</summary>
    public bool IsDone
    {
        get => _isDone;
        private set
        {
            // 偽から真へ 1 回だけ変わる
            SetProperty(ref _isDone, value);
            SaveCommand.RaiseCanExecuteChanged();
            DiscardCommand.RaiseCanExecuteChanged();
            PickFolderCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>保存したか</summary>
    public bool IsSaved
    {
        get => _isSaved;
        private set => SetProperty(ref _isSaved, value);
    }

    /// <summary>保存した WAV（書いた順）</summary>
    public IReadOnlyList<string> SavedFiles => _savedFiles;

    /// <summary>失敗の文（なければ null）</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>保存する</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>破棄する（確かめてから）</summary>
    public RelayCommand DiscardCommand { get; }

    /// <summary>保存先を選ぶ</summary>
    public RelayCommand PickFolderCommand { get; }

    /// <summary>閉じる（保存の後、P1 を開けなかったとき）</summary>
    public RelayCommand CloseCommand { get; }

    /// <summary>
    /// 保存する。望めば P1 の録音・エフェクトで開く。うまくいけば窓を閉じる。
    /// </summary>
    /// <returns>保存できたら true</returns>
    public Task<bool> SaveAsync()
    {
        if (!SaveQuietly())
        {
            return Task.FromResult(false);
        }

        if (OpenInP1 && _savedFiles.Count > 0)
        {
            try
            {
                if (!P1!.Open(_savedFiles[0], P1OpenTarget.Recorder))
                {
                    ErrorText = $"保存しました。{P1Launcher.NotFoundText}";
                    return Task.FromResult(true);
                }
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
            {
                ErrorText = $"保存しました。P1 を起動できませんでした（{ex.Message}）";
                return Task.FromResult(true);
            }
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(true);
    }

    /// <summary>
    /// 今の名前・保存先で保存する（窓は閉じない。終了のときにも使う）。失敗したら <see cref="ErrorText"/> に理由を入れる。
    /// </summary>
    /// <returns>保存できた（もう保存していた）なら true。破棄した後・失敗なら false</returns>
    public bool SaveQuietly()
    {
        if (IsSaved)
        {
            return true;
        }

        if (IsDone)
        {
            return false;
        }

        try
        {
            string name = RecordingFiles.Sanitize(Name) ?? _defaultName;
            var moved = RecordingFiles.MoveTo(_recording, Folder, name);
            if (moved.Files.Count > 0)
            {
                MixTracklistWriter.Write(moved, name, _entries);
            }

            _savedFiles = moved.Files;
            ErrorText = null;
            IsSaved = true;
            IsDone = true;
            OnPropertyChanged(nameof(SavedFiles));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = $"保存できませんでした（{ex.Message}）。保存先を変えてもう一度お試しください。";
            return false;
        }
    }

    /// <summary>
    /// 窓を×で閉じたとき。保存も破棄もしていなければ、録音を失わないよう今の名前で保存する。
    /// </summary>
    public void CloseWithoutChoice() => SaveQuietly();

    /// <summary>
    /// 破棄する（確かめてから消す）。消したら窓を閉じる。
    /// </summary>
    /// <returns>消したら true</returns>
    public async Task<bool> DiscardAsync()
    {
        if (IsDone)
        {
            return false;
        }

        if (Confirm is not null && !await Confirm(DiscardTitle, DiscardMessage))
        {
            return false;
        }

        try
        {
            DiscardFiles(_recording);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = $"消せませんでした（{ex.Message}）";
            return false;
        }

        IsDone = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>保存先を選び直す（選ばなければそのまま）。</summary>
    public async Task PickFolderAsync()
    {
        string? picked = await PickFolder!();
        if (!string.IsNullOrWhiteSpace(picked))
        {
            Folder = picked;
        }
    }

    /// <summary>時刻の表示（分:秒、または時:分:秒）。</summary>
    internal static string FormatTime(TimeSpan time, bool hours) => hours
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
        : string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalMinutes:00}:{time.Seconds:00}");

    /// <summary>大きさのおおよそ（「約 1.0 GB」「約 52 MB」）。</summary>
    internal static string FormatSize(TimeSpan duration)
    {
        double bytes = duration.TotalSeconds * MixWavWriter.BytesPerSecond;
        return bytes >= 1_000_000_000
            ? string.Create(CultureInfo.InvariantCulture, $"約 {bytes / 1_000_000_000:0.0} GB")
            : string.Create(CultureInfo.InvariantCulture, $"約 {Math.Max(1, Math.Round(bytes / 1_000_000)):0} MB");
    }
}
