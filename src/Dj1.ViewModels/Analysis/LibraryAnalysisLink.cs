using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;

namespace Dj1.ViewModels.Analysis;

/// <summary>
/// ライブラリと解析の順番待ちをつなぐ（F-44、詳細設計書 4.1）。
/// - 始めたとき・曲が増えたときに、まだ BPM もキーもない曲を順番待ちに入れる（この起動で一度入れた曲は入れ直さない）。
/// - 解析が終わったら、ライブラリの曲に BPM・キー（音名の表記）を入れる。失敗した曲は覚えておき、一覧で「—」にする。
/// - BPM の範囲を変えたら、全部の曲を入れ直す（前の範囲の結果は使わずに解析し直す）。
/// 解析の知らせは裏の作業のスレッドから来るので、<c>post</c> で画面のスレッドに移してから扱う。
/// </summary>
public sealed class LibraryAnalysisLink : IDisposable
{
    private readonly MusicLibrary _library;
    private readonly AnalysisQueue _queue;
    private readonly Action<Action> _post;
    private readonly HashSet<string> _requested = [];
    private readonly HashSet<string> _failed = [];
    private bool _started;
    private bool _disposed;

    /// <summary>作成する（<see cref="Start"/> で始める）。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="queue">解析の順番待ち（この部品が止める）</param>
    /// <param name="post">画面のスレッドで動かす処理</param>
    public LibraryAnalysisLink(MusicLibrary library, AnalysisQueue queue, Action<Action> post)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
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
        if (failuresChanged)
        {
            FailuresChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnCompleted(object? sender, AnalysisCompletedEventArgs e) => _post(() => Apply(e));

    private void OnTracksChanged(object? sender, EventArgs e) => _post(() =>
    {
        if (!_disposed)
        {
            EnqueueUnanalyzed();
        }
    });
}
