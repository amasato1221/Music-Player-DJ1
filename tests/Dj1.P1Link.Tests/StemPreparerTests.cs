using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Tests;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Tests;

/// <summary>パートを前もって作る順番待ち（F-52、P1連携_テスト仕様書 3.9、T-Q01〜Q20）。</summary>
public sealed class StemPreparerTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();
    private readonly MusicLibrary _lib;
    private readonly FakeSeparator _sep = new();
    private readonly StemPreparer _prep;
    private readonly List<StemPrepareCompletedEventArgs> _completed = [];
    private readonly List<StemPrepareProgressEventArgs> _progress = [];
    private int _modelRequests;
    private int _changed;

    public StemPreparerTests()
    {
        _lib = new MusicLibrary(Path.Combine(_dir.Path, "lib"), _log, new FakeTagReader(), new FakeTime());
        _prep = new StemPreparer(_lib, _sep, Path.Combine(_dir.Path, "stems"), _log, new FakeTime());
        _prep.Completed += (_, e) => { lock (_completed) { _completed.Add(e); } };
        _prep.Progress += (_, e) => _progress.Add(e);
        _prep.ModelRequired += (_, _) => _modelRequests++;
        _prep.Changed += (_, _) => _changed++;
    }

    public void Dispose()
    {
        _prep.Dispose();
        _dir.Dispose();
    }

    private string Track(string name)
    {
        string path = _dir.Touch("music", name);
        return _lib.Tracks.Add(path, TrackTags.FromFileName(path), TrackSources.Local).Id;
    }

    [Fact]
    public void T_Q01_予約は曲がライブラリにあり未予約のときだけ()
    {
        string a = Track("a.mp3");
        Assert.False(_prep.Enqueue("none"));
        Assert.True(_prep.Enqueue(a));
        Assert.False(_prep.Enqueue(a));
        Assert.Equal([a], _prep.PendingIds);
        Assert.True(_prep.IsQueued(a));
        Assert.False(_prep.IsQueued("none"));
        Assert.Equal(1, _changed);
    }

    [Fact]
    public void T_Q02_作るとパートの組になり進み具合と結果を知らせる()
    {
        string a = Track("a.mp3");
        _prep.Enqueue(a);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        var set = _lib.Stems.Get(a)!;
        Assert.Equal(StemCreators.Dj1, set.CreatedBy);
        Assert.Equal(_prep.FolderFor(a), set.Folder);
        Assert.Equal(Path.Combine(_dir.Path, "stems", a), set.Folder);
        Assert.Equal([StemPartKinds.Vocals, StemPartKinds.Drums], set.Parts.Select(p => p.Kind));
        Assert.Equal(new FakeTime().GetLocalNow(), set.CreatedAt);
        var done = Assert.Single(_completed);
        Assert.Same(set, done.Set);
        Assert.Null(done.Error);
        Assert.Equal(new StemPrepareProgressEventArgs(a, 0.5), Assert.Single(_progress));
        Assert.Empty(_prep.PendingIds);
        Assert.Null(_prep.Current);
        Assert.Equal(3, _changed);   // 予約・始め・終わり
    }

    [Fact]
    public void T_Q03_空_演奏中_止めた合図のときは処理しない()
    {
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        _prep.Enqueue(Track("a.mp3"));
        _prep.IsPlaying = true;
        Assert.True(_prep.IsPlaying);
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        _prep.IsPlaying = false;
        Assert.False(_prep.TryRunNext(new CancellationToken(true)));
        Assert.Empty(_sep.Calls);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
    }

    [Fact]
    public void T_Q04_モデルが無ければ1回だけ知らせ_予約か取得済みの合図で再び知らせる()
    {
        _sep.IsModelInstalled = false;
        string a = Track("a.mp3");
        _prep.Enqueue(a);
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal(1, _modelRequests);
        _prep.Enqueue(Track("b.mp3"));
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal(2, _modelRequests);
        _prep.ModelReady();
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal(3, _modelRequests);
        _sep.IsModelInstalled = true;
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        Assert.True(_lib.Stems.Has(a));
    }

    [Fact]
    public void T_Q05_失敗は理由を知らせ組は作らない()
    {
        string a = Track("a.mp3");
        _sep.Behavior = (_, _, _, _) => throw new InvalidOperationException("壊れた曲");
        _prep.Enqueue(a);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal("壊れた曲", Assert.Single(_completed).Error);
        Assert.Null(_completed[0].Set);
        Assert.False(_lib.Stems.Has(a));
        Assert.Single(_log.Warns);
    }

    [Fact]
    public void T_Q06_合図なしの中止の例外は失敗として扱う()
    {
        string a = Track("a.mp3");
        _sep.Behavior = (_, _, _, _) => throw new OperationCanceledException("外の中止");
        _prep.Enqueue(a);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal("外の中止", Assert.Single(_completed).Error);
        Assert.Empty(_prep.PendingIds);
    }

    [Fact]
    public void T_Q07_作っている途中で演奏が始まったら中止して先頭に戻す()
    {
        string a = Track("a.mp3");
        string b = Track("b.mp3");
        _sep.Behavior = (_, _, _, token) =>
        {
            Assert.Equal(a, _prep.Current);
            Assert.True(_prep.IsQueued(a));
            Assert.False(_prep.Enqueue(a));
            _prep.IsPlaying = true;
            token.ThrowIfCancellationRequested();
            return [];
        };
        _prep.Enqueue(a);
        _prep.Enqueue(b);
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Equal([a, b], _prep.PendingIds);
        Assert.Empty(_completed);
        Assert.Contains(_log.Infos, m => m.Contains("あとで続けます"));
    }

    [Fact]
    public void T_Q08_作っている曲を取り消すと戻さない()
    {
        string a = Track("a.mp3");
        _sep.Behavior = (_, _, _, token) =>
        {
            Assert.True(_prep.Cancel(a));
            token.ThrowIfCancellationRequested();
            return [];
        };
        _prep.Enqueue(a);
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Empty(_prep.PendingIds);
        Assert.Contains(_log.Infos, m => m.Contains("取り消しました"));
    }

    [Fact]
    public void T_Q09_待っている曲の取り消しと全部の取り消し()
    {
        string a = Track("a.mp3");
        string b = Track("b.mp3");
        _prep.Enqueue(a);
        _prep.Enqueue(b);
        Assert.True(_prep.Cancel(a));
        Assert.False(_prep.Cancel(a));
        Assert.Equal([b], _prep.PendingIds);
        _prep.CancelAll();
        Assert.Empty(_prep.PendingIds);
    }

    [Fact]
    public void T_Q10_全部の取り消しは作っている曲も止める()
    {
        string a = Track("a.mp3");
        string b = Track("b.mp3");
        _sep.Behavior = (_, _, _, token) =>
        {
            _prep.CancelAll();
            token.ThrowIfCancellationRequested();
            return [];
        };
        _prep.Enqueue(a);
        _prep.Enqueue(b);
        Assert.False(_prep.TryRunNext(CancellationToken.None));
        Assert.Empty(_prep.PendingIds);
        Assert.Empty(_completed);
    }

    [Fact]
    public void T_Q11_予約の後や作っている間に曲が外されたら組は作らない()
    {
        string a = Track("a.mp3");
        _prep.Enqueue(a);
        _lib.RemoveTrack(a);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        Assert.Empty(_sep.Calls);

        string b = Track("b.mp3");
        _sep.Behavior = (_, folder, _, _) =>
        {
            _lib.RemoveTrack(b);
            return [(StemKind.Drums, Path.Combine(folder, "drums.wav"))];
        };
        _prep.Enqueue(b);
        Assert.True(_prep.TryRunNext(CancellationToken.None));
        Assert.False(_lib.Stems.Has(b));
        Assert.Empty(_completed);
    }

    [Fact]
    public void T_Q12_知らせを受ける側が失敗しても止まらない()
    {
        var log = new RecordingLogger();
        using var prep = new StemPreparer(_lib, _sep, Path.Combine(_dir.Path, "s2"), log);
        prep.Completed += (_, _) => throw new InvalidOperationException("x");
        prep.Progress += (_, _) => throw new InvalidOperationException("x");
        prep.Changed += (_, _) => throw new InvalidOperationException("x");
        prep.ModelRequired += (_, _) => throw new InvalidOperationException("x");
        string a = Track("a.mp3");
        Assert.True(prep.Enqueue(a));
        Assert.True(prep.TryRunNext(CancellationToken.None));
        Assert.True(_lib.Stems.Has(a));
        _sep.IsModelInstalled = false;
        prep.Enqueue(Track("b.mp3"));
        Assert.False(prep.TryRunNext(CancellationToken.None));
        Assert.Contains(log.Errors, m => m.Contains("パート作成の知らせ"));
        Assert.Contains(log.Errors, m => m.Contains("進み具合の知らせ"));
        Assert.Contains(log.Errors, m => m.Contains("順番待ちの知らせ"));
        Assert.Contains(log.Errors, m => m.Contains("モデルの取得の知らせ"));
    }

    [Fact]
    public async Task T_Q13_裏の作業で順番に作り演奏が終わると続ける()
    {
        string a = Track("a.mp3");
        string b = Track("b.mp3");
        var all = new TaskCompletionSource();
        _prep.Completed += (_, _) =>
        {
            if (_completed.Count == 2)
            {
                all.TrySetResult();
            }
        };
        _prep.IsPlaying = true;
        _prep.Start();
        _prep.Start();
        _prep.Enqueue(a);
        _prep.Enqueue(b);
        await Task.Delay(50);
        Assert.Empty(_sep.Calls);
        _prep.IsPlaying = false;
        await all.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(_lib.Stems.Has(a));
        Assert.True(_lib.Stems.Has(b));
    }

    [Fact]
    public async Task T_Q14_止めると作っている曲を中止し2回目は何もしない_止めた後は始められない()
    {
        string a = Track("a.mp3");
        var started = new TaskCompletionSource();
        _sep.Behavior = (_, _, _, token) =>
        {
            started.TrySetResult();
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            token.ThrowIfCancellationRequested();
            return [];
        };
        _prep.Start();
        _prep.Enqueue(a);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _prep.Dispose();
        _prep.Dispose();
        Assert.Equal([a], _prep.PendingIds);
        Assert.Throws<ObjectDisposedException>(() => _prep.Start());
        _prep.IsPlaying = true;   // 止めた後の合図は何もしない
        _prep.ModelReady();
    }

    [Fact]
    public void T_Q15_引数の誤りは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new StemPreparer(null!, _sep, "s", _log));
        Assert.Throws<ArgumentNullException>(() => new StemPreparer(_lib, null!, "s", _log));
        Assert.ThrowsAny<ArgumentException>(() => new StemPreparer(_lib, _sep, " ", _log));
        Assert.Throws<ArgumentNullException>(() => new StemPreparer(_lib, _sep, "s", null!));
        Assert.ThrowsAny<ArgumentException>(() => _prep.Enqueue(""));
        Assert.ThrowsAny<ArgumentException>(() => _prep.Cancel(""));
        new StemPreparer(_lib, _sep, "s", _log).Dispose();   // 始めずに止める
    }
}
