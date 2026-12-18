using System.ComponentModel;
using Dj1.Analysis.Models;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;

namespace Dj1.ViewModels.Tests;

/// <summary>SYNC・マスター（デッキ_テスト仕様書 3.8）。</summary>
public class TempoSyncTests
{
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(8) };
    private readonly DjMixer _mixer = new();
    private readonly List<DeckSlotViewModel> _decks;
    private readonly TempoSync _sync;

    public TempoSyncTests()
    {
        _decks = [.. Enumerable.Range(1, 4).Select(n => new DeckSlotViewModel(
            new DeckPlayer(n, _decoder) { KeyLock = false }, new DeckSettings { KeyLockDefault = false }, new FixedTime(DateTimeOffset.UnixEpoch), () => null))];
        _sync = new TempoSync(_decks, _mixer);
    }

    internal static AnalysisResult Done(double bpm, double first = 0) => new(AnalysisStatus.Done, 60, new BeatGrid(bpm, first), null, WaveformData.Empty);

    /// <summary>曲を載せて解析の結果を入れる（音声スレッドの代わりに読み出す）。</summary>
    internal static async Task Ready(DeckSlotViewModel deck, double? bpm, double first = 0)
    {
        await deck.LoadFileAsync("/music/a.wav");
        Pump(deck);
        deck.ApplyAnalysis(bpm is double b ? Done(b, first) : null);
    }

    internal static void Pump(DeckSlotViewModel deck, int frames = 1)
    {
        deck.Deck.Read(new float[frames * 2]);
        deck.Refresh();
    }

    private async Task Play(DeckSlotViewModel deck, double? bpm, double at = 0)
    {
        await Ready(deck, bpm);
        deck.Deck.Seek(at);
        deck.PlayPauseCommand.Execute(null);
        Pump(deck);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TempoSync(null!, _mixer));
        Assert.Throws<ArgumentNullException>(() => new TempoSync(_decks, null!));
        Assert.Throws<ArgumentNullException>(() => _sync.SetMaster(null!));
    }

    [Fact]
    public async Task 再生中のデッキが無ければマスターなしでエフェクトは120BPM()
    {
        _mixer.Bpm = 90;
        await Ready(_decks[0], 128);
        _sync.Update();
        Assert.Null(_sync.Master);
        Assert.All(_decks, d => Assert.False(d.IsMaster));
        Assert.Equal(120, _mixer.Bpm);
    }

    [Fact]
    public async Task 拍の線がある再生中のデッキが自動でマスターになりエフェクトもそのBPM()
    {
        await Play(_decks[0], null);         // 拍の線がない
        await Play(_decks[2], 128);
        _decks[2].TempoPercent = 5;
        _sync.Update();
        Assert.Same(_decks[2], _sync.Master);
        Assert.True(_decks[2].IsMaster);
        Assert.False(_decks[0].IsMaster);
        Assert.Equal(128 * 1.05, _mixer.Bpm, 6);
    }

    [Fact]
    public async Task 曲と拍の線があるデッキだけマスターにできる()
    {
        var deck = _decks[1];
        Assert.False(deck.SetMasterCommand.CanExecute(null));
        Assert.False(_sync.SetMaster(deck));
        await Ready(deck, null);
        Assert.False(deck.SetMasterCommand.CanExecute(null));
        deck.ApplyAnalysis(Done(128));
        Assert.True(deck.SetMasterCommand.CanExecute(null));

        // 止まっていてもマスターにできる
        deck.SetMasterCommand.Execute(null);
        Assert.Same(deck, _sync.Master);
        Assert.True(deck.IsMaster);
    }

    [Fact]
    public async Task マスターの曲を下ろすとほかの再生中のデッキに移る()
    {
        await Ready(_decks[0], 128);
        Assert.True(_sync.SetMaster(_decks[0]));
        await Play(_decks[1], 120);
        _sync.Update();
        Assert.Same(_decks[0], _sync.Master);

        Assert.True(_decks[0].Deck.Eject());
        Pump(_decks[0]);
        _sync.Update();
        Assert.Same(_decks[1], _sync.Master);
        Assert.False(_decks[0].IsMaster);

        // 解析が無くなっても外れる
        _decks[1].ApplyAnalysis(null);
        _sync.Update();
        Assert.Null(_sync.Master);
    }

    [Fact]
    public async Task SYNCを入れるとすぐマスターのBPMにテンポを合わせる()
    {
        await Play(_decks[0], 128);
        _sync.Update();
        await Ready(_decks[1], 125);
        var changed = new List<string?>();
        _decks[1].PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _decks[1].ToggleSyncCommand.Execute(null);
        Assert.True(_decks[1].IsSyncOn);
        Assert.Equal(2.4, _decks[1].TempoPercent, 6);
        Assert.Equal(10, _decks[1].TempoRange);        // 入っていれば幅は変えない
        Assert.Contains(nameof(DeckSlotViewModel.BpmText), changed);

        // 同じなら知らせない
        changed.Clear();
        _sync.Update();
        Assert.DoesNotContain(nameof(DeckSlotViewModel.TempoPercent), changed);
    }

    [Fact]
    public async Task 幅に入らなければ幅を広げて合わせる()
    {
        await Play(_decks[0], 128);
        await Ready(_decks[1], 100);
        _decks[1].IsSyncOn = true;
        Assert.Equal(50, _decks[1].TempoRange);
        Assert.Equal(28, _decks[1].TempoPercent, 6);
        Assert.Equal(-50, _decks[1].TempoMinimum);
    }

    [Fact]
    public async Task マスターがテンポを変えるとSYNC中のデッキもついてくる()
    {
        await Play(_decks[0], 128);
        await Ready(_decks[1], 128);
        _decks[1].IsSyncOn = true;
        _decks[0].TempoPercent = 3;
        _sync.Update();
        Assert.Equal(3, _decks[1].TempoPercent, 6);
    }

    [Fact]
    public async Task 手でテンポを動かすとSYNCをやめるがマスターはやめない()
    {
        await Play(_decks[0], 128);
        await Ready(_decks[1], 128);
        _decks[1].IsSyncOn = true;
        _decks[1].Deck.SyncBendPercent = 3;
        _decks[1].TempoPercent = 1;
        Assert.False(_decks[1].IsSyncOn);
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);

        _decks[0].IsSyncOn = true;
        _decks[0].TempoPercent = 1;
        Assert.True(_decks[0].IsSyncOn);

        // 同じ値を入れても（動いていない）やめない
        _decks[1].IsSyncOn = true;
        _decks[1].TempoPercent = _decks[1].TempoPercent;
        Assert.True(_decks[1].IsSyncOn);
    }

    [Theory]
    [InlineData(1.0, 0.9, true)]      // 0.2 拍遅れている → 速める
    [InlineData(1.0, 1.1, false)]     // 0.2 拍進んでいる → 遅らせる
    public async Task 両方再生中なら拍の位置のずれを速さの揺らしで寄せる(double masterAt, double at, bool faster)
    {
        await Play(_decks[0], 120, masterAt);     // 1 拍 0.5 秒
        await Play(_decks[1], 120, at);
        _decks[1].IsSyncOn = true;
        _sync.Update();
        double expected = BeatMath.CorrectionPercent(BeatMath.PhaseError(masterAt * 2, at * 2), 0.5);
        Assert.Equal(Math.Clamp(expected, -10, 10), _decks[1].Deck.SyncBendPercent, 6);
        Assert.Equal(faster, _decks[1].Deck.SyncBendPercent > 0);
        Assert.Equal(0, _decks[0].Deck.SyncBendPercent);
    }

    [Fact]
    public async Task 倍のBPMどうしは合わせる側の拍に直して比べる()
    {
        await Play(_decks[0], 140, 1.0);
        await Play(_decks[1], 70, 1.0);
        _decks[1].IsSyncOn = true;
        _sync.Update();
        Assert.Equal(0, _decks[1].TempoPercent, 6);
        double masterBeats = 1.0 / (60.0 / 140) * 0.5;
        double expected = BeatMath.CorrectionPercent(BeatMath.PhaseError(masterBeats, 1.0 / (60.0 / 70)), 60.0 / 70);
        Assert.Equal(Math.Clamp(expected, -10, 10), _decks[1].Deck.SyncBendPercent, 6);
    }

    [Fact]
    public async Task 止まっているかジョグで揺らしている間は拍を寄せない()
    {
        await Play(_decks[0], 120, 1.0);
        await Ready(_decks[1], 120);
        _decks[1].Deck.Seek(0.9);
        Pump(_decks[1]);
        _decks[1].IsSyncOn = true;
        _decks[1].Deck.SyncBendPercent = 5;
        _sync.Update();
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);

        _decks[1].PlayPauseCommand.Execute(null);
        Pump(_decks[1]);
        _decks[1].Deck.BendPercent = 1;
        _sync.Update();
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);

        _decks[1].Deck.BendPercent = 0.5;
        _sync.Update();
        Assert.NotEqual(0, _decks[1].Deck.SyncBendPercent);

        // マスターが止まっていても寄せない
        _decks[1].Deck.BendPercent = 0;
        _decks[0].PlayPauseCommand.Execute(null);
        Pump(_decks[0]);
        _sync.Update();
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);
    }

    [Fact]
    public async Task SYNCを切るか拍の線が無いデッキやマスター自身は揺らさない()
    {
        await Play(_decks[0], 120, 1.0);
        await Play(_decks[1], 120, 0.9);
        await Play(_decks[2], null, 0.9);
        _decks[1].IsSyncOn = true;
        _decks[2].IsSyncOn = true;
        _decks[0].IsSyncOn = true;
        _decks[2].Deck.SyncBendPercent = 5;
        _decks[0].Deck.SyncBendPercent = 5;
        _sync.Update();
        Assert.NotEqual(0, _decks[1].Deck.SyncBendPercent);
        Assert.Equal(0, _decks[2].Deck.SyncBendPercent);
        Assert.Equal(0, _decks[0].Deck.SyncBendPercent);

        _decks[1].ToggleSyncCommand.Execute(null);
        Assert.False(_decks[1].IsSyncOn);
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);

        // マスターが無いときは全部 0
        _decks[3].Deck.SyncBendPercent = 5;
        _decks[3].IsSyncOn = true;
        Assert.Equal(0, _decks[3].Deck.SyncBendPercent);
    }

    [Fact]
    public async Task マスターなしでSYNCを入れても何もしない()
    {
        await Ready(_decks[1], 125);
        _decks[1].IsSyncOn = true;
        Assert.Null(_sync.Master);
        Assert.Equal(0, _decks[1].TempoPercent);
        Assert.Equal(0, _decks[1].Deck.SyncBendPercent);
    }

    [Fact]
    public async Task 同じ値ならSYNCとマスターの変化を知らせない()
    {
        await Ready(_decks[0], 128);
        var changed = new List<string?>();
        _decks[0].PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _decks[0].IsSyncOn = false;
        _sync.Update();
        Assert.DoesNotContain(nameof(DeckSlotViewModel.IsSyncOn), changed);
        Assert.DoesNotContain(nameof(DeckSlotViewModel.IsMaster), changed);
    }

    [Fact]
    public void メイン画面の更新でSYNCも合わせ直す()
    {
        var vm = new MainViewModel(new Dj1Settings(), _ => { }, new FixedTime(DateTimeOffset.UnixEpoch), _mixer);
        _mixer.Bpm = 90;
        vm.RefreshDecks();
        Assert.Equal(120, _mixer.Bpm);
        Assert.NotNull(vm.Sync);
    }
}

/// <summary>ループの操作（デッキ_テスト仕様書 3.9）。</summary>
public class DeckLoopViewModelTests
{
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(8) };
    private readonly DeckSlotViewModel _deck;

    public DeckLoopViewModelTests() =>
        _deck = new DeckSlotViewModel(new DeckPlayer(1, _decoder) { KeyLock = false }, new DeckSettings { KeyLockDefault = false }, new FixedTime(DateTimeOffset.UnixEpoch), () => null);

    private void At(double seconds)
    {
        _deck.Deck.Seek(seconds);
        TempoSyncTests.Pump(_deck);
    }

    [Fact]
    public void SYNCを受けるものが無くても入切できる()
    {
        _deck.Deck.SyncBendPercent = 3;
        _deck.IsSyncOn = true;
        Assert.True(_deck.IsSyncOn);
        _deck.IsSyncOn = false;
        Assert.Equal(0, _deck.Deck.SyncBendPercent);
    }

    [Fact]
    public async Task 自動ループは曲と拍の線があるときだけ押せる()
    {
        Assert.False(_deck.AutoLoopCommand.CanExecute(null));
        Assert.False(_deck.LoopInCommand.CanExecute(null));
        await TempoSyncTests.Ready(_deck, null);
        Assert.False(_deck.AutoLoopCommand.CanExecute(null));
        Assert.True(_deck.LoopInCommand.CanExecute(null));
        _deck.ApplyAnalysis(TempoSyncTests.Done(120, 0.5));
        Assert.True(_deck.AutoLoopCommand.CanExecute(null));
    }

    [Fact]
    public async Task 自動ループは前の拍から指定の拍の数で回りもう一度押すとやめる()
    {
        await TempoSyncTests.Ready(_deck, 120, 0.5);
        At(1.7);
        Assert.Equal("4", _deck.LoopBeatsText);
        _deck.AutoLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.True(_deck.IsLooping);
        Assert.Equal(1.5, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(3.5, _deck.Deck.LoopOutSeconds, 6);
        Assert.Equal(1.5 / 8, _deck.LoopStartProgress, 6);
        Assert.Equal(3.5 / 8, _deck.LoopEndProgress, 6);

        // 拍の線が無くなってもループ中ならやめられる
        _deck.ApplyAnalysis(null);
        Assert.True(_deck.AutoLoopCommand.CanExecute(null));
        _deck.AutoLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.False(_deck.IsLooping);
        Assert.Equal(0, _deck.LoopStartProgress);
        Assert.Equal(0, _deck.LoopEndProgress);
    }

    [Fact]
    public async Task 半分と倍は1_4拍から32拍までで端では何もしない()
    {
        await TempoSyncTests.Ready(_deck, 120);
        var changed = new List<string?>();
        _deck.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        for (int i = 0; i < 5; i++)
        {
            _deck.HalveLoopCommand.Execute(null);
        }

        Assert.Equal("1/4", _deck.LoopBeatsText);
        Assert.Contains(nameof(DeckSlotViewModel.LoopBeatsText), changed);
        for (int i = 0; i < 9; i++)
        {
            _deck.DoubleLoopCommand.Execute(null);
        }

        Assert.Equal("32", _deck.LoopBeatsText);
        Assert.Equal(32, _deck.LoopBeats);
    }

    [Fact]
    public async Task ループ中の半分と倍はループの長さも変える()
    {
        await TempoSyncTests.Ready(_deck, 120);
        At(1.0);
        _deck.AutoLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        _deck.HalveLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(1.0, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(2.0, _deck.Deck.LoopOutSeconds, 6);
        _deck.DoubleLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        _deck.DoubleLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(5.0, _deck.Deck.LoopOutSeconds, 6);
        Assert.Equal("8", _deck.LoopBeatsText);
    }

    [Fact]
    public async Task 手動ループは拍の線があれば一番近い拍に揃える()
    {
        await TempoSyncTests.Ready(_deck, 120);
        Assert.False(_deck.LoopOutCommand.CanExecute(null));
        At(1.1);
        var changed = new List<string?>();
        _deck.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _deck.LoopInCommand.Execute(null);
        Assert.True(_deck.IsLoopInSet);
        Assert.Contains(nameof(DeckSlotViewModel.IsLoopInSet), changed);
        Assert.True(_deck.LoopOutCommand.CanExecute(null));
        At(2.9);
        _deck.LoopOutCommand.Execute(null);
        Assert.False(_deck.IsLoopInSet);
        TempoSyncTests.Pump(_deck);
        Assert.True(_deck.IsLooping);
        Assert.Equal(1.0, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(3.0, _deck.Deck.LoopOutSeconds, 6);

        // ループ中の OUT は終わりを動かす
        At(1.6);
        Assert.True(_deck.LoopOutCommand.CanExecute(null));
        _deck.LoopOutCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(1.0, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(1.5, _deck.Deck.LoopOutSeconds, 6);
    }

    [Fact]
    public async Task 拍に揃えてINと同じになったら1拍のループにする()
    {
        await TempoSyncTests.Ready(_deck, 120);
        At(1.1);
        _deck.LoopInCommand.Execute(null);
        At(1.2);
        _deck.LoopOutCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(1.0, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(1.5, _deck.Deck.LoopOutSeconds, 6);
    }

    [Fact]
    public async Task 拍の線が無ければ押した位置のままで短すぎればループにしない()
    {
        await TempoSyncTests.Ready(_deck, null);
        At(1.13);
        _deck.LoopInCommand.Execute(null);
        At(2.27);
        _deck.LoopOutCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(1.13, _deck.Deck.LoopInSeconds, 4);
        Assert.Equal(2.27, _deck.Deck.LoopOutSeconds, 4);

        _deck.AutoLoopCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        At(3);
        _deck.LoopInCommand.Execute(null);
        _deck.LoopOutCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.False(_deck.IsLooping);
    }

    [Fact]
    public async Task 拍の線の頭より前で押してもマイナスにしない()
    {
        await TempoSyncTests.Ready(_deck, 120, 0.4);
        At(0);
        _deck.LoopInCommand.Execute(null);
        At(1.1);
        _deck.LoopOutCommand.Execute(null);
        TempoSyncTests.Pump(_deck);
        Assert.Equal(0, _deck.Deck.LoopInSeconds, 6);
        Assert.Equal(0.9, _deck.Deck.LoopOutSeconds, 6);
    }
}
