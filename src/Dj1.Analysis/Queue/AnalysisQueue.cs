using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;
using Dj1.Analysis.Storage;
using MusicSoftware.Core.Logging;

namespace Dj1.Analysis.Queue;

/// <summary>解析が終わった（保存済みの結果を使ったときも含む）ことの知らせ。</summary>
/// <param name="TrackId">曲の ID</param>
/// <param name="Result">結果</param>
/// <param name="FromCache">保存済みの結果を使ったか</param>
public sealed record AnalysisCompletedEventArgs(string TrackId, AnalysisResult Result, bool FromCache);

/// <summary>
/// 解析の順番待ち（詳細設計書 4.1、F-44）。曲を登録すると裏で 1 曲ずつ解析し、結果を保存して知らせる。
/// - 保存済みで最新の結果がある曲は解析せず、その結果を知らせる。
/// - 「演奏中も解析する」がオフで演奏中のときは待つ。
/// - 失敗した曲は失敗の結果を保存して知らせる（BPM・キーは「—」。<see cref="Reanalyze"/> でやり直す）。
/// 知らせ（<see cref="Completed"/>）は裏の作業のスレッドから出る。画面側で画面のスレッドへ移すこと。
/// </summary>
public sealed class AnalysisQueue : IDisposable
{
    private readonly ITrackAnalyzer _analyzer;
    private readonly IAnalysisStore _store;
    private readonly IAppLogger _logger;
    private readonly LinkedList<(string TrackId, string Path)> _pending = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private AnalysisOptions _options = new();
    private bool _whilePlaying = true;
    private bool _isPlaying;
    private Task? _worker;
    private bool _disposed;

    /// <summary>作成する（<see cref="Start"/> で裏の作業を始める）。</summary>
    /// <param name="analyzer">解析の部品</param>
    /// <param name="store">結果の保存先</param>
    /// <param name="logger">ログ（頭に【DJ1】が付くもの）</param>
    public AnalysisQueue(ITrackAnalyzer analyzer, IAnalysisStore store, IAppLogger logger)
    {
        _analyzer = analyzer ?? throw new ArgumentNullException(nameof(analyzer));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>解析が終わった</summary>
    public event EventHandler<AnalysisCompletedEventArgs>? Completed;

    /// <summary>解析の条件（BPM の範囲。次に解析する曲から使う）</summary>
    public AnalysisOptions Options
    {
        get { lock (_gate) { return _options; } }
        set { lock (_gate) { _options = value ?? throw new ArgumentNullException(nameof(value)); } }
    }

    /// <summary>演奏中も解析するか（設定 analysis.whilePlaying）</summary>
    public bool WhilePlaying
    {
        get { lock (_gate) { return _whilePlaying; } }
        set
        {
            lock (_gate) { _whilePlaying = value; }
            Wake();
        }
    }

    /// <summary>演奏中か（デッキのどれかが再生中。画面側が知らせる）</summary>
    public bool IsPlaying
    {
        get { lock (_gate) { return _isPlaying; } }
        set
        {
            lock (_gate) { _isPlaying = value; }
            Wake();
        }
    }

    /// <summary>待っているか（演奏中で、演奏中は解析しない設定）</summary>
    public bool IsPaused
    {
        get { lock (_gate) { return _isPlaying && !_whilePlaying; } }
    }

    /// <summary>順番待ちの曲の数（解析中の曲は含まない）</summary>
    public int Count
    {
        get { lock (_gate) { return _pending.Count; } }
    }

    /// <summary>順番待ちの曲の ID（先頭から）</summary>
    public IReadOnlyList<string> PendingIds
    {
        get { lock (_gate) { return [.. _pending.Select(p => p.TrackId)]; } }
    }

    /// <summary>曲を最後に登録する（もう待っている曲は順番を変えず、場所だけ新しくする）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="path">曲ファイル</param>
    public void Enqueue(string trackId, string path) => Add(trackId, path, first: false);

    /// <summary>曲を先頭に登録する（デッキに載せた曲など、すぐに要る曲。もう待っていれば先頭へ移す）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="path">曲ファイル</param>
    public void EnqueueFirst(string trackId, string path) => Add(trackId, path, first: true);

    /// <summary>保存済みの結果を消して、先頭で解析し直す（右クリックの「再解析」）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="path">曲ファイル</param>
    public void Reanalyze(string trackId, string path)
    {
        _store.Delete(trackId);
        EnqueueFirst(trackId, path);
    }

    /// <summary>順番待ちから外す（なければ何もしない）。</summary>
    /// <param name="trackId">曲の ID</param>
    public void Remove(string trackId)
    {
        lock (_gate)
        {
            RemoveLocked(trackId);
        }
    }

    /// <summary>順番待ちを空にする（解析中の曲は最後まで行う）。</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _pending.Clear();
        }
    }

    /// <summary>裏の作業を始める（2 回目以降は何もしない）。</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_gate)
        {
            _worker ??= Task.Run(() => RunAsync(_stop.Token));
        }
    }

    /// <summary>裏の作業を止める（解析中の曲は中止して順番待ちの先頭に戻す）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();

        // 裏の作業は中止を例外にせずに終わる（解析中の曲は順番待ちに戻る）
        _worker?.Wait(TimeSpan.FromSeconds(5));

        _stop.Dispose();
        _signal.Dispose();
    }

    /// <summary>
    /// 次の 1 曲を処理する。処理したら true、待つとき（空・待ちの状態・中止）は false。
    /// </summary>
    /// <param name="cancellationToken">中止</param>
    internal bool TryRunNext(CancellationToken cancellationToken)
    {
        (string TrackId, string Path) item;
        AnalysisOptions options;
        lock (_gate)
        {
            if (_pending.First is null || (_isPlaying && !_whilePlaying) || cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            item = _pending.First.Value;
            _pending.RemoveFirst();
            options = _options;
        }

        AnalysisResult? cached = null;
        try
        {
            cached = _store.LoadCurrent(item.TrackId, options);
        }
        catch (Exception ex)
        {
            // 保存済みの結果が読めなければ解析し直す
            _logger.Warn($"保存済みの解析の結果を読めませんでした: {item.TrackId}", ex);
        }

        if (cached is not null)
        {
            Raise(item.TrackId, cached, fromCache: true);
            return true;
        }

        AnalysisResult result;
        try
        {
            result = _analyzer.Analyze(item.Path, options, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 止めたときは解析しなかったことにして先頭へ戻す
            lock (_gate)
            {
                _pending.AddFirst(item);
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger.Warn($"曲の解析に失敗しました: {item.Path}", ex);
            result = AnalysisResult.Failed(ex.Message);
        }

        try
        {
            _store.Save(item.TrackId, result, options);
        }
        catch (Exception ex)
        {
            // 保存できなくても結果は知らせる（次に起動したときにまた解析する）
            _logger.Warn($"解析の結果を保存できませんでした: {item.TrackId}", ex);
        }

        Raise(item.TrackId, result, fromCache: false);
        return true;
    }

    private void Add(string trackId, string path, bool first)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        lock (_gate)
        {
            var node = Find(trackId);
            if (first)
            {
                if (node is not null)
                {
                    _pending.Remove(node);
                }

                _pending.AddFirst((trackId, path));
            }
            else if (node is not null)
            {
                // もう待っている曲は順番を変えず、場所だけ新しくする
                node.Value = (trackId, path);
            }
            else
            {
                _pending.AddLast((trackId, path));
            }
        }

        Wake();
    }

    private void RemoveLocked(string trackId)
    {
        var node = Find(trackId);
        if (node is not null)
        {
            _pending.Remove(node);
        }
    }

    private LinkedListNode<(string TrackId, string Path)>? Find(string trackId)
    {
        for (var node = _pending.First; node is not null; node = node.Next)
        {
            if (node.Value.TrackId == trackId)
            {
                return node;
            }
        }

        return null;
    }

    private void Raise(string trackId, AnalysisResult result, bool fromCache)
    {
        try
        {
            Completed?.Invoke(this, new AnalysisCompletedEventArgs(trackId, result, fromCache));
        }
        catch (Exception ex)
        {
            // 受け取る側の失敗で裏の作業が止まらないようにする
            _logger.Error($"解析の知らせの処理に失敗しました: {trackId}", ex);
        }
    }

    private void Wake()
    {
        if (!_disposed)
        {
            _signal.Release();
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        // 止めると TryRunNext が false を返し、待ちが中止の例外で終わる
        while (true)
        {
            if (!TryRunNext(token))
            {
                try
                {
                    await _signal.WaitAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
