using System.ComponentModel;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library.Models;
using Dj1.Library.Storage;
using Dj1.Tests.Shared;

namespace Dj1.ViewModels.Tests;

/// <summary>デッキのパート欄（F-22、P1連携_テスト仕様書 3.7、T-V01〜V14）。</summary>
public sealed class DeckStemPartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-stemvm-" + Guid.NewGuid().ToString("N"));
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(2) };
    private readonly StemRepository _stems;

    public DeckStemPartTests()
    {
        Directory.CreateDirectory(_dir);
        _stems = new StemRepository(new LibraryStore(_dir, new ListLogger()));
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

    private DeckSlotViewModel NewDeck(bool withStore = true)
    {
        var deck = new DeckSlotViewModel(
            new DeckPlayer(1, _decoder) { KeyLock = false }, new DeckSettings { KeyLockDefault = false },
            new FixedTime(DateTimeOffset.UnixEpoch), () => null);
        if (withStore)
        {
            deck.StemStore = _stems;
        }

        return deck;
    }

    private static void Pump(DeckSlotViewModel deck) => TempoSyncTests.Pump(deck);

    /// <summary>パートのファイルを作り、組を登録する（kinds のパートだけ）。</summary>
    private StemSet AddStems(string trackId, bool createFiles = true, params string[] kinds)
    {
        string folder = Path.Combine(_dir, "stems", trackId);
        Directory.CreateDirectory(folder);
        var set = new StemSet { TrackId = trackId, Folder = folder };
        foreach (string kind in kinds.Length == 0 ? StemPartKinds.All : kinds)
        {
            string file = Path.Combine(folder, kind + ".wav");
            if (createFiles)
            {
                File.WriteAllText(file, "x");
            }

            set.Parts.Add(new StemPart { Kind = kind, Files = [file] });
        }

        _stems.Set(set);
        return set;
    }

    [Fact]
    public void T_V01_パート欄は4つで名前と短い表示を持つ()
    {
        var deck = NewDeck();
        Assert.Equal(["Vo", "Dr", "Ba", "他"], deck.StemParts.Select(p => p.ShortLabel));
        Assert.Equal(["ボーカル", "ドラム", "ベース", "その他"], deck.StemParts.Select(p => p.Name));
        Assert.Equal(StemPartKinds.All, deck.StemParts.Select(p => p.Kind));
        Assert.Equal([0, 1, 2, 3], deck.StemParts.Select(p => p.Index));
        Assert.False(deck.HasStems);
        Assert.All(deck.StemParts, p =>
        {
            Assert.False(p.IsAvailable);
            Assert.False(p.ToggleMuteCommand.CanExecute(null));
            Assert.Equal(1, p.Level);
            Assert.True(p.IsOn);
        });
    }

    [Fact]
    public async Task T_V02_パートの組がある曲はパートで鳴らしパート欄を出す()
    {
        AddStems("t1");
        var deck = NewDeck();
        var seen = new List<string>();
        _decoder.Handler = (p, _) =>
        {
            lock (seen)
            {
                seen.Add(Path.GetFileName(p));
            }

            return StubDecoder.Track(2);
        };

        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);

        Assert.True(deck.HasStems);
        Assert.True(deck.Deck.HasStems);
        Assert.All(deck.StemParts, p => Assert.True(p.IsAvailable));
        Assert.Equal(["bass.wav", "drums.wav", "other.wav", "vocals.wav"], seen.Order());
        Assert.False(deck.HasError);
    }

    [Fact]
    public async Task T_V03_ボーカルの無い組はボーカルのボタンを灰色にする()
    {
        AddStems("t1", true, StemPartKinds.Drums, StemPartKinds.Bass, StemPartKinds.Other);
        var deck = NewDeck();
        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);

        Assert.True(deck.HasStems);
        Assert.Equal([false, true, true, true], deck.StemParts.Select(p => p.IsAvailable));
        Assert.Equal([false, true, true, true], deck.StemParts.Select(p => p.IsLit));
        deck.StemParts[1].IsMuted = true;
        Assert.False(deck.StemParts[1].IsLit);   // パートがあってもミュート中は点けない
        Assert.False(deck.StemParts[0].ToggleMuteCommand.CanExecute(null));
        Assert.True(deck.StemParts[1].ToggleMuteCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false, null)]   // 置き場所なし（ライブラリなし）
    [InlineData(true, null)]    // 曲の ID なし（ファイルから開いた）
    [InlineData(true, "t9")]    // 組の無い曲
    public async Task T_V04_パートの組が無ければ元の曲で鳴らす(bool withStore, string? trackId)
    {
        AddStems("t1");
        var deck = NewDeck(withStore);
        await deck.LoadFileAsync("/music/a.wav", "曲", null, trackId);
        Pump(deck);

        Assert.False(deck.HasStems);
        Assert.False(deck.Deck.HasStems);
        Assert.All(deck.StemParts, p => Assert.False(p.IsAvailable));
        Assert.False(deck.HasError);
        Assert.Equal("曲", deck.TrackTitle);
    }

    [Fact]
    public async Task T_V05_パートのファイルが無ければ元の曲で鳴らして知らせる()
    {
        AddStems("t1", createFiles: false);
        var deck = NewDeck();
        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);

        Assert.False(deck.HasStems);
        Assert.True(deck.HasError);
        Assert.Equal(DeckSlotViewModel.StemFilesMissingText, deck.ErrorText);
    }

    [Fact]
    public async Task T_V06_パートを読めなければ元の曲で鳴らして理由を知らせる()
    {
        AddStems("t1");
        var deck = NewDeck();
        _decoder.Handler = (p, _) => p.EndsWith("drums.wav", StringComparison.Ordinal) ? throw new InvalidDataException("壊れています") : StubDecoder.Track(2);

        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);

        Assert.False(deck.HasStems);
        Assert.NotNull(deck.Deck.Track);
        Assert.True(deck.HasError);
        Assert.StartsWith("パートを読めないため、元の曲で鳴らします（", deck.ErrorText);
    }

    [Fact]
    public async Task T_V07_パートも元の曲も読めなければ読み込みの失敗だけを出す()
    {
        AddStems("t1", createFiles: false);
        var deck = NewDeck();
        _decoder.Handler = (_, _) => throw new InvalidDataException("読めません");

        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);

        Assert.Null(deck.Deck.Track);
        Assert.True(deck.HasError);
        Assert.DoesNotContain("元の曲で鳴らします", deck.ErrorText);
    }

    [Fact]
    public async Task T_V08_ミュートと音量はデッキのパートの音量になる()
    {
        AddStems("t1");
        var deck = NewDeck();
        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);
        var vocals = deck.StemParts[0];
        var changed = new List<string?>();
        vocals.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vocals.Level = 0.5;
        Assert.Equal(0.5f, deck.Deck.GetStemLevel(0));

        vocals.ToggleMuteCommand.Execute(null);
        Assert.True(vocals.IsMuted);
        Assert.False(vocals.IsOn);
        Assert.Equal(0f, deck.Deck.GetStemLevel(0));
        Assert.Equal("ボーカル（ミュート中）", vocals.AccessibleName);
        Assert.Contains(nameof(StemPartViewModel.IsOn), changed);
        Assert.Contains(nameof(StemPartViewModel.IsLit), changed);
        Assert.Contains(nameof(StemPartViewModel.AccessibleName), changed);

        vocals.ToggleMuteCommand.Execute(null);
        Assert.Equal(0.5f, deck.Deck.GetStemLevel(0));
        Assert.Equal("ボーカル", vocals.AccessibleName);
    }

    [Theory]
    [InlineData(-0.5, 0)]
    [InlineData(1.5, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(0.25, 0.25)]
    public void T_V09_音量は0から1に収める(double value, double expected)
    {
        var part = NewDeck().StemParts[1];
        part.Level = 0.7;
        part.Level = value;
        Assert.Equal(expected, part.Level);
    }

    [Fact]
    public void T_V10_同じ値なら知らせない()
    {
        var part = NewDeck().StemParts[2];
        int count = 0;
        part.PropertyChanged += (_, _) => count++;
        part.Level = 1;
        part.IsMuted = false;
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task T_V11_新しい曲を載せるとパートの音量とミュートを戻す()
    {
        AddStems("t1");
        var deck = NewDeck();
        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);
        deck.StemParts[1].Level = 0.2;
        deck.StemParts[1].IsMuted = true;

        await deck.LoadFileAsync("/music/b.wav", "曲2", null, "t1");
        Pump(deck);

        Assert.Equal(1, deck.StemParts[1].Level);
        Assert.False(deck.StemParts[1].IsMuted);
        Assert.Equal(1f, deck.Deck.GetStemLevel(1));
    }

    [Fact]
    public async Task T_V12_パートの曲から元の曲に替えるとパート欄を隠す()
    {
        AddStems("t1");
        var deck = NewDeck();
        await deck.LoadFileAsync("/music/a.wav", "曲", null, "t1");
        Pump(deck);
        Assert.True(deck.HasStems);

        await deck.LoadFileAsync("/music/b.wav", "曲2", null, null);
        Pump(deck);

        Assert.False(deck.HasStems);
        Assert.All(deck.StemParts, p => Assert.False(p.IsAvailable));
    }

    [Fact]
    public void T_V13_StemFilesは種類の順に並べ知らない種類は無視する()
    {
        var set = new StemSet
        {
            Parts =
            [
                new StemPart { Kind = StemPartKinds.Other, Files = ["o1", "o2"] },
                new StemPart { Kind = "piano", Files = ["p"] },
                new StemPart { Kind = StemPartKinds.Vocals, Files = ["v"] },
            ],
        };

        var files = DeckSlotViewModel.StemFiles(set);

        Assert.Equal(4, files.Count);
        Assert.Equal(["v"], files[0]);
        Assert.Null(files[1]);
        Assert.Null(files[2]);
        Assert.Equal(["o1", "o2"], files[3]);
    }

    [Fact]
    public void T_V14_パートの無いボタンでは切り替えられないが値は覚える()
    {
        var part = NewDeck().StemParts[3];
        Assert.False(part.ToggleMuteCommand.CanExecute(null));
        int raised = 0;
        part.ToggleMuteCommand.CanExecuteChanged += (_, _) => raised++;
        part.IsAvailable = true;
        part.IsAvailable = true;
        Assert.Equal(1, raised);
        Assert.True(part.ToggleMuteCommand.CanExecute(null));
    }
}
