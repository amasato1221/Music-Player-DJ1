using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

public sealed class HistoryRepositoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeTime _time = new();
    private readonly LibraryStore _store;

    public HistoryRepositoryTests()
    {
        _store = new LibraryStore(_dir.Path, new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 記録すると保存され地域の日付で分かれる()
    {
        var repo = new HistoryRepository(_store, _time);
        int changed = 0;
        repo.Changed += (_, _) => changed++;

        // UTC 14:59 は日本時間の 23:59（12/15）、UTC 15:00 は 0:00（12/16）
        _time.Now = new DateTimeOffset(2026, 12, 15, 14, 59, 0, TimeSpan.Zero);
        var a = repo.Record("t1", 1);
        _time.Now = new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);
        var b = repo.Record("t2", 4);
        var c = repo.Record("t1", 2);

        Assert.Equal((1, 2, 3), (a.Id, b.Id, c.Id));
        Assert.Equal(3, changed);
        Assert.Equal(new DateOnly(2026, 12, 16), repo.Today);
        var again = new HistoryRepository(_store, _time);
        Assert.Equal([new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 15)], again.Days());
        Assert.Equal(["t1"], again.ForDay(new DateOnly(2026, 12, 15)).Select(e => e.TrackId));
        Assert.Equal(["t2", "t1"], again.ForDay(new DateOnly(2026, 12, 16)).Select(e => e.TrackId));
        Assert.Equal(4, again.ForDay(new DateOnly(2026, 12, 16))[0].Deck);
        Assert.Empty(again.ForDay(new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void 知らせる相手がいなくても記録できる()
    {
        Assert.Equal(1, new HistoryRepository(_store, _time).Record("t", 1).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void デッキの番号は1から4(int deck)
    {
        var repo = new HistoryRepository(_store, _time);
        Assert.Throws<ArgumentOutOfRangeException>(() => repo.Record("t", deck));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new HistoryRepository(null!, _time));
        Assert.Throws<ArgumentNullException>(() => new HistoryRepository(_store, null!));
        Assert.Throws<ArgumentException>(() => new HistoryRepository(_store, _time).Record(" ", 1));
    }
}
