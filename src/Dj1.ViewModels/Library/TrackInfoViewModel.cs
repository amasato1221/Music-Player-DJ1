using System.Globalization;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Library;

/// <summary>解析の結果の値（曲の情報の画面の「解析の値に戻す」と、最初の拍の初期値に使う）。</summary>
/// <param name="Bpm">BPM（不明なら null）</param>
/// <param name="FirstBeatSec">最初の拍の位置（秒。不明なら null）</param>
/// <param name="Key">キーの名前（例 "Am"。不明なら null）</param>
public sealed record AnalyzedValues(double? Bpm, double? FirstBeatSec, string? Key);

/// <summary>キーの選択肢（名前が null なら「不明」）。</summary>
/// <param name="Name">キーの名前（例 "Am"）</param>
/// <param name="Text">表示（設定の表記）</param>
public sealed record KeyChoice(string? Name, string Text)
{
    /// <inheritdoc />
    public override string ToString() => Text;
}

/// <summary>
/// 曲の情報の画面（W-04、F-47）の中身。タグ・評価・BPM・拍の位置・キーを直し、<see cref="TryBuild"/> で書き込む値を作る。
/// BPM か拍の位置を変えると「BPM と拍の手直し」、キーを選び直すと「キーの手直し」の印を付ける。「解析の値に戻す」で印を外す。
/// </summary>
public sealed class TrackInfoViewModel : ObservableObject
{
    /// <summary>キーが不明のときの表示</summary>
    public const string UnknownKeyText = "不明";

    private readonly LibraryTrack _track;
    private readonly AnalyzedValues? _analyzed;
    private readonly Func<double?>? _playhead;
    private readonly TapTempo _tap;
    private string _title;
    private string _artist;
    private string _album;
    private string _genre;
    private int _rating;
    private string _bpmText;
    private string _firstBeatText;
    private KeyChoice _selectedKey;
    private bool _gridEdited;
    private bool _keyEdited;
    private string _errorText = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="track">曲</param>
    /// <param name="analyzed">解析の結果（まだなら null）</param>
    /// <param name="playhead">その曲を載せているデッキの今の位置（秒）を返す処理（載っていなければ null を返す。処理が null なら使わない）</param>
    /// <param name="notation">キーの表記</param>
    /// <param name="time">時刻（TAP に使う。テストで差し替える）</param>
    public TrackInfoViewModel(LibraryTrack track, AnalyzedValues? analyzed, Func<double?>? playhead, KeyNotation notation, TimeProvider? time = null)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _analyzed = analyzed;
        _playhead = playhead;
        _tap = new TapTempo(time);
        _title = track.Title;
        _artist = track.Artist;
        _album = track.Album;
        _genre = track.Genre;
        _rating = Math.Clamp(track.Rating, 0, 5);
        _bpmText = FormatBpm(track.Bpm);
        _firstBeatText = FormatSeconds(track.BeatGridEdited ? track.FirstBeatSec : analyzed?.FirstBeatSec);
        _gridEdited = track.BeatGridEdited;
        _keyEdited = track.KeyEdited;

        KeyChoices =
        [
            new KeyChoice(null, UnknownKeyText),
            .. Enumerable.Range(0, 24).Select(i => new MusicalKey(i % 12, i >= 12)).Select(k => new KeyChoice(k.Name, k.Format(notation))),
        ];
        _selectedKey = FindKey(track.Key);

        DoubleBpmCommand = new RelayCommand(() => ChangeBpm(BeatGridEditing.Double, "倍にすると 300 を超えます"));
        HalfBpmCommand = new RelayCommand(() => ChangeBpm(BeatGridEditing.Half, "半分にすると 30 を下回ります"));
        TapCommand = new RelayCommand(Tap);
        ShiftCommand = new RelayCommand(p => Shift(p), p => ParseMilliseconds(p) is not null);
        AlignToPlayheadCommand = new RelayCommand(AlignToPlayhead, () => CanAlignToPlayhead);
        ResetToAnalysisCommand = new RelayCommand(ResetToAnalysis, () => _analyzed is not null);
    }

    /// <summary>窓の題（曲名）</summary>
    public string WindowTitle => $"曲の情報 — {_track.Title}";

    /// <summary>曲ファイルの場所（表示だけ）</summary>
    public string Path => _track.Path;

    /// <summary>曲の長さの表示（表示だけ）</summary>
    public string DurationText => TimeSpan.FromSeconds(Math.Max(0, _track.DurationSec)).ToString(@"m\:ss", CultureInfo.InvariantCulture);

    /// <summary>曲名</summary>
    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value ?? string.Empty);
    }

    /// <summary>アーティスト</summary>
    public string Artist
    {
        get => _artist;
        set => SetProperty(ref _artist, value ?? string.Empty);
    }

    /// <summary>アルバム</summary>
    public string Album
    {
        get => _album;
        set => SetProperty(ref _album, value ?? string.Empty);
    }

    /// <summary>ジャンル</summary>
    public string Genre
    {
        get => _genre;
        set => SetProperty(ref _genre, value ?? string.Empty);
    }

    /// <summary>評価の選択肢（0〜5）</summary>
    public IReadOnlyList<int> RatingChoices { get; } = [0, 1, 2, 3, 4, 5];

    /// <summary>評価（0〜5 に収める）</summary>
    public int Rating
    {
        get => _rating;
        set => SetProperty(ref _rating, Math.Clamp(value, 0, 5));
    }

    /// <summary>BPM の入力（変えると BPM と拍の手直しになる）</summary>
    public string BpmText
    {
        get => _bpmText;
        set
        {
            if (SetProperty(ref _bpmText, value ?? string.Empty))
            {
                MarkGridEdited();
            }
        }
    }

    /// <summary>最初の拍の位置の入力（秒。変えると BPM と拍の手直しになる）</summary>
    public string FirstBeatText
    {
        get => _firstBeatText;
        set
        {
            if (SetProperty(ref _firstBeatText, value ?? string.Empty))
            {
                MarkGridEdited();
            }
        }
    }

    /// <summary>キーの選択肢（「不明」＋長調 12・短調 12）</summary>
    public IReadOnlyList<KeyChoice> KeyChoices { get; }

    /// <summary>選んでいるキー（選び直すとキーの手直しになる）</summary>
    public KeyChoice SelectedKey
    {
        get => _selectedKey;
        set
        {
            if (value is not null && SetProperty(ref _selectedKey, value))
            {
                _keyEdited = true;
                OnPropertyChanged(nameof(IsKeyEdited));
                OnPropertyChanged(nameof(EditStateText));
            }
        }
    }

    /// <summary>BPM と拍の位置を手直ししたか</summary>
    public bool IsGridEdited => _gridEdited;

    /// <summary>キーを手直ししたか</summary>
    public bool IsKeyEdited => _keyEdited;

    /// <summary>手直しの状態の表示</summary>
    public string EditStateText => (_gridEdited, _keyEdited) switch
    {
        (true, true) => "BPM・拍の位置・キーは手直し済み（解析で上書きしません）",
        (true, false) => "BPM・拍の位置は手直し済み（解析で上書きしません）",
        (false, true) => "キーは手直し済み（解析で上書きしません）",
        _ => "BPM・拍の位置・キーは解析の値です",
    };

    /// <summary>今のデッキの位置を 1 拍目にできるか（その曲がデッキに載っているとき）</summary>
    public bool CanAlignToPlayhead => _playhead?.Invoke() is not null;

    /// <summary>入力の誤りの表示（なければ空）</summary>
    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>書き込む値（<see cref="TryBuild"/> が成功したら入る）</summary>
    public TrackInfo? Result { get; private set; }

    /// <summary>BPM を倍にする</summary>
    public RelayCommand DoubleBpmCommand { get; }

    /// <summary>BPM を半分にする</summary>
    public RelayCommand HalfBpmCommand { get; }

    /// <summary>TAP（拍に合わせて押す）</summary>
    public RelayCommand TapCommand { get; }

    /// <summary>拍の線をずらす（引数はミリ秒の数か文字列。例 "-10"）</summary>
    public RelayCommand ShiftCommand { get; }

    /// <summary>デッキの今の位置を 1 拍目にする</summary>
    public RelayCommand AlignToPlayheadCommand { get; }

    /// <summary>解析の値に戻す（手直しの印も外す）</summary>
    public RelayCommand ResetToAnalysisCommand { get; }

    /// <summary>
    /// 入力から書き込む値を作り <see cref="Result"/> に入れる。誤りがあれば <see cref="ErrorText"/> に出して false。
    /// 手直ししていなければ BPM・キーは解析の値（手直しを「解析の値に戻す」で消したときは解析の結果、それ以外は今の値）、最初の拍は持たない。
    /// </summary>
    public bool TryBuild()
    {
        double? bpm;
        double? firstBeat = null;
        if (!_gridEdited)
        {
            // 曲が手直し済みなのに印がないのは「解析の値に戻す」の後だけ（解析の結果がある）
            bpm = _track.BeatGridEdited ? _analyzed!.Bpm : _track.Bpm;
        }
        else
        {
            if (ParseNumber(BpmText) is not double b || !TrackInfo.IsValidBpm(b))
            {
                return Fail($"BPM は {TrackInfo.MinBpm}〜{TrackInfo.MaxBpm} の数で入れてください");
            }

            double first = string.IsNullOrWhiteSpace(FirstBeatText) ? 0 : ParseNumber(FirstBeatText) ?? -1;
            if (!(first >= 0))
            {
                return Fail("最初の拍の位置は 0 以上の秒数で入れてください");
            }

            bpm = b;
            firstBeat = BeatGridEditing.Normalize(first, b);
        }

        Result = new TrackInfo(Title, Artist, Album, Genre, Rating, bpm, firstBeat, _keyEdited ? SelectedKey.Name : (_track.KeyEdited ? _analyzed!.Key : _track.Key), _gridEdited, _keyEdited);
        ErrorText = string.Empty;
        return true;
    }

    /// <summary>数を読む（小数点は「.」か「,」）。読めなければ null。</summary>
    /// <param name="text">文字</param>
    internal static double? ParseNumber(string? text)
        => double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;

    private static double? ParseMilliseconds(object? parameter) => parameter switch
    {
        int i => i,
        double d => d,
        string s => ParseNumber(s),
        _ => null,
    };

    private static string FormatBpm(double? bpm) => bpm is double b ? b.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty;

    private static string FormatSeconds(double? seconds) => (seconds ?? 0).ToString("0.000", CultureInfo.InvariantCulture);

    private KeyChoice FindKey(string? name)
    {
        // 選択肢は「不明」（null）と24種すべてなので必ず見つかる
        string? normalized = MusicalKey.ParseName(name)?.Name;
        return KeyChoices.First(k => k.Name == normalized);
    }

    private bool Fail(string message)
    {
        Result = null;
        ErrorText = message;
        return false;
    }

    private void MarkGridEdited()
    {
        _gridEdited = true;
        OnPropertyChanged(nameof(IsGridEdited));
        OnPropertyChanged(nameof(EditStateText));
    }

    /// <summary>今の BPM の入力（範囲内でなければ誤りを出して null）。</summary>
    private double? CurrentBpm()
    {
        if (ParseNumber(BpmText) is double b && TrackInfo.IsValidBpm(b))
        {
            return b;
        }

        ErrorText = $"先に BPM を {TrackInfo.MinBpm}〜{TrackInfo.MaxBpm} で入れてください";
        return null;
    }

    private double CurrentFirstBeat() => ParseNumber(FirstBeatText) ?? 0;

    private void ChangeBpm(Func<double, double?> change, string outOfRange)
    {
        if (CurrentBpm() is not double b)
        {
            return;
        }

        if (change(b) is double next)
        {
            BpmText = FormatBpm(next);
            ErrorText = string.Empty;
        }
        else
        {
            ErrorText = outOfRange;
        }
    }

    private void Tap()
    {
        if (_tap.Tap() is double bpm)
        {
            BpmText = FormatBpm(bpm);
            ErrorText = string.Empty;
        }
    }

    private void Shift(object? parameter)
    {
        // 引数は CanExecute で数と確かめ済み
        if (CurrentBpm() is double b)
        {
            FirstBeatText = FormatSeconds(BeatGridEditing.Shift(CurrentFirstBeat(), b, ParseMilliseconds(parameter)!.Value / 1000.0));
            ErrorText = string.Empty;
        }
    }

    private void AlignToPlayhead()
    {
        // CanExecute でデッキに載っていると確かめ済み。押すまでの間に降ろされたら何もしない
        if (_playhead!.Invoke() is double position && CurrentBpm() is double b)
        {
            FirstBeatText = FormatSeconds(BeatGridEditing.AlignTo(Math.Max(0, position), b));
            ErrorText = string.Empty;
        }
    }

    private void ResetToAnalysis()
    {
        // CanExecute で解析の結果があると確かめ済み
        _bpmText = FormatBpm(_analyzed!.Bpm);
        _firstBeatText = FormatSeconds(_analyzed.FirstBeatSec);
        _selectedKey = FindKey(_analyzed.Key);
        _gridEdited = false;
        _keyEdited = false;
        _tap.Reset();
        ErrorText = string.Empty;
        OnPropertyChanged(nameof(BpmText));
        OnPropertyChanged(nameof(FirstBeatText));
        OnPropertyChanged(nameof(SelectedKey));
        OnPropertyChanged(nameof(IsGridEdited));
        OnPropertyChanged(nameof(IsKeyEdited));
        OnPropertyChanged(nameof(EditStateText));
    }
}
