using Dj1.Library.Models;
using Dj1.Library.Storage;

namespace Dj1.Library.Tests;

/// <summary>パートの組（P1連携_テスト仕様書 3.1、T-L01〜L09）。</summary>
public sealed class StemRepositoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly LibraryStore _store;

    public StemRepositoryTests()
    {
        _store = new LibraryStore(_dir.Path, new RecordingLogger());
    }

    public void Dispose() => _dir.Dispose();

    private static StemSet Set(string trackId, params string[] kinds) => new()
    {
        TrackId = trackId,
        Folder = "f",
        Parts = [.. kinds.Select(k => new StemPart { Kind = k, Files = [k + ".wav"] })],
    };

    [Fact]
    public void T_L01_入れると保存され読み直せて同じ曲は置き換える()
    {
        var repo = new StemRepository(_store);
        var changed = new List<string>();
        repo.Changed += (_, id) => changed.Add(id);
        repo.Set(Set("t1", StemPartKinds.Drums));
        repo.Set(Set("t1", StemPartKinds.Vocals, StemPartKinds.Other));
        repo.Set(Set("t2", StemPartKinds.Bass));
        Assert.Equal(["t1", "t1", "t2"], changed);

        var again = new StemRepository(_store);
        Assert.Equal(2, again.All.Count);
        StemSet t1 = again.Get("t1")!;
        Assert.Equal([StemPartKinds.Vocals, StemPartKinds.Other], t1.Parts.Select(p => p.Kind));
        Assert.True(again.Has("t2"));
        Assert.False(again.Has("t3"));
        Assert.Null(again.Get("t3"));
    }

    [Fact]
    public void T_L02_外すとtrue_無ければfalseで知らせない()
    {
        var repo = new StemRepository(_store);
        repo.Set(Set("t1", StemPartKinds.Drums));
        int changed = 0;
        repo.Changed += (_, _) => changed++;
        Assert.True(repo.Remove("t1"));
        Assert.False(repo.Remove("t1"));
        Assert.Equal(1, changed);
        Assert.Empty(new StemRepository(_store).All);
    }

    [Fact]
    public void T_L03_引数の誤りは例外()
    {
        var repo = new StemRepository(_store);
        Assert.Throws<ArgumentNullException>(() => new StemRepository(null!));
        Assert.Throws<ArgumentNullException>(() => repo.Set(null!));
        Assert.Throws<ArgumentException>(() => repo.Set(new StemSet { TrackId = " ", Parts = [new StemPart()] }));
        Assert.Throws<ArgumentException>(() => repo.Set(new StemSet { TrackId = "t" }));
        Assert.ThrowsAny<ArgumentException>(() => repo.Get(""));
        Assert.ThrowsAny<ArgumentException>(() => repo.Remove(""));
    }

    [Fact]
    public void T_L04_組の探し方と全ファイル()
    {
        var set = new StemSet
        {
            Parts =
            [
                new StemPart { Kind = StemPartKinds.Drums, Files = ["d.wav"] },
                new StemPart { Kind = StemPartKinds.Other, Files = ["o.wav", "g.wav"] },
            ],
        };
        Assert.Equal(["o.wav", "g.wav"], set.Find(StemPartKinds.Other)!.Files);
        Assert.Null(set.Find(StemPartKinds.Vocals));
        Assert.Equal(["d.wav", "o.wav", "g.wav"], set.AllFiles);
        Assert.Equal(StemCreators.Dj1, set.CreatedBy);
    }

    [Theory]
    [InlineData(StemPartKinds.Vocals, "ボーカル", 0)]
    [InlineData(StemPartKinds.Drums, "ドラム", 1)]
    [InlineData(StemPartKinds.Bass, "ベース", 2)]
    [InlineData(StemPartKinds.Other, "その他", 3)]
    [InlineData("guitar", "guitar", -1)]
    public void T_L05_種類の表示名と並び(string kind, string name, int index)
    {
        Assert.Equal(name, StemPartKinds.DisplayName(kind));
        Assert.Equal(index, StemPartKinds.IndexOf(kind));
    }

    [Fact]
    public void T_L06_曲をライブラリから外すとパートの組も外れる()
    {
        var lib = new MusicLibrary(_dir.Path, new RecordingLogger(), new FakeTagReader(), new FakeTime());
        string path = _dir.Touch("a.mp3");
        var track = lib.Tracks.Add(path, Scanning.TrackTags.FromFileName(path), TrackSources.Local);
        lib.Stems.Set(Set(track.Id, StemPartKinds.Drums));
        Assert.True(lib.RemoveTrack(track.Id));
        Assert.False(lib.Stems.Has(track.Id));
        Assert.False(lib.RemoveTrack(track.Id));
    }
}
