using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;

namespace Dj1.Analysis.Tests;

/// <summary>解析の順番待ち（テスト仕様書 T-A42〜A55）。</summary>
public sealed class AnalysisQueueTests : IDisposable
{
    private readonly FakeAnalyzer _analyzer = new();
    private readonly FakeStore _store = new();
    private readonly FakeLogger _logger = new();
    private readonly List<AnalysisCompletedEventArgs> _events = [];
    private readonly AnalysisQueue _queue;

    public AnalysisQueueTests()
    {
        _queue = new AnalysisQueue(_analyzer, _store, _logger);
        _queue.Completed += (_, e) => _events.Add(e);
    }

    public void Dispose() => _queue.Dispose();

    private static AnalysisResult Done(double bpm = 128) =>
        new(AnalysisStatus.Done, 10, new BeatGrid(bpm, 0), new MusicalKey(0, false), WaveformData.Empty);

    [Fact]
    public void T_A42_引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new AnalysisQueue(null!, _store, _logger));
        Assert.Throws<ArgumentNullException>(() => new AnalysisQueue(_analyzer, null!, _logger));
        Assert.Throws<ArgumentNullException>(() => new AnalysisQueue(_analyzer, _store, null!));
        Assert.Throws<ArgumentNullException>(() => _queue.Options = null!);
    }

    [Theory]
    [InlineData("", "p")]
    [InlineData("t", " ")]
    public void T_A43_IDや場所が空なら例外(string id, string path)
    {
        Assert.Throws<ArgumentException>(() => _queue.Enqueue(id, path));
    }

    [Fact]
    public void T_A44_登録した順に並ぶ_同じ曲は順番を変えず場所だけ新しくする()
    {
        _queue.Enqueue("a", "a1");
        _queue.Enqueue("b", "b1");
        _queue.Enqueue("a", "a2");
        Assert.Equal(["a", "b"], _queue.PendingIds);
        Assert.Equal(2, _queue.Count);
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Equal("a2", _analyzer.Paths.Single());
    }

    [Fact]
    public void T_A45_先頭に登録_もう待っている曲は先頭へ移す()
    {
        _queue.Enqueue("a", "a");
        _queue.Enqueue("b", "b");
        _queue.EnqueueFirst("c", "c");
        _queue.EnqueueFirst("b", "b");
        Assert.Equal(["b", "c", "a"], _queue.PendingIds);
    }

    [Fact]
    public void T_A46_外す_空にする()
    {
        _queue.Enqueue("a", "a");
        _queue.Enqueue("b", "b");
        _queue.Remove("a");
        _queue.Remove("none");
        Assert.Equal(["b"], _queue.PendingIds);
        _queue.Clear();
        Assert.Equal(0, _queue.Count);
        Assert.False(_queue.TryRunNext(CancellationToken.None));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void T_A47_演奏中で演奏中は解析しない設定のときだけ待つ(bool playing, bool whilePlaying, bool paused)
    {
        _queue.IsPlaying = playing;
        _queue.WhilePlaying = whilePlaying;
        Assert.Equal(playing, _queue.IsPlaying);
        Assert.Equal(whilePlaying, _queue.WhilePlaying);
        Assert.Equal(paused, _queue.IsPaused);
        _queue.Enqueue("a", "a");
        Assert.Equal(!paused, _queue.TryRunNext(CancellationToken.None));
        Assert.Equal(paused ? 1 : 0, _queue.Count);
    }

    [Fact]
    public void T_A48_止めているときは処理しない()
    {
        _queue.Enqueue("a", "a");
        Assert.False(_queue.TryRunNext(new CancellationToken(true)));
        Assert.Equal(1, _queue.Count);
    }

    [Fact]
    public void T_A49_解析して保存し知らせる()
    {
        _queue.Options = new AnalysisOptions(80, 170);
        _analyzer.Result = Done();
        _queue.Enqueue("a", "song.wav");
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Equal(new AnalysisOptions(80, 170), _queue.Options);
        Assert.Equal(new AnalysisOptions(80, 170), _analyzer.Options.Single());
        Assert.Same(_analyzer.Result, _store.Saved["a"]);
        var e = _events.Single();
        Assert.Equal("a", e.TrackId);
        Assert.Same(_analyzer.Result, e.Result);
        Assert.False(e.FromCache);
    }

    [Fact]
    public void T_A50_最新の結果があれば解析しない()
    {
        _store.Saved["a"] = Done(100);
        _queue.Enqueue("a", "song.wav");
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Empty(_analyzer.Paths);
        Assert.True(_events.Single().FromCache);
        Assert.Equal(100, _events.Single().Result.Bpm);
    }

    [Fact]
    public void T_A51_保存済みの結果が読めなければ解析し直す()
    {
        _store.LoadError = new IOException("使用中");
        _queue.Enqueue("a", "song.wav");
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Single(_analyzer.Paths);
        Assert.Contains(_logger.Lines, l => l.StartsWith("W 保存済み"));
    }

    [Fact]
    public void T_A52_失敗したら失敗の結果を保存して知らせる()
    {
        _analyzer.Error = new InvalidDataException("壊れたファイル");
        _queue.Enqueue("a", "bad.mp3");
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        var r = _store.Saved["a"];
        Assert.Equal(AnalysisStatus.Failed, r.Status);
        Assert.Equal("壊れたファイル", r.Error);
        Assert.Equal(AnalysisStatus.Failed, _events.Single().Result.Status);
        Assert.Contains(_logger.Lines, l => l.StartsWith("W 曲の解析に失敗しました: bad.mp3"));
    }

    [Fact]
    public void T_A53_止めたときの中止は先頭に戻す_止めていない中止は失敗にする()
    {
        // 止めた（token が中止）→ 先頭に戻す
        using var cts = new CancellationTokenSource();
        _analyzer.OnAnalyze = cts.Cancel;
        _analyzer.Error = new OperationCanceledException();
        _queue.Enqueue("a", "a");
        _queue.Enqueue("b", "b");
        Assert.False(_queue.TryRunNext(cts.Token));
        Assert.Equal(["a", "b"], _queue.PendingIds);
        Assert.Empty(_events);

        // 止めていないのに中止の例外 → 失敗
        _analyzer.OnAnalyze = null;
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Equal(AnalysisStatus.Failed, _events.Single().Result.Status);
    }

    [Fact]
    public void T_A54_保存できなくても知らせる_受け取る側の失敗で止まらない()
    {
        _store.SaveError = new UnauthorizedAccessException("書けません");
        _analyzer.Result = Done();
        _queue.Completed += (_, _) => throw new InvalidOperationException("画面の失敗");
        _queue.Enqueue("a", "a");
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.Single(_events);
        Assert.Contains(_logger.Lines, l => l.StartsWith("W 解析の結果を保存できませんでした"));
        Assert.Contains(_logger.Lines, l => l.StartsWith("E 解析の知らせの処理に失敗しました"));
    }

    [Fact]
    public void T_A54_知らせを受け取る人がいなくても動く()
    {
        using var q = new AnalysisQueue(_analyzer, _store, _logger);
        q.Enqueue("a", "a");
        Assert.True(q.TryRunNext(CancellationToken.None));
        _store.Saved.Clear();
        q.Enqueue("b", "b");
        _store.Saved["b"] = Done();
        Assert.True(q.TryRunNext(CancellationToken.None));
    }

    [Fact]
    public void T_A55_再解析は結果を消して先頭で解析する()
    {
        _store.Saved["a"] = Done();
        _queue.Enqueue("b", "b");
        _queue.Reanalyze("a", "a");
        Assert.Equal(["a", "b"], _queue.PendingIds);
        Assert.Contains("a", _store.Deleted);
        Assert.True(_queue.TryRunNext(CancellationToken.None));
        Assert.False(_events.Single().FromCache);
    }

    [Fact]
    public async Task T_A56_裏の作業で順に解析し_演奏中は待つ()
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Completed += (_, e) => done.TrySetResult(e.TrackId);
        _queue.WhilePlaying = false;
        _queue.IsPlaying = true;
        _queue.Start();
        _queue.Start();
        _queue.Enqueue("a", "a");

        // 演奏中は待つ
        await Task.Delay(200);
        Assert.False(done.Task.IsCompleted);

        // 演奏をやめると解析する
        _queue.IsPlaying = false;
        Assert.Equal("a", await done.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task T_A57_止めると解析中の曲は順番待ちに戻る()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _analyzer.Block = true;
        _analyzer.OnAnalyze = () => started.TrySetResult();
        _queue.Enqueue("a", "a");
        _queue.Start();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _queue.Dispose();
        Assert.Equal(["a"], _queue.PendingIds);
        Assert.Empty(_events);

        // 止めたあとの操作
        _queue.Dispose();
        _queue.IsPlaying = true;
        Assert.Throws<ObjectDisposedException>(_queue.Start);
    }

    [Fact]
    public void T_A57_始めずに止めてもよい()
    {
        var q = new AnalysisQueue(_analyzer, _store, _logger);
        q.Dispose();
        q.Enqueue("a", "a");
        Assert.Equal(1, q.Count);
    }

    private sealed class FakeAnalyzer : ITrackAnalyzer
    {
        public List<string> Paths { get; } = [];

        public List<AnalysisOptions> Options { get; } = [];

        public AnalysisResult Result { get; set; } = Done();

        public Exception? Error { get; set; }

        public Action? OnAnalyze { get; set; }

        public bool Block { get; set; }

        public AnalysisResult Analyze(string path, AnalysisOptions options, CancellationToken cancellationToken)
        {
            Paths.Add(path);
            Options.Add(options);
            OnAnalyze?.Invoke();
            if (Block)
            {
                // 止められるまで待つ
                cancellationToken.WaitHandle.WaitOne();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return Error is null ? Result : throw Error;
        }
    }

    private sealed class FakeStore : IAnalysisStore
    {
        public Dictionary<string, AnalysisResult> Saved { get; } = [];

        public List<string> Deleted { get; } = [];

        public Exception? LoadError { get; set; }

        public Exception? SaveError { get; set; }

        public void Save(string trackId, AnalysisResult result, AnalysisOptions options)
        {
            if (SaveError is not null)
            {
                throw SaveError;
            }

            Saved[trackId] = result;
        }

        public AnalysisResult? LoadCurrent(string trackId, AnalysisOptions options) =>
            LoadError is not null ? throw LoadError : Saved.GetValueOrDefault(trackId);

        public void Delete(string trackId)
        {
            Deleted.Add(trackId);
            Saved.Remove(trackId);
        }
    }
}
