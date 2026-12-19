using Dj1.Library;
using Dj1.Library.Models;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Logging;

namespace Dj1.P1Link.Stems;

/// <summary>パートを作り終えた（または失敗した）ことの知らせ。</summary>
/// <param name="TrackId">曲の ID</param>
/// <param name="Set">作ったパートの組（失敗したら null）</param>
/// <param name="Error">失敗の理由（成功したら null）</param>
public sealed record StemPrepareCompletedEventArgs(string TrackId, StemSet? Set, string? Error);

/// <summary>パートを作っている曲の進み具合の知らせ。</summary>
/// <param name="TrackId">曲の ID</param>
/// <param name="Fraction">進み具合（0〜1）</param>
public sealed record StemPrepareProgressEventArgs(string TrackId, double Fraction);

/// <summary>
/// パートを前もって作る順番待ち（F-52、詳細設計書 4.4）。曲一覧の右クリック「パートを作る」で予約し、裏で 1 曲ずつ作る。
/// - 1 曲に数分かかり重いので、演奏中は作らない。作っている途中で演奏が始まったら中止して、その曲を順番待ちの先頭に戻す。
/// - AI モデルが無いときは作らずに <see cref="ModelRequired"/> を 1 回知らせる（W-06 の窓で取得したら <see cref="ModelReady"/> を呼ぶ）。
/// - 作ったパートは stems/&lt;曲ID&gt;/ に置き、ライブラリのパートの組（created_by=dj1）にする。
/// 知らせはすべて裏の作業のスレッドから出る。画面側で画面のスレッドへ移すこと。
/// </summary>
public sealed class StemPreparer : IDisposable
{
    private readonly MusicLibrary _library;
    private readonly IStemSeparator _separator;
    private readonly string _root;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _time;
    private readonly LinkedList<string> _pending = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private bool _isPlaying;
    private bool _modelRequestRaised;
    private string? _current;
    private CancellationTokenSource? _currentCts;
    private bool _currentRequeue;
    private Task? _worker;
    private bool _disposed;

    /// <summary>作成する（<see cref="Start"/> で裏の作業を始める）。</summary>
    /// <param name="library">ライブラリ（曲の場所とパートの組）</param>
    /// <param name="separator">パートを作る部品</param>
    /// <param name="stemsRoot">パートを置くフォルダ（Dj1Paths.Stems）</param>
    /// <param name="logger">ログ（頭に【DJ1】が付くもの）</param>
    /// <param name="time">時刻（null なら本物の時刻）</param>
    public StemPreparer(MusicLibrary library, IStemSeparator separator, string stemsRoot, IAppLogger logger, TimeProvider? time = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _separator = separator ?? throw new ArgumentNullException(nameof(separator));
        ArgumentException.ThrowIfNullOrWhiteSpace(stemsRoot);
        _root = stemsRoot;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>パートを作り終えた・失敗した</summary>
    public event EventHandler<StemPrepareCompletedEventArgs>? Completed;

    /// <summary>作っている曲の進み具合</summary>
    public event EventHandler<StemPrepareProgressEventArgs>? Progress;

    /// <summary>順番待ち・作っている曲が変わった</summary>
    public event EventHandler? Changed;

    /// <summary>AI モデルが無いので作れない（取得の窓を出す）</summary>
    public event EventHandler? ModelRequired;

    /// <summary>演奏中か（デッキのどれかが再生中。画面側が知らせる）。演奏が始まったら作っている曲を中止して先頭に戻す</summary>
    public bool IsPlaying
    {
        get { lock (_gate) { return _isPlaying; } }
        set
        {
            lock (_gate)
            {
                _isPlaying = value;
                if (value && _currentCts is not null)
                {
                    _currentRequeue = true;
                    _currentCts.Cancel();
                }
            }

            Wake();
        }
    }

    /// <summary>作っている曲（無ければ null）</summary>
    public string? Current
    {
        get { lock (_gate) { return _current; } }
    }

    /// <summary>順番待ちの曲の ID（先頭から。作っている曲は含まない）</summary>
    public IReadOnlyList<string> PendingIds
    {
        get { lock (_gate) { return [.. _pending]; } }
    }

    /// <summary>曲が順番待ちか作っている途中か。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool IsQueued(string trackId)
    {
        lock (_gate)
        {
            return _current == trackId || _pending.Contains(trackId);
        }
    }

    /// <summary>パートを置くフォルダ（曲ごと）。</summary>
    /// <param name="trackId">曲の ID</param>
    public string FolderFor(string trackId) => Path.Combine(_root, trackId);

    /// <summary>
    /// 曲を最後に予約する。ライブラリに無い曲・もう予約してある曲は何もしない。予約したら true。
    /// </summary>
    /// <param name="trackId">曲の ID</param>
    public bool Enqueue(string trackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        if (_library.Tracks.Get(trackId) is null)
        {
            return false;
        }

        lock (_gate)
        {
            if (_current == trackId || _pending.Contains(trackId))
            {
                return false;
            }

            _pending.AddLast(trackId);
            _modelRequestRaised = false;
        }

        RaiseChanged();
        Wake();
        return true;
    }

    /// <summary>予約を取り消す（作っている途中なら中止する。作りかけのファイルは消す）。取り消したら true。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool Cancel(string trackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        bool done;
        lock (_gate)
        {
            done = _pending.Remove(trackId);
            if (_current == trackId && _currentCts is not null)
            {
                _currentRequeue = false;
                _currentCts.Cancel();
                done = true;
            }
        }

        if (done)
        {
            RaiseChanged();
        }

        return done;
    }

    /// <summary>すべての予約を取り消す（作っている途中の曲も中止する）。</summary>
    public void CancelAll()
    {
        lock (_gate)
        {
            _pending.Clear();
            if (_currentCts is not null)
            {
                _currentRequeue = false;
                _currentCts.Cancel();
            }
        }

        RaiseChanged();
    }

    /// <summary>AI モデルを取得した（順番待ちを続ける）。</summary>
    public void ModelReady()
    {
        lock (_gate)
        {
            _modelRequestRaised = false;
        }

        Wake();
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

    /// <summary>裏の作業を止める（作っている曲は中止する）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_gate)
        {
            _currentRequeue = true;
            _currentCts?.Cancel();
        }

        _stop.Cancel();
        _worker?.Wait(TimeSpan.FromSeconds(5));
        _stop.Dispose();
        _signal.Dispose();
    }

    /// <summary>
    /// 次の 1 曲を処理する。処理したら true、待つとき（空・演奏中・モデルなし・止めた）は false。
    /// </summary>
    /// <param name="cancellationToken">止める合図</param>
    internal bool TryRunNext(CancellationToken cancellationToken)
    {
        string trackId;
        bool raiseModel = false;
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_pending.First is null || _isPlaying || cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            if (!_separator.IsModelInstalled)
            {
                raiseModel = !_modelRequestRaised;
                _modelRequestRaised = true;
                trackId = string.Empty;
                cts = null!;
            }
            else
            {
                trackId = _pending.First.Value;
                _pending.RemoveFirst();
                _current = trackId;
                _currentRequeue = false;
                cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _currentCts = cts;
            }
        }

        if (trackId.Length == 0)
        {
            if (raiseModel)
            {
                Invoke(() => ModelRequired?.Invoke(this, EventArgs.Empty), "モデルの取得の知らせ");
            }

            return false;
        }

        RaiseChanged();
        try
        {
            return Process(trackId, cts.Token);
        }
        finally
        {
            lock (_gate)
            {
                _current = null;
                _currentCts = null;
            }

            cts.Dispose();
            RaiseChanged();
        }
    }

    private bool Process(string trackId, CancellationToken token)
    {
        LibraryTrack? track = _library.Tracks.Get(trackId);
        if (track is null)
        {
            // 予約の後にライブラリから外された
            return true;
        }

        string folder = FolderFor(trackId);
        IReadOnlyList<(StemKind Kind, string Path)> files;
        try
        {
            files = _separator.Separate(track.Path, folder, f => Invoke(() => Progress?.Invoke(this, new StemPrepareProgressEventArgs(trackId, f)), "進み具合の知らせ"), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            bool requeue;
            lock (_gate)
            {
                requeue = _currentRequeue;
                if (requeue)
                {
                    _pending.AddFirst(trackId);
                }
            }

            _logger.Info(requeue ? $"パートの作成を中断し、あとで続けます: {track.Path}" : $"パートの作成を取り消しました: {track.Path}");
            return false;
        }
        catch (Exception ex)
        {
            _logger.Warn($"パートを作れませんでした: {track.Path}", ex);
            RaiseCompleted(new StemPrepareCompletedEventArgs(trackId, null, ex.Message));
            return true;
        }

        if (_library.Tracks.Get(trackId) is null)
        {
            // 作っている間にライブラリから外された（ファイルは残し、組は作らない）
            return true;
        }

        var set = new StemSet
        {
            TrackId = trackId,
            Folder = folder,
            Parts = StemParts.Build(files),
            CreatedBy = StemCreators.Dj1,
            CreatedAt = _time.GetLocalNow(),
        };
        _library.Stems.Set(set);
        _logger.Info($"パートを作りました（{set.Parts.Count} パート）: {track.Path}");
        RaiseCompleted(new StemPrepareCompletedEventArgs(trackId, set, null));
        return true;
    }

    private void RaiseCompleted(StemPrepareCompletedEventArgs e) => Invoke(() => Completed?.Invoke(this, e), "パート作成の知らせ");

    private void RaiseChanged() => Invoke(() => Changed?.Invoke(this, EventArgs.Empty), "順番待ちの知らせ");

    private void Invoke(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            // 受け取る側の失敗で裏の作業が止まらないようにする
            _logger.Error($"{what}の処理に失敗しました", ex);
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
