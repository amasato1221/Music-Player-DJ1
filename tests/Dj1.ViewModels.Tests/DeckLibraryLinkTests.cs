using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.Tests;

/// <summary>ライブラリの「デッキへ読み込み」とデッキのつなぎ（MainViewModel.Library、デッキ_テスト仕様書 2.14）。</summary>
public sealed class DeckLibraryLinkTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-link-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.FromHours(9)));
    private readonly MusicLibrary _lib;

    public DeckLibraryLinkTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private LibraryViewModel NewVm() => new(_lib, () => [], new FakeDialogs(), a => a(), _time);

    private LibraryTrack AddTrack(string title, string artist = "")
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return _lib.Tracks.Add(p, new TrackTags(title, artist, "", "", 61), TrackSources.Local);
    }

    /// <summary>ライブラリをつないだメイン画面。デッキごとに読んだファイルを記録する。</summary>
    private (MainViewModel Main, DeckPlayer[] Decks, List<string>[] Decoded) NewMain()
    {
        var decoded = Enumerable.Range(0, 4).Select(_ => new List<string>()).ToArray();
        var decks = Enumerable.Range(0, 4).Select(i => new DeckPlayer(i + 1, new StubDecoder
        {
            Handler = (path, _) =>
            {
                lock (decoded[i])
                {
                    decoded[i].Add(path);
                }

                return StubDecoder.Track(1);
            },
        })).ToArray();
        return (new MainViewModel(new Dj1Settings(), _ => { }, _time, null, decks), decks, decoded);
    }

    private static int Count(List<string> list)
    {
        lock (list)
        {
            return list.Count;
        }
    }

    [Fact]
    public async Task デッキへ読み込みでその番号のデッキに曲名とアーティストごと載る()
    {
        LibraryTrack a = AddTrack("夜明け", artist: "誰か");
        var (main, decks, decoded) = NewMain();
        var vm = NewVm();
        main.Library = vm;
        vm.SelectedRow = vm.Rows[0];

        vm.LoadToDeckCommand.Execute(2);

        Assert.True(SpinWait.SpinUntil(() => Count(decoded[1]) == 1, TimeSpan.FromSeconds(10)));
        Assert.Equal([a.Path], decoded[1]);
        Assert.Equal(0, Count(decoded[0]) + Count(decoded[2]) + Count(decoded[3]));
        for (int i = 0; i < 1000 && !main.Deck2.HasTrack; i++)
        {
            decks[1].Read(new float[96]);
            main.RefreshDecks();
            await Task.Delay(5);
        }

        Assert.True(main.Deck2.HasTrack);
        Assert.Equal("夜明け", main.Deck2.TrackTitle);
        Assert.Equal("誰か", main.Deck2.Artist);
        Assert.Equal(a.Id, main.Deck2.TrackId);   // キュー点はこの ID で保存する
    }

    [Fact]
    public void ライブラリを入れ替えると前のライブラリからは読み込まない()
    {
        AddTrack("a");
        var (main, _, decoded) = NewMain();
        var first = NewVm();
        var second = NewVm();
        first.SelectedRow = first.Rows[0];
        second.SelectedRow = second.Rows[0];
        var changed = new List<string?>();
        main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        main.Library = first;
        main.Library = first;    // 同じものは入れ直さない（つなぎも 1 回だけ）
        main.Library = second;
        first.LoadToDeckCommand.Execute(1);
        Assert.Equal(2, changed.Count(n => n == nameof(MainViewModel.Library)));

        second.LoadToDeckCommand.Execute(3);
        Assert.True(SpinWait.SpinUntil(() => Count(decoded[2]) == 1, TimeSpan.FromSeconds(10)));
        Thread.Sleep(50);
        Assert.Equal(1, Count(decoded[2]));
        Assert.Equal(0, Count(decoded[0]));

        main.Library = null;
        second.LoadToDeckCommand.Execute(4);
        Thread.Sleep(50);
        Assert.Equal(0, Count(decoded[3]));
        Assert.Null(main.Library);
    }
}
