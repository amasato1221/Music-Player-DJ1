using Dj1.Engine.Decks;

namespace Dj1.Engine.Tests.Decks;

/// <summary>デッキのループと SYNC の揺らし（デッキ_テスト仕様書 3.6）。</summary>
public class DeckLoopTests
{
    private const int Sr = TrackAudio.SampleRate;
    private readonly FakeDecoder _decoder = new() { Handler = (_, _) => Tracks.Ramp(2) };

    private Task<DeckPlayer> LoadedAsync(bool keyLock = false) => new DeckPlayer(1, _decoder) { KeyLock = keyLock }.LoadedAsync();

    [Fact]
    public void SYNCの揺らしは10パーセントまでで速さに足す()
    {
        var deck = new DeckPlayer(1, _decoder);
        deck.SyncBendPercent = 30;
        Assert.Equal(10, deck.SyncBendPercent);
        deck.SyncBendPercent = -30;
        Assert.Equal(-10, deck.SyncBendPercent);
        deck.TempoPercent = 5;
        deck.BendPercent = 2;
        deck.SyncBendPercent = 1;
        Assert.Equal(1.08, deck.Rate, 10);
    }

    [Fact]
    public void 曲が無いときのループは何もしない()
    {
        var deck = new DeckPlayer(1, _decoder);
        deck.SetLoop(0, 1);
        deck.Pump(1);
        Assert.False(deck.IsLooping);
    }

    [Theory]
    [InlineData(0.5, 0.505)]
    [InlineData(0.5, 0.4)]
    [InlineData(double.NaN, 1)]
    [InlineData(3, 4)]
    public async Task 短すぎる逆向きのループは受け付けない(double inSec, double outSec)
    {
        var deck = await LoadedAsync();
        deck.SetLoop(inSec, outSec);
        deck.Pump(1);
        Assert.False(deck.IsLooping);
    }

    [Fact]
    public async Task ループは曲の範囲に収める()
    {
        var deck = await LoadedAsync();
        deck.SetLoop(-1, 100);
        deck.Pump(1);
        Assert.True(deck.IsLooping);
        Assert.Equal(0, deck.LoopInSeconds);
        Assert.Equal(2, deck.LoopOutSeconds);
    }

    [Fact]
    public async Task 終わりを過ぎていればループの長さで折り返す()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.35);
        deck.SetLoop(0.1, 0.2);
        deck.Pump(1);
        Assert.Equal(0.15, deck.PositionSeconds, 6);
        Assert.Equal(0.1, deck.LoopInSeconds, 6);
        Assert.Equal(0.2, deck.LoopOutSeconds, 6);
    }

    [Fact]
    public async Task 始めより前ならそこまで進んでからループする()
    {
        var deck = await LoadedAsync();
        deck.SetLoop(0.5, 0.6);
        deck.Pump(1);
        Assert.Equal(0, deck.PositionSeconds);
        deck.PlayPause();
        deck.Pump(Sr / 2);
        Assert.InRange(deck.PositionSeconds, 0.49, 0.51);
        for (int i = 0; i < 20; i++)
        {
            deck.Pump(Sr / 50);
            Assert.InRange(deck.PositionSeconds, 0.5, 0.6);
        }

        Assert.True(deck.IsLooping);
        Assert.Equal(DeckState.Playing, deck.State);
    }

    [Fact]
    public async Task キー固定オフはループの終わりで頭へ戻り5ミリ秒かけてつなぐ()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.1);
        deck.SetLoop(0.1, 0.2);
        deck.PlayPause();

        // 0.1 秒（4800 フレーム）で終わりに着く。次の 1 フレーム目は戻る前の続き（0.2 秒）の音
        var buf = deck.Pump(4800 + DeckPlayer.RampFrames + 10);
        Assert.Equal(0.2 * Sr / 1_000_000f, buf[2 * 4800], 6);

        // 半分のところは戻った先と続きを半分ずつ
        float head = ((0.1f * Sr) + (DeckPlayer.RampFrames / 2)) / 1_000_000f;
        float tail = ((0.2f * Sr) + (DeckPlayer.RampFrames / 2)) / 1_000_000f;
        Assert.Equal((head + tail) / 2, buf[2 * (4800 + (DeckPlayer.RampFrames / 2))], 5);

        // つなぎ終えたら戻った先の音だけ
        int after = 4800 + DeckPlayer.RampFrames + 5;
        Assert.Equal(((0.1f * Sr) + DeckPlayer.RampFrames + 5) / 1_000_000f, buf[2 * after], 5);
        Assert.InRange(deck.PositionSeconds, 0.1, 0.2);
    }

    [Fact]
    public async Task ループが曲の終わりまでなら続きは端の音でつなぐ()
    {
        var deck = await LoadedAsync();
        deck.Seek(1.9);
        deck.SetLoop(1.9, 2);
        deck.PlayPause();
        var buf = deck.Pump(4800 + 10);
        Assert.Equal(((2 * Sr) - 1) / 1_000_000f, buf[2 * 4800], 5);
        Assert.Equal(DeckState.Playing, deck.State);
    }

    [Fact]
    public async Task つなぎの途中でループをやめると戻った先の音だけにする()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.1);
        deck.SetLoop(0.1, 0.2);
        deck.PlayPause();
        deck.Pump(4800 + 10);
        deck.ExitLoop();
        var buf = deck.Pump(10);
        Assert.False(deck.IsLooping);
        Assert.Equal(((0.1f * Sr) + 10) / 1_000_000f, buf[0], 5);
    }

    [Fact]
    public async Task ループをやめると終わりを過ぎて続ける()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.1);
        deck.SetLoop(0.1, 0.2);
        deck.PlayPause();
        deck.Pump(2400);
        deck.ExitLoop();
        deck.Pump(4800);
        Assert.False(deck.IsLooping);
        Assert.InRange(deck.PositionSeconds, 0.249, 0.251);
    }

    [Fact]
    public async Task 範囲の中への移動はループを続け外への移動はやめる()
    {
        var deck = await LoadedAsync();
        deck.SetLoop(0.5, 1);
        deck.Seek(0.7);
        deck.Pump(1);
        Assert.True(deck.IsLooping);
        deck.Nudge(0.1);
        deck.Pump(1);
        Assert.True(deck.IsLooping);
        deck.Nudge(0.5);
        deck.Pump(1);
        Assert.False(deck.IsLooping);

        deck.SetLoop(0.5, 1);
        deck.Seek(0.2);
        deck.Pump(1);
        Assert.False(deck.IsLooping);
    }

    [Fact]
    public async Task CUE点がループの外ならCUEでループをやめる()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.7);
        deck.SetLoop(0.5, 1);
        deck.PlayPause();
        deck.Pump();
        deck.CueDown();
        deck.Pump(1);
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.False(deck.IsLooping);
        Assert.Equal(0, deck.PositionSeconds);
    }

    [Fact]
    public async Task CUEで鳴らしている間のループは離してCUE点へ戻っても続く()
    {
        var deck = await LoadedAsync();
        deck.Seek(0.7);
        deck.Pump(1);
        deck.CueDown();
        deck.SetLoop(0.5, 1);
        deck.Pump(480);
        deck.CueUp();
        deck.Pump(1);
        Assert.True(deck.IsLooping);
        Assert.Equal(0.7, deck.PositionSeconds, 6);
    }

    [Fact]
    public async Task 曲を載せ替える下ろすとループをやめる()
    {
        var deck = await LoadedAsync();
        deck.SetLoop(0.5, 1);
        deck.Pump(1);
        Assert.True(deck.IsLooping);
        await deck.LoadedAsync();
        Assert.False(deck.IsLooping);

        deck.SetLoop(0.5, 1);
        deck.Pump(1);
        Assert.True(deck.Eject());
        deck.Pump(1);
        Assert.False(deck.IsLooping);
    }

    [Fact]
    public async Task キー固定オンもループの範囲で回り続ける()
    {
        _decoder.Handler = (_, _) => Tracks.Sine(4);
        var deck = await LoadedAsync(keyLock: true);
        deck.Seek(1);
        deck.SetLoop(1, 1.5);
        deck.PlayPause();
        for (int i = 0; i < 100; i++)
        {
            var buf = deck.Pump(Sr / 50);
            Assert.InRange(deck.PositionSeconds, 1, 1.5);
            Assert.All(buf, v => Assert.InRange(v, -0.6f, 0.6f));
        }

        Assert.Equal(DeckState.Playing, deck.State);

        // やめるとその先へ進む
        deck.ExitLoop();
        deck.Pump(Sr);
        Assert.InRange(deck.PositionSeconds, 1.6, 2.6);
    }

    [Fact]
    public async Task キー固定オンで渡した位置が終わりを越えていても折り返す()
    {
        _decoder.Handler = (_, _) => Tracks.Sine(4);
        var deck = await LoadedAsync(keyLock: true);
        deck.Seek(1);
        deck.PlayPause();
        deck.Pump(Sr / 10);

        // 聞こえているのは 1.1 秒ごろ。時間伸縮へ渡した位置はもっと先にある
        double now = deck.PositionSeconds;
        deck.SetLoop(now - 0.05, now + 0.001);
        for (int i = 0; i < 50; i++)
        {
            deck.Pump(Sr / 100);
            Assert.InRange(deck.PositionSeconds, now - 0.05, now + 0.001);
        }
    }

    [Fact]
    public async Task キー固定オンで曲の終わりまでのループは続きを無音でつなぐ()
    {
        _decoder.Handler = (_, _) => Tracks.Constant(1, 0.5f);
        var deck = await LoadedAsync(keyLock: true);
        deck.Seek(0.5);
        deck.SetLoop(0.5, 1);
        deck.PlayPause();
        deck.Pump(Sr * 2);
        Assert.Equal(DeckState.Playing, deck.State);
        Assert.InRange(deck.PositionSeconds, 0.5, 1);
    }

    [Theory]
    [InlineData(5, 3, 2)]
    [InlineData(-1, 3, 2)]
    [InlineData(0, 3, 0)]
    public void 余りは0以上で長さ未満(double value, double length, double expected) =>
        Assert.Equal(expected, DeckPlayer.PositiveModulo(value, length), 10);
}
