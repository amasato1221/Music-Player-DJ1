using System.ComponentModel;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.Library.Models;
using Dj1.Library.Storage;
using Dj1.Tests.Shared;

namespace Dj1.ViewModels.Tests;

/// <summary>ホットキュー・メモリーキュー・ビートジャンプ・移調とキーの相性（デッキ_テスト仕様書 3.13〜3.16）。</summary>
public sealed class DeckCueKeyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-cue-" + Guid.NewGuid().ToString("N"));
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(8) };
    private readonly CueRepository _store;

    public DeckCueKeyTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new CueRepository(new LibraryStore(_dir, new ListLogger()));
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

    private DeckSlotViewModel NewDeck(int number = 1) => new(
        new DeckPlayer(number, _decoder) { KeyLock = false }, new DeckSettings { KeyLockDefault = false },
        new FixedTime(DateTimeOffset.UnixEpoch), () => null);

    private static void Pump(DeckSlotViewModel deck) => TempoSyncTests.Pump(deck);

    /// <summary>曲を載せる（trackId を渡せばライブラリの曲）。</summary>
    private static async Task Load(DeckSlotViewModel deck, string? trackId = null, string path = "/music/a.wav")
    {
        await deck.LoadFileAsync(path, null, null, trackId);
        Pump(deck);
    }

    /// <summary>止めたまま位置を動かす（音声スレッドの代わりに読み出す）。</summary>
    private static void MoveTo(DeckSlotViewModel deck, double seconds)
    {
        deck.Deck.Seek(seconds);
        Pump(deck);
    }

    private static AnalysisResult WithKey(MusicalKey? key, double bpm = 120) =>
        new(AnalysisStatus.Done, 8, new BeatGrid(bpm, 0), key, WaveformData.Empty);

    // ---- ホットキュー（3.13） ----

    [Fact]
    public void ホットキューはAからHの8個で空きなら色なし()
    {
        var deck = NewDeck();
        Assert.Equal(["A", "B", "C", "D", "E", "F", "G", "H"], deck.HotCues.Select(h => h.Label));
        Assert.Equal(Enumerable.Range(0, 8), deck.HotCues.Select(h => h.Color));
        Assert.All(deck.HotCues, h =>
        {
            Assert.False(h.IsSet);
            Assert.Equal(-1, h.ShownColor);
            Assert.Contains("空き", h.ToolTip);
            Assert.False(h.DeleteCommand.CanExecute(null));
        });
    }

    [Fact]
    public void 曲が無ければホットキューを押しても何もしない()
    {
        var deck = NewDeck();
        deck.HotCues[0].PressCommand.Execute(null);
        Assert.False(deck.HotCues[0].IsSet);
        Assert.Equal(DeckState.Empty, deck.State);
    }

    [Fact]
    public async Task 空きのホットキューを押すと今の位置に置きもう一度押すとそこから再生する()
    {
        var deck = NewDeck();
        await Load(deck);
        MoveTo(deck, 2);
        var hot = deck.HotCues[2];
        var changed = new List<string?>();
        ((INotifyPropertyChanged)hot).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        hot.PressCommand.Execute(null);
        Assert.Equal(2, hot.Position!.Value, 3);
        Assert.True(hot.IsSet);
        Assert.Equal(2, hot.ShownColor);
        Assert.Contains("0:02.0", hot.ToolTip);
        Assert.True(hot.DeleteCommand.CanExecute(null));
        Assert.Contains(nameof(HotCueViewModel.IsSet), changed);
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.Single(deck.CueMarks);
        Assert.Equal(new CueMark(2.0 / 8, 2), deck.CueMarks[0]);

        // 置いた所から離れて押すと、そこへ戻って鳴り始める
        MoveTo(deck, 5);
        hot.PressCommand.Execute(null);
        Pump(deck);
        Assert.Equal(DeckState.Playing, deck.State);
        Assert.Equal(2, deck.Deck.PositionSeconds, 2);

        // 再生中に押しても止まらず戻るだけ
        MoveTo(deck, 4);
        hot.PressCommand.Execute(null);
        Pump(deck);
        Assert.Equal(DeckState.Playing, deck.State);
        Assert.Equal(2, deck.Deck.PositionSeconds, 2);
    }

    [Fact]
    public async Task ライブラリに無い曲のホットキューは載せている間だけで消せる()
    {
        var deck = NewDeck();
        deck.CueStore = _store;           // 保存先はあるが、曲がライブラリの曲でない
        await Load(deck);
        Assert.Null(deck.TrackId);
        MoveTo(deck, 1);
        deck.HotCues[0].PressCommand.Execute(null);
        Assert.True(deck.HotCues[0].IsSet);

        deck.HotCues[0].DeleteCommand.Execute(null);
        Assert.False(deck.HotCues[0].IsSet);
        Assert.Empty(deck.CueMarks);

        // 曲を載せ替えると手元のキュー点は消える
        deck.HotCues[1].PressCommand.Execute(null);
        deck.EjectCommand.Execute(null);
        Pump(deck);
        Assert.All(deck.HotCues, h => Assert.False(h.IsSet));
    }

    [Fact]
    public async Task ライブラリの曲のホットキューは保存され読み込み直しても残る()
    {
        var deck = NewDeck();
        deck.CueStore = _store;
        await Load(deck, "t1");
        Assert.Equal("t1", deck.TrackId);
        MoveTo(deck, 3);
        deck.HotCues[7].PressCommand.Execute(null);
        Assert.Equal(3, _store.Cues("t1").Single().PositionSeconds, 3);

        var other = NewDeck(2);
        other.CueStore = _store;
        await Load(other, "t1");
        Assert.Equal(3, other.HotCues[7].Position!.Value, 3);

        // 片方で消すともう片方にも映る（Changed で読み直す）
        deck.HotCues[7].DeleteCommand.Execute(null);
        Assert.Empty(_store.Cues("t1"));
        Assert.False(other.HotCues[7].IsSet);
    }

    [Fact]
    public async Task 元に戻すなどほかの曲のキュー点が変わっても読み直さない()
    {
        var deck = NewDeck();
        deck.CueStore = _store;
        await Load(deck, "t1");
        var before = deck.CueMarks;
        _store.SetHotCue("t2", 1, 1);
        Assert.Same(before, deck.CueMarks);

        // 同じ曲なら元に戻した分も映る
        var cue = _store.SetHotCue("t1", 1, 1);
        Assert.True(deck.HotCues[0].IsSet);
        _store.Delete(cue.Id);
        Assert.False(deck.HotCues[0].IsSet);
        _store.Restore(cue);
        Assert.True(deck.HotCues[0].IsSet);
    }

    [Fact]
    public async Task 保存先を後からつなぐとその曲のキュー点を読み外すと手元に戻る()
    {
        _store.SetHotCue("t1", 2, 4);
        var deck = NewDeck();
        await Load(deck, "t1");
        Assert.False(deck.HotCues[1].IsSet);

        deck.CueStore = _store;
        Assert.Same(_store, deck.CueStore);
        Assert.Equal(4, deck.HotCues[1].Position);

        deck.CueStore = null;
        Assert.False(deck.HotCues[1].IsSet);

        // 外した後は Changed を受け取らない
        _store.SetHotCue("t1", 3, 5);
        Assert.False(deck.HotCues[2].IsSet);
    }

    // ---- メモリーキュー（3.14） ----

    [Fact]
    public async Task 曲が無ければメモリーキューの操作はできない()
    {
        var deck = NewDeck();
        Assert.False(deck.MemoryCueCommand.CanExecute(null));
        Assert.False(deck.PreviousCueCommand.CanExecute(null));
        Assert.False(deck.NextCueCommand.CanExecute(null));
        await Load(deck);
        Assert.True(deck.MemoryCueCommand.CanExecute(null));
        Assert.True(deck.PreviousCueCommand.CanExecute(null));
        Assert.True(deck.NextCueCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("t1")]
    public async Task メモリーキューは置いた所で押すと消え前後へ移れる(string? trackId)
    {
        var deck = NewDeck();
        deck.CueStore = _store;
        await Load(deck, trackId);
        foreach (double at in new[] { 5.0, 1.0, 3.0 })
        {
            MoveTo(deck, at);
            deck.MemoryCueCommand.Execute(null);
        }

        Assert.Equal([1.0, 3.0, 5.0], deck.MemoryCues.Select(p => Math.Round(p, 3)));
        Assert.All(deck.CueMarks, m => Assert.Equal(-1, m.Color));

        // 3 秒の所（誤差 0.05 秒以内）で押すと消える
        MoveTo(deck, 3.03);
        deck.MemoryCueCommand.Execute(null);
        Assert.Equal([1.0, 5.0], deck.MemoryCues.Select(p => Math.Round(p, 3)));

        // 前・次へ。近すぎる点（0.05 秒以内）は飛ばす
        MoveTo(deck, 5.02);
        deck.PreviousCueCommand.Execute(null);
        Pump(deck);
        Assert.Equal(1, deck.Deck.PositionSeconds, 2);
        deck.PreviousCueCommand.Execute(null);   // 前は無い
        Pump(deck);
        Assert.Equal(1, deck.Deck.PositionSeconds, 2);
        deck.NextCueCommand.Execute(null);
        Pump(deck);
        Assert.Equal(5, deck.Deck.PositionSeconds, 2);
        deck.NextCueCommand.Execute(null);       // 次は無い
        Pump(deck);
        Assert.Equal(5, deck.Deck.PositionSeconds, 2);
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.Equal(trackId is null ? 0 : 2, _store.Cues("t1").Count);
    }

    // ---- ビートジャンプ（3.15） ----

    [Fact]
    public async Task ビートジャンプは拍の線があるときだけで拍の数は1と4と16を回る()
    {
        var deck = NewDeck();
        Assert.False(deck.BeatJumpBackCommand.CanExecute(null));
        await Load(deck);
        Assert.False(deck.BeatJumpForwardCommand.CanExecute(null));   // 拍の線がない
        deck.ApplyAnalysis(WithKey(null));
        Assert.True(deck.BeatJumpBackCommand.CanExecute(null));
        Assert.True(deck.BeatJumpForwardCommand.CanExecute(null));

        Assert.Equal(4, deck.BeatJumpBeats);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)deck).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        deck.CycleBeatJumpCommand.Execute(null);
        Assert.Equal(16, deck.BeatJumpBeats);
        Assert.Equal("16", deck.BeatJumpText);
        deck.CycleBeatJumpCommand.Execute(null);
        Assert.Equal(1, deck.BeatJumpBeats);
        deck.CycleBeatJumpCommand.Execute(null);
        Assert.Equal(4, deck.BeatJumpBeats);
        Assert.Contains(nameof(DeckSlotViewModel.BeatJumpText), changed);
    }

    [Fact]
    public async Task ビートジャンプは拍の数だけ進み戻りは頭より前へ行かない()
    {
        var deck = NewDeck();
        await Load(deck);
        deck.ApplyAnalysis(WithKey(null));    // 120BPM で 1 拍 0.5 秒
        MoveTo(deck, 1);
        deck.BeatJumpForwardCommand.Execute(null);
        Pump(deck);
        Assert.Equal(3, deck.Deck.PositionSeconds, 2);
        deck.BeatJumpBackCommand.Execute(null);
        Pump(deck);
        Assert.Equal(1, deck.Deck.PositionSeconds, 2);
        deck.BeatJumpBackCommand.Execute(null);
        Pump(deck);
        Assert.Equal(0, deck.Deck.PositionSeconds, 2);
    }

    [Fact]
    public async Task ループ中のビートジャンプはループごと動く()
    {
        var deck = NewDeck();
        await Load(deck);
        deck.ApplyAnalysis(WithKey(null));
        MoveTo(deck, 1);
        deck.AutoLoopCommand.Execute(null);    // 4 拍 = 1〜3 秒
        Pump(deck);
        Assert.True(deck.IsLooping);
        deck.BeatJumpForwardCommand.Execute(null);
        Pump(deck);
        Assert.True(deck.IsLooping);
        Assert.Equal(3, deck.Deck.LoopInSeconds, 3);
        Assert.Equal(5, deck.Deck.LoopOutSeconds, 3);
        Assert.Equal(3, deck.Deck.PositionSeconds, 2);
    }

    // ---- 移調とキーの相性（3.16） ----

    [Fact]
    public async Task 移調は半音ずつ最大12までで表示とキーが変わり押すと戻る()
    {
        var deck = NewDeck();
        await Load(deck);
        deck.ApplyAnalysis(WithKey(new MusicalKey(9, true)));    // Am
        Assert.Equal("Am", deck.KeyText);
        Assert.Equal("±0", deck.KeyShiftText);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)deck).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        deck.KeyUpCommand.Execute(null);
        deck.KeyUpCommand.Execute(null);
        Assert.Equal(2, deck.KeyShift);
        Assert.Equal(2, deck.Deck.KeyShift);
        Assert.Equal("+2", deck.KeyShiftText);
        Assert.Equal(new MusicalKey(11, true), deck.ShiftedKey);
        Assert.Equal("Bm（+2）", deck.KeyText);
        Assert.Contains(nameof(DeckSlotViewModel.ShiftedKey), changed);

        deck.ResetKeyCommand.Execute(null);
        deck.KeyDownCommand.Execute(null);
        Assert.Equal("-1", deck.KeyShiftText);
        Assert.Equal("G#m（-1）", deck.KeyText);

        // 端では変わらず、通知も出ない
        deck.KeyShift = -12;
        changed.Clear();
        deck.KeyDownCommand.Execute(null);
        Assert.Equal(-12, deck.KeyShift);
        Assert.DoesNotContain(nameof(DeckSlotViewModel.KeyShift), changed);
    }

    [Fact]
    public void キーが無ければ移調しても表示はなしのまま()
    {
        var deck = NewDeck();
        deck.KeyUpCommand.Execute(null);
        Assert.Null(deck.Key);
        Assert.Null(deck.ShiftedKey);
        Assert.Equal(DeckSlotViewModel.NoValueText, deck.KeyText);
    }

    [Fact]
    public async Task マスターとキーの相性が良いデッキに印が付く()
    {
        var mixer = new DjMixer();
        var decks = new List<DeckSlotViewModel> { NewDeck(1), NewDeck(2), NewDeck(3) };
        var sync = new TempoSync(decks, mixer);
        foreach (var d in decks)
        {
            await Load(d);
        }

        decks[0].ApplyAnalysis(WithKey(new MusicalKey(9, true)));   // Am（8短）
        decks[1].ApplyAnalysis(WithKey(new MusicalKey(4, true)));   // Em（9短）
        decks[2].ApplyAnalysis(WithKey(null));                      // キーなし
        sync.SetMaster(decks[0]);
        sync.Update();
        Assert.False(decks[0].IsKeyCompatible);   // マスター自身
        Assert.True(decks[1].IsKeyCompatible);
        Assert.False(decks[2].IsKeyCompatible);   // キーなし

        // 移調で離れると印が消える
        decks[1].KeyShift = 1;
        sync.Update();
        Assert.False(decks[1].IsKeyCompatible);

        // マスターのキーが無ければ付かない
        decks[1].KeyShift = 0;
        decks[0].ApplyAnalysis(WithKey(null));
        sync.Update();
        Assert.False(decks[1].IsKeyCompatible);
    }
}
