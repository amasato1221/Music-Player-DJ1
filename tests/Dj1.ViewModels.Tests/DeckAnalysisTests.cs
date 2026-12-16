using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Analysis;

namespace Dj1.ViewModels.Tests;

/// <summary>読み込みで例外を投げられる保存先（ほかは本物に任せる）。</summary>
internal sealed class ThrowingStore(IAnalysisStore inner) : IAnalysisStore
{
    public bool ThrowOnLoad { get; set; }

    public void Save(string trackId, AnalysisResult result, AnalysisOptions options) => inner.Save(trackId, result, options);

    public AnalysisResult? LoadCurrent(string trackId, AnalysisOptions options) =>
        ThrowOnLoad ? throw new IOException("読めない") : inner.LoadCurrent(trackId, options);

    public void Delete(string trackId) => inner.Delete(trackId);
}

/// <summary>
/// デッキの欄に解析の結果（BPM・キー・波形・拍の線）を入れるテスト。テスト仕様書 解析_テスト仕様書.md 7章 T-A87〜。
/// </summary>
public sealed class DeckAnalysisTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-deckan-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly MusicLibrary _lib;
    private readonly ThrowingStore _store;
    private readonly AnalysisQueue _queue;
    private readonly StubDecoder _decoder = new();

    public DeckAnalysisTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        _store = new ThrowingStore(new AnalysisStore(Path.Combine(_dir, "analysis")));
        _queue = new AnalysisQueue(new FakeAnalyzer(), _store, new ListLogger());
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

    private static readonly WaveformData Wave = new([10, 200], [20, 100], [30, 50]);

    private static AnalysisResult Done(MusicalKey? key, WaveformData? wave = null) =>
        new(AnalysisStatus.Done, 60, new BeatGrid(128, 0.1), key, wave ?? Wave);

    private DeckSlotViewModel Deck(int number = 1) => new(new DeckPlayer(number, _decoder), new DeckSettings(), _time, () => null);

    private static async Task Load(DeckSlotViewModel deck, string path)
    {
        await deck.LoadFileAsync(path);
        deck.Deck.Read(new float[960]);
        deck.Refresh();
    }

    private LibraryTrack Add(string title)
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return _lib.Tracks.Add(p, new TrackTags(title, "", "", "", 61), TrackSources.Local);
    }

    private LibraryAnalysisLink Link() => new(_lib, _queue, _store, a => a());

    // ---- デッキの欄 ----

    // 判定: 結果あり && Done（キーあり / なし）・失敗・null
    [Fact]
    public void T_A87_結果を入れると値と波形と拍の線を出し_失敗やnullは戻す()
    {
        var deck = Deck();
        deck.KeyNotation = KeyNotation.Circle;

        deck.ApplyAnalysis(Done(new MusicalKey(9, true)));
        Assert.Equal(128, deck.Bpm);
        Assert.Equal("8短", deck.KeyText);
        Assert.Equal(new BeatGrid(128, 0.1), deck.Grid);
        Assert.Same(Wave, deck.BandWaveform);
        Assert.True(deck.HasBandWaveform);

        deck.ApplyAnalysis(Done(null, WaveformData.Empty));   // キーなし・波形なし（音がない曲）
        Assert.Equal(DeckSlotViewModel.NoValueText, deck.KeyText);
        Assert.False(deck.HasBandWaveform);

        deck.ApplyAnalysis(Done(new MusicalKey(0, false)));
        deck.ApplyAnalysis(AnalysisResult.Failed("x"));
        Assert.Null(deck.Bpm);
        Assert.Equal(DeckSlotViewModel.NoValueText, deck.KeyText);
        Assert.Null(deck.Grid);
        Assert.Null(deck.BandWaveform);
        Assert.False(deck.HasBandWaveform);

        deck.ApplyAnalysis(Done(new MusicalKey(0, false)));
        deck.ApplyAnalysis(null);
        Assert.Null(deck.Bpm);
        Assert.Null(deck.BandWaveform);
    }

    [Fact]
    public async Task T_A88_曲が替わると知らせ_場所と長さを持ち_結果は消す()
    {
        var deck = Deck();
        int changed = 0;
        deck.TrackChanged += (_, _) => changed++;
        Assert.Null(deck.TrackPath);

        await Load(deck, "/music/a.wav");
        Assert.Equal(1, changed);
        Assert.Equal("/music/a.wav", deck.TrackPath);
        Assert.Equal(1, deck.TrackDuration, 3);

        deck.ApplyAnalysis(Done(new MusicalKey(0, false)));
        deck.Deck.Eject();
        deck.Deck.Read(new float[960]);   // 音声スレッドの代わりに読み出して下ろす
        deck.Refresh();
        Assert.Equal(2, changed);
        Assert.Null(deck.TrackPath);
        Assert.Equal(0, deck.TrackDuration);
        Assert.Null(deck.BandWaveform);
        deck.Refresh();   // 替わっていなければ知らせない
        Assert.Equal(2, changed);
    }

    // ---- 解析とのつなぎ ----

    [Fact]
    public async Task T_A89_保存済みの結果があればすぐデッキに入れる()
    {
        var a = Add("a");
        _store.Save(a.Id, Done(new MusicalKey(9, true)), _queue.Options);
        var deck = Deck();
        using var link = Link();
        link.AttachDecks([deck]);

        await Load(deck, a.Path);

        Assert.Equal("Am", deck.KeyText);
        Assert.True(deck.HasBandWaveform);
        Assert.Empty(_queue.PendingIds);
    }

    [Fact]
    public async Task T_A90_まだなら先頭で解析し_終わったらその曲のデッキにだけ入れる()
    {
        var a = Add("a");
        var b = Add("b");
        var c = Add("c");
        using var link = Link();
        link.EnqueueUnanalyzed();   // a, b, c の順で待つ
        var deck1 = Deck(1);
        var deck2 = Deck(2);
        link.AttachDecks([deck1, deck2]);

        await Load(deck1, c.Path);
        Assert.Equal([c.Id, a.Id, b.Id], _queue.PendingIds);

        link.Apply(new AnalysisCompletedEventArgs(a.Id, Done(new MusicalKey(0, false)), false));
        Assert.Null(deck1.Bpm);   // 別の曲の結果は入れない
        Assert.Null(deck2.Bpm);   // 曲の無いデッキにも入れない

        link.Apply(new AnalysisCompletedEventArgs(c.Id, Done(new MusicalKey(0, false)), false));
        Assert.Equal(128, deck1.Bpm);
        Assert.Equal("C", deck1.KeyText);
    }

    // 判定: 場所あり && ライブラリにある && 見つかる
    [Fact]
    public async Task T_A91_ライブラリにない曲と見つからない曲は何もしない()
    {
        var m = Add("m");
        _lib.Tracks.SetMissing(m.Id, true);
        var deck = Deck();
        using var link = Link();
        link.AttachDecks([deck]);   // 曲が無い（場所なし）

        await Load(deck, Path.Combine(_dir, "ほか.wav"));
        Assert.Empty(_queue.PendingIds);

        await Load(deck, m.Path);
        Assert.Empty(_queue.PendingIds);
        link.Apply(new AnalysisCompletedEventArgs(m.Id, Done(null), false));
        Assert.Null(deck.Bpm);
    }

    [Fact]
    public async Task T_A92_保存済みの結果が読めなければ解析し直す()
    {
        var a = Add("a");
        _store.Save(a.Id, Done(null), _queue.Options);
        _store.ThrowOnLoad = true;
        var deck = Deck();
        using var link = Link();
        link.AttachDecks([deck]);

        await Load(deck, a.Path);

        Assert.Equal([a.Id], _queue.PendingIds);
        Assert.Null(deck.Bpm);
    }

    [Fact]
    public async Task T_A93_同じデッキは2回つながない_入れ直し_止めた後は使わない()
    {
        var a = Add("a");
        var deck = Deck();
        deck.KeyNotation = KeyNotation.Name;
        var link = Link();
        Assert.Throws<ArgumentNullException>(() => link.AttachDecks(null!));
        link.AttachDecks([deck]);
        link.AttachDecks([deck]);

        await Load(deck, a.Path);
        Assert.Equal([a.Id], _queue.PendingIds);   // 2 回つないでも 1 回だけ

        // 表記を変えて入れ直す
        _store.Save(a.Id, Done(new MusicalKey(9, true)), _queue.Options);
        deck.KeyNotation = KeyNotation.Circle;
        link.RefreshDecks();
        Assert.Equal("8短", deck.KeyText);

        link.Dispose();
        _store.Save(a.Id, Done(new MusicalKey(0, false)), _queue.Options);
        deck.Deck.Eject();
        deck.Deck.Read(new float[960]);   // 音声スレッドの代わりに読み出して下ろす
        deck.Refresh();
        await Load(deck, a.Path);
        Assert.Null(deck.Bpm);   // 止めた後は結果を入れない
    }
}
