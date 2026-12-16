using System.Collections.Concurrent;
using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Analysis;

namespace Dj1.ViewModels.Tests;

/// <summary>決めた結果を返す解析（呼ばれた曲を覚える。失敗させる曲も決められる）。</summary>
public sealed class FakeAnalyzer : ITrackAnalyzer
{
    public ConcurrentQueue<string> Paths { get; } = new();

    public HashSet<string> FailPaths { get; } = [];

    public AnalysisResult Analyze(string path, AnalysisOptions options, CancellationToken cancellationToken)
    {
        Paths.Enqueue(path);
        if (FailPaths.Contains(path))
        {
            throw new InvalidDataException("読めない");
        }

        return Done(128, new MusicalKey(9, IsMinor: true));
    }

    public static AnalysisResult Done(double bpm, MusicalKey? key)
        => new(AnalysisStatus.Done, 60, new BeatGrid(bpm, 0), key, WaveformData.Empty);
}

/// <summary>ライブラリと解析のつなぎ（LibraryAnalysisLink）のテスト。テスト仕様書 解析_テスト仕様書.md 4章 T-A61〜。</summary>
public sealed class LibraryAnalysisLinkTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-link-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly MusicLibrary _lib;
    private readonly FakeAnalyzer _analyzer = new();
    private readonly AnalysisStore _store;
    private readonly AnalysisQueue _queue;
    private readonly List<Action> _posted = [];

    public LibraryAnalysisLinkTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        _store = new AnalysisStore(Path.Combine(_dir, "analysis"));
        _queue = new AnalysisQueue(_analyzer, _store, new ListLogger());
    }

    public void Dispose()
    {
        _queue.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>post をすぐ動かすつなぎ</summary>
    private LibraryAnalysisLink NewLink() => new(_lib, _queue, _store, a => a());

    /// <summary>post を溜めておくつなぎ（RunPosted で動かす）</summary>
    private LibraryAnalysisLink NewDeferredLink() => new(_lib, _queue, _store, a =>
    {
        lock (_posted)
        {
            _posted.Add(a);
        }
    });

    private void RunPosted()
    {
        Action[] actions;
        lock (_posted)
        {
            actions = [.. _posted];
            _posted.Clear();
        }

        foreach (Action a in actions)
        {
            a();
        }
    }

    private LibraryTrack Add(string title)
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return _lib.Tracks.Add(p, new TrackTags(title, "", "", "", 61), TrackSources.Local);
    }

    private static AnalysisCompletedEventArgs Event(string id, AnalysisResult r) => new(id, r, FromCache: false);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    [Fact]
    public void T_A61_作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new LibraryAnalysisLink(null!, _queue, _store, a => a()));
        Assert.Throws<ArgumentNullException>(() => new LibraryAnalysisLink(_lib, null!, _store, a => a()));
        Assert.Throws<ArgumentNullException>(() => new LibraryAnalysisLink(_lib, _queue, _store, null!));
        Assert.Throws<ArgumentNullException>(() => new LibraryAnalysisLink(_lib, _queue, null!, a => a()));
        using var link = NewLink();
        Assert.Same(_queue, link.Queue);
    }

    [Fact]
    public void T_A62_未解析の曲だけを入れる_条件の組み合わせ()
    {
        // 見つからない・BPMあり・キーあり・まだ のそれぞれ（複数条件網羅は仕様書 表14）
        var missing = Add("見つからない");
        _lib.Tracks.SetMissing(missing.Id, true);
        var withBpm = Add("BPMあり");
        _lib.Tracks.SetAnalysis(withBpm.Id, 120, null);
        var withKey = Add("キーあり");
        _lib.Tracks.SetAnalysis(withKey.Id, null, "Am");
        var both = Add("両方あり");
        _lib.Tracks.SetAnalysis(both.Id, 120, "Am");
        var fresh = Add("まだ");
        using var link = NewLink();

        Assert.Equal(1, link.EnqueueUnanalyzed());
        Assert.Equal([fresh.Id], _queue.PendingIds);

        // 一度入れた曲は入れ直さない
        Assert.Equal(0, link.EnqueueUnanalyzed());
        Assert.Equal([fresh.Id], _queue.PendingIds);
    }

    [Fact]
    public async Task T_A63_始めると裏で解析して一覧にBPMとキーが入る_2回目は何もしない()
    {
        var a = Add("a");
        using var link = NewDeferredLink();

        link.Start();
        link.Start();

        await WaitUntil(() => { lock (_posted) { return _posted.Count > 0; } });
        RunPosted();
        LibraryTrack t = _lib.Tracks.All.Single(x => x.Id == a.Id);
        Assert.Equal(128, t.Bpm);
        Assert.Equal("Am", t.Key);
        Assert.False(link.IsFailed(a.Id));
        Assert.Single(_analyzer.Paths);
    }

    [Fact]
    public async Task T_A64_曲が増えたら入れる_止めた後に届いた知らせは使わない()
    {
        using var link = NewDeferredLink();
        link.Start();
        var b = Add("b");   // Changed → post（まだ動かさない）

        RunPosted();        // 曲が増えた知らせを動かす → 順番待ちへ → 裏で解析
        await WaitUntil(() => { lock (_posted) { return _posted.Count > 0; } });
        Assert.Contains(b.Path, _analyzer.Paths);

        // 解析の知らせが画面のスレッドで動く前に止める
        Add("c");
        link.Dispose();
        link.Dispose();     // 2 回目は何もしない
        RunPosted();

        Assert.Null(_lib.Tracks.All.Single(x => x.Id == b.Id).Bpm);
        Assert.Empty(_queue.PendingIds);
    }

    [Fact]
    public void T_A65_結果を入れる_失敗と成功の切り替わりで知らせる()
    {
        var a = Add("a");
        using var link = NewLink();
        int changes = 0;
        link.FailuresChanged += (_, _) => changes++;

        // 成功（失敗の印なし→なし：知らせない）
        link.Apply(Event(a.Id, FakeAnalyzer.Done(100, new MusicalKey(0, false))));
        Assert.Equal(0, changes);
        Assert.Equal(100, _lib.Tracks.All.Single().Bpm);
        Assert.Equal("C", _lib.Tracks.All.Single().Key);

        // 失敗（なし→あり：知らせる。BPM・キーは消える）
        link.Apply(Event(a.Id, AnalysisResult.Failed("x")));
        Assert.Equal(1, changes);
        Assert.True(link.IsFailed(a.Id));
        Assert.Null(_lib.Tracks.All.Single().Bpm);
        Assert.Null(_lib.Tracks.All.Single().Key);

        // また失敗（あり→あり：知らせない）
        link.Apply(Event(a.Id, AnalysisResult.Failed("x")));
        Assert.Equal(1, changes);

        // 成功（あり→なし：知らせる）。キーなし（音がない）は null のまま
        link.Apply(Event(a.Id, FakeAnalyzer.Done(90, null)));
        Assert.Equal(2, changes);
        Assert.False(link.IsFailed(a.Id));
        Assert.Equal(90, _lib.Tracks.All.Single().Bpm);
        Assert.Null(_lib.Tracks.All.Single().Key);
    }

    [Fact]
    public void T_A65b_知らせを受ける人がいなくても失敗を覚える_止めた後は使わない()
    {
        var a = Add("a");
        var link = NewLink();
        link.Apply(Event(a.Id, AnalysisResult.Failed("x")));
        Assert.True(link.IsFailed(a.Id));

        link.Dispose();
        link.Apply(Event(a.Id, FakeAnalyzer.Done(100, null)));
        Assert.True(link.IsFailed(a.Id));
        Assert.Null(_lib.Tracks.All.Single().Bpm);
    }

    [Fact]
    public void T_A66_解析し直す_見つからない曲はしない()
    {
        var a = Add("a");
        var b = Add("b");
        _lib.Tracks.SetMissing(b.Id, true);
        using var link = NewLink();
        link.EnqueueUnanalyzed();
        _store.Save(a.Id, FakeAnalyzer.Done(100, null), _queue.Options);

        Assert.True(link.Reanalyze(a));
        Assert.Null(_store.LoadCurrent(a.Id, _queue.Options));   // 保存済みの結果は消える
        Assert.Equal([a.Id], _queue.PendingIds);

        Assert.False(link.Reanalyze(b));
        Assert.Equal([a.Id], _queue.PendingIds);
        Assert.Throws<ArgumentNullException>(() => link.Reanalyze(null!));
    }

    [Fact]
    public void T_A67_設定を使う_範囲が同じなら入れ直さず違えば全部入れ直す()
    {
        var a = Add("a");
        _lib.Tracks.SetAnalysis(a.Id, 120, "Am");
        var b = Add("b");
        _lib.Tracks.SetMissing(b.Id, true);
        using var link = NewLink();

        Assert.False(link.ApplySettings(new AnalysisSettings { BpmMin = 70, BpmMax = 180, WhilePlaying = false }));
        Assert.False(_queue.WhilePlaying);
        Assert.Empty(_queue.PendingIds);

        Assert.True(link.ApplySettings(new AnalysisSettings { BpmMin = 88, BpmMax = 175, WhilePlaying = true }));
        Assert.Equal(new AnalysisOptions(88, 175), _queue.Options);
        Assert.True(_queue.WhilePlaying);
        Assert.Equal([a.Id], _queue.PendingIds);   // 見つからない曲は入れない

        // 下限だけ違っても入れ直す
        Assert.True(link.ApplySettings(new AnalysisSettings { BpmMin = 78, BpmMax = 175 }));
        Assert.Throws<ArgumentNullException>(() => link.ApplySettings(null!));
    }

    [Fact]
    public void T_A68_演奏中を知らせる()
    {
        using var link = NewLink();
        link.ApplySettings(new AnalysisSettings { WhilePlaying = false });

        link.SetPlaying(true);
        Assert.True(_queue.IsPlaying);
        Assert.True(_queue.IsPaused);
        link.SetPlaying(false);
        Assert.False(_queue.IsPaused);
    }

    [Fact]
    public async Task T_A69_読めない曲は失敗として知らせ_次に起動したときも保存済みの失敗を使う()
    {
        var a = Add("a");
        _analyzer.FailPaths.Add(a.Path);
        using (var link = NewDeferredLink())
        {
            link.Start();
            await WaitUntil(() => { lock (_posted) { return _posted.Count > 0; } });
            RunPosted();
            Assert.True(link.IsFailed(a.Id));
        }

        RunPosted();   // 止めた後に残った知らせは何もしない

        // 次の起動：保存済みの失敗を読み、解析はしない
        using var queue2 = new AnalysisQueue(_analyzer, _store, new ListLogger());
        using var link2 = new LibraryAnalysisLink(_lib, queue2, _store, a2 =>
        {
            lock (_posted)
            {
                _posted.Add(a2);
            }
        });
        link2.Start();
        await WaitUntil(() => { lock (_posted) { return _posted.Count > 0; } });
        RunPosted();
        Assert.True(link2.IsFailed(a.Id));
        Assert.Single(_analyzer.Paths);
    }
}
