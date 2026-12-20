using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;

namespace Dj1.ViewModels.Analysis;

/// <summary>
/// ライブラリと解析の順番待ちをつなぐ（F-44、詳細設計書 4.1）。
/// - 始めたとき・曲が増えたときに、まだ BPM もキーもない曲を順番待ちに入れる（この起動で一度入れた曲は入れ直さない）。
/// - 解析が終わったら、ライブラリの曲に BPM・キー（音名の表記）を入れる。失敗した曲は覚えておき、一覧で「—」にする。
/// - BPM の範囲を変えたら、全部の曲を入れ直す（前の範囲の結果は使わずに解析し直す）。
/// - デッキに曲が載ったら、ライブラリの曲なら保存済みの結果をデッキに入れる。まだなければ先頭で解析し、終わったら入れる。
/// - 曲の BPM・拍の位置・キーを手直ししてあれば、デッキにはその値を入れる（F-47）。手直しが変わったら載っているデッキに入れ直す。
/// 解析の知らせは裏の作業のスレッドから来るので、<c>post</c> で画面のスレッドに移してから扱う。
/// </summary>
public sealed class LibraryAnalysisLink : IDisposable
{
    private readonly MusicLibrary _library;
    private readonly AnalysisQueue _queue;
    private readonly IAnalysisStore _store;
    private readonly Dictionary<DeckSlotViewModel, string?> _deckTracks = [];
    // デッキごとの解析の結果（Raw）と、手直しを重ねて入れた値（Applied）。ライブラリの曲が載っているデッキだけ持つ
    private readonly Dictionary<DeckSlotViewModel, (AnalysisResult Raw, AnalysisResult Applied)> _deckResults = [];
    private readonly Action<Action> _post;
    private readonly HashSet<string> _requested = [];
    private readonly HashSet<string> _failed = [];
    private bool _started;
    private bool _disposed;

    /// <summary>作成する（<see cref="Start"/> で始める）。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="queue">解析の順番待ち（この部品が止める）</param>
    /// <param name="store">結果の保存先（順番待ちと同じもの。デッキに載せた曲の結果を読む）</param>
    /// <param name="post">画面のスレッドで動かす処理</param>
    public LibraryAnalysisLink(MusicLibrary library, AnalysisQueue queue, IAnalysisStore store, Action<Action> post)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _post = post ?? throw new ArgumentNullException(nameof(post));
    }

    /// <summary>失敗した曲が増えた・減った（一覧の「—」を描き直す）</summary>
    public event EventHandler? FailuresChanged;

    /// <summary>解析の順番待ち</summary>
    public AnalysisQueue Queue => _queue;

    /// <summary>解析に失敗した曲か（一覧で BPM・キーを「—」にする）。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool IsFailed(string trackId) => _failed.Contains(trackId);

    /// <summary>始める（2 回目以降は何もしない）。</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _queue.Completed += OnCompleted;
        _library.Tracks.Changed += OnTracksChanged;
        EnqueueUnanalyzed();
        _queue.Start();
    }

    /// <summary>まだ BPM もキーもなく、見つからない曲でもなく、この起動でまだ入れていない曲を順番待ちに入れる。入れた数を返す。</summary>
    public int EnqueueUnanalyzed()
    {
        int count = 0;
        foreach (LibraryTrack t in _library.Tracks.All)
        {
            if (!t.Missing && t.Bpm is null && t.Key is null && _requested.Add(t.Id))
            {
                _queue.Enqueue(t.Id, t.Path);
                count++;
            }
        }

        return count;
    }

    /// <summary>曲を解析し直す（右クリックの「解析し直す」）。見つからない曲は false。</summary>
    /// <param name="track">曲</param>
    public bool Reanalyze(LibraryTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Missing)
        {
            return false;
        }

        _requested.Add(track.Id);
        _queue.Reanalyze(track.Id, track.Path);
        return true;
    }

    /// <summary>
    /// 設定を使う。BPM の範囲が変わったら見つからない曲以外を全部入れ直し、true を返す。
    /// </summary>
    /// <param name="settings">解析の設定</param>
    public bool ApplySettings(AnalysisSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var options = new AnalysisOptions(settings.BpmMin, settings.BpmMax);
        bool changed = options != _queue.Options;
        _queue.Options = options;
        _queue.WhilePlaying = settings.WhilePlaying;
        if (changed)
        {
            foreach (LibraryTrack t in _library.Tracks.All.Where(t => !t.Missing))
            {
                _requested.Add(t.Id);
                _queue.Enqueue(t.Id, t.Path);
            }
        }

        return changed;
    }

    /// <summary>デッキとつなぐ（曲が載るたびに結果を探して入れる。画面のスレッドで呼ぶ）。</summary>
    /// <param name="decks">デッキの欄</param>
    public void AttachDecks(IEnumerable<DeckSlotViewModel> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        foreach (DeckSlotViewModel deck in decks)
        {
            if (_deckTracks.TryAdd(deck, null))
            {
                deck.TrackChanged += OnDeckTrackChanged;
                ShowOnDeck(deck);
            }
        }
    }

    /// <summary>つないだデッキの結果を入れ直す（キーの表記を変えたとき）。</summary>
    public void RefreshDecks()
    {
        foreach (DeckSlotViewModel deck in _deckTracks.Keys.ToList())
        {
            ShowOnDeck(deck);
        }
    }

    /// <summary>デッキに載った曲の結果を探して入れる。ライブラリにない曲・見つからない曲は「—」のまま。</summary>
    /// <param name="deck">デッキの欄</param>
    internal void ShowOnDeck(DeckSlotViewModel deck)
    {
        LibraryTrack? track = deck.TrackPath is string path ? _library.Tracks.FindByPath(path) : null;
        _deckResults.Remove(deck);
        if (track is null || track.Missing)
        {
            _deckTracks[deck] = null;
            return;
        }

        _deckTracks[deck] = track.Id;
        AnalysisResult? stored;
        try
        {
            stored = _store.LoadCurrent(track.Id, _queue.Options);
        }
        catch (Exception)
        {
            // 読めなければ解析し直す（順番待ちが警告をログに残す）
            stored = null;
        }

        if (stored is not null)
        {
            ApplyToDeck(deck, stored, track);
            return;
        }

        // まだ解析していない（今の範囲で）。すぐ要るので先頭で解析する
        _requested.Add(track.Id);
        _queue.EnqueueFirst(track.Id, track.Path);
    }

    /// <summary>保存済みの解析の結果（今の BPM の範囲のもの）を読む。ない・読めない・失敗なら null（曲の情報の画面が使う）。</summary>
    /// <param name="trackId">曲の ID</param>
    public AnalysisResult? LoadAnalyzed(string trackId)
    {
        try
        {
            return _store.LoadCurrent(trackId, _queue.Options) is { Status: AnalysisStatus.Done } r ? r : null;
        }
        catch (Exception)
        {
            // 読めなければ「解析の値」はないものとして扱う
            return null;
        }
    }

    /// <summary>演奏中か（デッキのどれかが鳴っている）を知らせる。</summary>
    /// <param name="playing">演奏中か</param>
    public void SetPlaying(bool playing) => _queue.IsPlaying = playing;

    /// <summary>止める（解析の順番待ちも止める）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _queue.Completed -= OnCompleted;
        _library.Tracks.Changed -= OnTracksChanged;
        foreach (DeckSlotViewModel deck in _deckTracks.Keys)
        {
            deck.TrackChanged -= OnDeckTrackChanged;
        }

        _queue.Dispose();
    }

    /// <summary>解析の結果をライブラリに入れる（画面のスレッドで呼ぶ）。</summary>
    /// <param name="e">解析の知らせ</param>
    internal void Apply(AnalysisCompletedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        bool failed = e.Result.Status == AnalysisStatus.Failed;
        bool failuresChanged = failed ? _failed.Add(e.TrackId) : _failed.Remove(e.TrackId);
        _library.Tracks.SetAnalysis(e.TrackId, e.Result.Bpm, e.Result.Key?.Name);
        LibraryTrack? track = _library.Tracks.Get(e.TrackId);
        foreach ((DeckSlotViewModel deck, string? id) in _deckTracks)
        {
            if (id == e.TrackId)
            {
                ApplyToDeck(deck, e.Result, track);
            }
        }

        if (failuresChanged)
        {
            FailuresChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 解析の結果に、曲の手直し（BPM と拍の位置・キー）を重ねる。成功した結果だけに重ねる（失敗は「—」のまま）。
    /// </summary>
    /// <param name="result">解析の結果</param>
    /// <param name="track">ライブラリの曲（なければ結果のまま）</param>
    internal static AnalysisResult WithEdits(AnalysisResult result, LibraryTrack? track)
    {
        if (track is null || result.Status != AnalysisStatus.Done || !(track.BeatGridEdited || track.KeyEdited))
        {
            return result;
        }

        BeatGrid? grid = result.Grid;
        if (track.BeatGridEdited)
        {
            grid = track.Bpm is double bpm && bpm > 0 ? new BeatGrid(bpm, track.FirstBeatSec ?? 0) : null;
        }

        MusicalKey? key = track.KeyEdited ? MusicalKey.ParseName(track.Key) : result.Key;
        return result with { Grid = grid, Key = key };
    }

    /// <summary>手直しが変わった曲が載っているデッキに入れ直す（値が同じなら入れ直さない）。</summary>
    internal void ReapplyEdits()
    {
        foreach ((DeckSlotViewModel deck, (AnalysisResult raw, AnalysisResult applied)) in _deckResults.ToList())
        {
            AnalysisResult effective = WithEdits(raw, _library.Tracks.Get(_deckTracks[deck]!));
            if (applied.Grid != effective.Grid || applied.Key != effective.Key)
            {
                deck.ApplyAnalysis(effective);
                _deckResults[deck] = (raw, effective);
            }
        }
    }

    private void ApplyToDeck(DeckSlotViewModel deck, AnalysisResult raw, LibraryTrack? track)
    {
        AnalysisResult effective = WithEdits(raw, track);
        _deckResults[deck] = (raw, effective);
        deck.ApplyAnalysis(effective);
    }

    private void OnDeckTrackChanged(object? sender, EventArgs e) => ShowOnDeck((DeckSlotViewModel)sender!);

    private void OnCompleted(object? sender, AnalysisCompletedEventArgs e) => _post(() => Apply(e));

    private void OnTracksChanged(object? sender, EventArgs e) => _post(() =>
    {
        if (!_disposed)
        {
            EnqueueUnanalyzed();
            ReapplyEdits();
        }
    });
}
