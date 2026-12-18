using Dj1.Library.Models;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

/// <summary>キュー点（デッキ_テスト仕様書 3.12）。</summary>
public sealed class CueRepositoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly LibraryStore _store;

    public CueRepositoryTests()
    {
        _store = new LibraryStore(_dir.Path, new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void ホットキューは番号ごとに置き換えて保存し番号の色を持つ()
    {
        var repo = new CueRepository(_store);
        var changed = new List<string>();
        repo.Changed += (_, id) => changed.Add(id);
        var a = repo.SetHotCue("t1", 3, 10.5);
        var b = repo.SetHotCue("t1", 3, 12);
        repo.SetHotCue("t1", 1, 1);
        repo.SetHotCue("t2", 3, 5);
        Assert.Same(a, b);
        Assert.Equal(2, a.Color);
        Assert.Equal(["t1", "t1", "t1", "t2"], changed);

        var again = new CueRepository(_store);
        var cues = again.Cues("t1");
        Assert.Equal([1, 3], cues.Select(c => c.Slot));
        Assert.Equal(12, cues[1].PositionSeconds);
        Assert.All(cues, c => Assert.Equal(CueKind.Hot, c.Kind));
        Assert.Single(again.Cues("t2"));
        Assert.Empty(again.Cues("t3"));
    }

    [Fact]
    public void メモリーキューはほぼ同じ位置なら増やさず位置の順に並ぶ()
    {
        var repo = new CueRepository(_store);
        int changed = 0;
        repo.Changed += (_, _) => changed++;
        var a = repo.AddMemoryCue("t1", 30);
        Assert.Same(a, repo.AddMemoryCue("t1", 30.005));
        repo.AddMemoryCue("t1", 30.01);
        repo.AddMemoryCue("t1", 5);
        repo.SetHotCue("t1", 8, 100);
        Assert.Equal(4, changed);
        var cues = repo.Cues("t1");
        Assert.Equal([CueKind.Hot, CueKind.Memory, CueKind.Memory, CueKind.Memory], cues.Select(c => c.Kind));
        Assert.Equal([100, 5, 30, 30.01], cues.Select(c => c.PositionSeconds));
        Assert.Equal(0, cues[1].Slot);
    }

    [Fact]
    public void 消したキュー点を返し元に戻せる()
    {
        var repo = new CueRepository(_store);
        var hot = repo.SetHotCue("t1", 2, 4);
        var mem = repo.AddMemoryCue("t1", 9);
        Assert.Null(repo.Delete(99));
        var gone = repo.Delete(hot.Id);
        Assert.Same(hot, gone);
        Assert.Equal([mem.Id], repo.Cues("t1").Select(c => c.Id));

        // 消した後に同じ番号へ置いたものは、戻すと置き換わる
        repo.SetHotCue("t1", 2, 50);
        repo.Restore(gone!);
        var cues = new CueRepository(_store).Cues("t1");
        Assert.Equal(2, cues.Count);
        Assert.Equal(4, cues.Single(c => c.Kind == CueKind.Hot).PositionSeconds);

        // メモリーキューは ID で戻す（同じ ID が残っていても重ならない）
        repo.Delete(mem.Id);
        repo.Restore(mem);
        repo.Restore(mem);
        Assert.Single(repo.Cues("t1"), c => c.Kind == CueKind.Memory);
    }

    [Fact]
    public void 知らせる相手がいなくても書ける()
    {
        var repo = new CueRepository(_store);
        Assert.Equal(1, repo.SetHotCue("t", 1, 0).Id);
        Assert.Equal(2, repo.AddMemoryCue("t", 0).Id);
        Assert.NotNull(repo.Delete(1));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new CueRepository(null!));
        var repo = new CueRepository(_store);
        Assert.ThrowsAny<ArgumentException>(() => repo.Cues(" "));
        Assert.ThrowsAny<ArgumentException>(() => repo.SetHotCue("", 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.SetHotCue("t", 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.SetHotCue("t", 9, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.SetHotCue("t", 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.SetHotCue("t", 1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.AddMemoryCue("t", double.PositiveInfinity));
        Assert.ThrowsAny<ArgumentException>(() => repo.AddMemoryCue(null!, 0));
        Assert.Throws<ArgumentNullException>(() => repo.Restore(null!));
    }

    [Fact]
    public void ライブラリからキュー点を使える()
    {
        var lib = new MusicLibrary(_dir.Path, new RecordingLogger());
        lib.Cues.SetHotCue("t", 1, 2);
        Assert.Single(lib.Cues.Cues("t"));
        Assert.True(File.Exists(Path.Combine(_dir.Path, LibraryStore.CuesFile)));
    }
}
