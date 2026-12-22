using System.Globalization;
using Dj1.Engine.Mixing;
using Dj1.Engine.Recording;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Recording;

/// <summary>
/// 上部バーの録音（F-53、画面遷移図 6章）。録音ボタンで始め・止め、録音中は経過時間を出す。
/// 止めたら <see cref="Finished"/> で「録音の保存」（W-05）の中身を渡す。書けなくなったときも同じく止めて渡す（書けた分は保存できる）。
/// 曲目は画面の更新（<see cref="Refresh"/>）ごとに全デッキの様子を <see cref="TracklistBuilder"/> へ渡して作る。UI スレッドから使う。
/// </summary>
public sealed class MixRecordingViewModel : ObservableObject
{
    /// <summary>始められなかったときの文の頭</summary>
    public const string StartFailedText = "録音を始められませんでした";

    /// <summary>途中で書けなくなったときの文の頭</summary>
    public const string StoppedText = "録音を続けられなくなりました";

    private readonly DjMixer _mixer;
    private readonly IReadOnlyList<DeckSlotViewModel> _decks;
    private readonly Func<string, string, MixRecorder> _createRecorder;
    private readonly Func<string> _folder;
    private readonly TimeProvider _time;
    private MixRecorder? _recorder;
    private TracklistBuilder? _tracklist;
    private DateTime _startedAt;
    private string _elapsedText = FormatElapsed(TimeSpan.Zero);

    /// <summary>作成する。</summary>
    /// <param name="mixer">ミキサー（録音の口をつなぐ・チャンネルの音量を見る）</param>
    /// <param name="decks">デッキ 1〜4（デッキ n はチャンネル n）</param>
    /// <param name="createRecorder">録音を作る処理（フォルダ・仮の名前）。本物は <see cref="MixRecorder"/> をそのまま作る</param>
    /// <param name="folder">録音中のファイルを置くフォルダ（既定の保存先）</param>
    /// <param name="time">時刻（既定の名前に使う）</param>
    public MixRecordingViewModel(DjMixer mixer, IReadOnlyList<DeckSlotViewModel> decks, Func<string, string, MixRecorder> createRecorder, Func<string> folder, TimeProvider time)
    {
        _mixer = mixer ?? throw new ArgumentNullException(nameof(mixer));
        _decks = decks ?? throw new ArgumentNullException(nameof(decks));
        _createRecorder = createRecorder ?? throw new ArgumentNullException(nameof(createRecorder));
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        ToggleCommand = new RelayCommand(Toggle);
    }

    /// <summary>録音を止めたとき（保存の画面の中身）。</summary>
    public event EventHandler<RecordingSaveViewModel>? Finished;

    /// <summary>始められなかった・続けられなくなったときの文（上部バーのお知らせへ）。</summary>
    public event EventHandler<string>? Problem;

    /// <summary>保存先を選ぶ窓を出す処理（保存の画面へ渡す。null なら選べない）</summary>
    public Func<Task<string?>>? PickFolder { get; init; }

    /// <summary>はい／いいえで聞く処理（保存の画面の破棄の確認へ渡す）</summary>
    public Func<string, string, Task<bool>>? Confirm { get; init; }

    /// <summary>P1 を起動する部品（保存の画面の「P1 で開く」へ渡す。null なら灰色）</summary>
    public Dj1.P1Link.Locating.P1Launcher? P1 { get; init; }

    /// <summary>録音中か</summary>
    public bool IsRecording => _recorder is not null;

    /// <summary>経過時間（「0:00:00」）</summary>
    public string ElapsedText
    {
        get => _elapsedText;
        private set => SetProperty(ref _elapsedText, value);
    }

    /// <summary>録音ボタンの説明（ツールチップ・読み上げ）</summary>
    public string ButtonText => IsRecording ? "録音を止める" : "録音を始める（マスターの音を WAV に保存）";

    /// <summary>録音を始める・止める</summary>
    public RelayCommand ToggleCommand { get; }

    /// <summary>経過時間の表示（時:分:秒）。</summary>
    /// <param name="elapsed">経過時間</param>
    public static string FormatElapsed(TimeSpan elapsed) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}");

    /// <summary>
    /// 画面の更新ごとに呼ぶ。録音中なら経過時間と曲目を進め、書けなくなっていれば止めて保存の画面を出す。
    /// </summary>
    public void Refresh()
    {
        if (_recorder is null)
        {
            return;
        }

        TimeSpan at = _recorder.Elapsed;
        ElapsedText = FormatElapsed(at);
        _tracklist!.Update(at, CurrentDecks());
        if (!_recorder.IsRecording)
        {
            // 録音中に受け付けをやめるのは書けなくなったときだけ（理由は必ずある）
            var result = Finish();
            var save = CreateSave(result);
            Problem?.Invoke(this, $"{StoppedText}（{result.Failure!.Message}）。ここまでの録音は保存できます。");
            Finished?.Invoke(this, save);
        }
    }

    /// <summary>
    /// アプリを終わるときに録音中なら止め、既定の名前で既定のフォルダに保存する（保存の画面は出さない）。
    /// </summary>
    /// <returns>保存した WAV（録音していなければ null）</returns>
    public string? StopForExit()
    {
        if (_recorder is null)
        {
            return null;
        }

        var save = CreateSave(Finish());
        return save.SaveQuietly() ? save.SavedFiles[0] : null;
    }

    private void Toggle()
    {
        if (_recorder is null)
        {
            Start();
            return;
        }

        Refresh();
        if (_recorder is null)
        {
            // 書けなくなって止まっていた（Refresh が保存の画面を出した）
            return;
        }

        // 知らせる先が無くても止める（?.Invoke の引数は知らせる先があるときしか評価されない）
        var save = CreateSave(Finish());
        Finished?.Invoke(this, save);
    }

    private void Start()
    {
        _startedAt = _time.GetLocalNow().DateTime;
        var recorder = _createRecorder(_folder(), RecordingFiles.TemporaryName(_startedAt));
        try
        {
            recorder.Start();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            recorder.Dispose();
            Problem?.Invoke(this, $"{StartFailedText}（{ex.Message}）");
            return;
        }

        _recorder = recorder;
        _tracklist = new TracklistBuilder();
        _tracklist.Update(TimeSpan.Zero, CurrentDecks());
        _mixer.MasterTap = recorder;
        ElapsedText = FormatElapsed(TimeSpan.Zero);
        RaiseState();
    }

    private RecordingResult Finish()
    {
        var recorder = _recorder!;
        _mixer.MasterTap = null;
        var result = recorder.Stop();
        _tracklist!.Update(result.Duration, CurrentDecks());
        _recorder = null;
        RaiseState();
        return result;
    }

    private RecordingSaveViewModel CreateSave(RecordingResult result) =>
        new(result, _tracklist!.Entries(), RecordingFiles.DefaultName(_startedAt), _folder())
        {
            PickFolder = PickFolder,
            Confirm = Confirm,
            P1 = P1,
        };

    private IEnumerable<DeckPlayState> CurrentDecks()
    {
        for (int i = 0; i < _decks.Count; i++)
        {
            var deck = _decks[i];
            var channel = _mixer.Channels[i];
            bool audible = (deck.IsPlaying || deck.IsCuePreview) && channel.Volume > 0f && _mixer.Crossfader.GainFor(channel.Side) > 0f;
            yield return new DeckPlayState(deck.Number, deck.HasTrack ? deck.TrackPath : null, deck.TrackTitle, deck.Artist, audible);
        }
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(ButtonText));
    }
}
