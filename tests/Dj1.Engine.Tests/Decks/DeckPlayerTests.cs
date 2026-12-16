using Dj1.Engine.Decks;

namespace Dj1.Engine.Tests.Decks;

/// <summary>デッキ（デッキ_テスト仕様書 3.3）。</summary>
public class DeckPlayerTests
{
    private readonly FakeDecoder _decoder = new();

    private DeckPlayer NewDeck() => new(1, _decoder) { KeyLock = false };

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void 番号は1から4(int number) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeckPlayer(number, _decoder));

    [Fact]
    public void 作った直後は曲なしで無音()
    {
        Assert.Throws<ArgumentNullException>(() => new DeckPlayer(1, null!));
        var deck = new DeckPlayer(4, _decoder);
        Assert.Equal(4, deck.Number);
        Assert.Equal(48000, deck.WaveFormat.SampleRate);
        Assert.Equal(2, deck.WaveFormat.Channels);
        Assert.Equal(DeckState.Empty, deck.State);
        Assert.Null(deck.Track);
        Assert.Equal(0, deck.DurationSeconds);
        Assert.True(deck.KeyLock);
        Assert.Equal(10, deck.TempoRange);
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void 曲なしの操作は何もしない()
    {
        var deck = NewDeck();
        deck.PlayPause();
        deck.CueDown();
        deck.Seek(1);
        deck.Nudge(1);
        deck.CueUp();
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        Assert.Equal(DeckState.Empty, deck.State);
        Assert.Equal(0, deck.PositionSeconds);
    }

    [Fact]
    public async Task 読み込み中の後で停止中になり頭が位置とCUE点()
    {
        var gate = new ManualResetEventSlim();
        _decoder.Handler = (_, _) =>
        {
            gate.Wait();
            return Tracks.Constant(2, 0.5f);
        };
        var deck = NewDeck();
        Assert.ThrowsAny<ArgumentException>(() => { _ = deck.LoadAsync(string.Empty); });
        var task = deck.LoadAsync("a.wav");
        Assert.Equal(DeckState.Loading, deck.State);
        gate.Set();
        Assert.Equal(LoadStatus.Loaded, (await task).Status);

        // 音声スレッドが載せ替えるまでは読み込み中のまま
        Assert.Equal(DeckState.Loading, deck.State);
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.NotNull(deck.Track);
        Assert.Equal(2, deck.DurationSeconds);
        Assert.Equal(0, deck.PositionSeconds);
        Assert.Equal(0, deck.CuePointSeconds);
    }

    [Fact]
    public async Task 読めなければ理由を返して曲なしに戻る()
    {
        _decoder.Handler = (_, _) => throw new TrackLoadException("ファイルが見つかりません");
        var deck = NewDeck();
        var outcome = await deck.LoadAsync("a.wav");
        Assert.Equal(new LoadOutcome(LoadStatus.Failed, "ファイルが見つかりません"), outcome);
        Assert.Equal(DeckState.Empty, deck.State);

        _decoder.Handler = (_, _) => throw new InvalidOperationException("x");
        outcome = await deck.LoadAsync("a.wav");
        Assert.Equal("読み込めない形式です（x）", outcome.Error);
    }

    [Fact]
    public async Task 読めなくても前の曲はそのまま()
    {
        var deck = await NewDeck().LoadedAsync();
        _decoder.Handler = (_, _) => throw new TrackLoadException("だめ");
        await deck.LoadAsync("b.wav");
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.NotNull(deck.Track);
    }

    [Fact]
    public async Task 再生中とCUEで鳴らしている間は読み込まない()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.PlayPause();
        deck.Pump();
        Assert.Equal(LoadStatus.Busy, (await deck.LoadAsync("b.wav")).Status);
        Assert.False(deck.Eject());

        deck.PlayPause();
        deck.CueDown();
        deck.Pump();
        Assert.Equal(DeckState.CuePreview, deck.State);
        Assert.Equal(LoadStatus.Busy, (await deck.LoadAsync("b.wav")).Status);
        Assert.False(deck.Eject());
    }

    [Fact]
    public async Task 読み込み中に次を読むと前は取りやめ_取り消しに従う読み込み()
    {
        var started = new ManualResetEventSlim();
        _decoder.Handler = (_, token) =>
        {
            started.Set();
            token.WaitHandle.WaitOne();
            token.ThrowIfCancellationRequested();
            return null!;
        };
        var deck = NewDeck();
        var first = deck.LoadAsync("a.wav");
        started.Wait();
        _decoder.Handler = (_, _) => Tracks.Constant(1, 0.5f);
        var second = deck.LoadAsync("b.wav");
        Assert.Equal(LoadStatus.Canceled, (await first).Status);
        Assert.Equal(LoadStatus.Loaded, (await second).Status);
        deck.Pump();
        Assert.Equal(DeckState.Paused, deck.State);
    }

    [Fact]
    public async Task 読み込み中に次を読むと前は取りやめ_取り消しを見ない読み込み()
    {
        var started = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        var old = Tracks.Constant(1, 0.1f);
        _decoder.Handler = (_, _) =>
        {
            started.Set();
            release.Wait();
            return old;
        };
        var deck = NewDeck();
        var first = deck.LoadAsync("a.wav");
        started.Wait();
        var newer = Tracks.Constant(1, 0.9f);
        _decoder.Handler = (_, _) => newer;
        var second = deck.LoadAsync("b.wav");
        Assert.Equal(LoadStatus.Loaded, (await second).Status);
        release.Set();
        Assert.Equal(LoadStatus.Canceled, (await first).Status);
        deck.Pump();
        Assert.Same(newer, deck.Track);
    }

    [Fact]
    public async Task 古い読み込みが失敗しても新しい読み込み中の印は消さない()
    {
        var started = new ManualResetEventSlim();
        var releaseOld = new ManualResetEventSlim();
        var releaseNew = new ManualResetEventSlim();
        _decoder.Handler = (_, _) =>
        {
            started.Set();
            releaseOld.Wait();
            throw new TrackLoadException("古い");
        };
        var deck = NewDeck();
        var first = deck.LoadAsync("a.wav");
        started.Wait();
        _decoder.Handler = (_, _) =>
        {
            releaseNew.Wait();
            return Tracks.Constant(1, 0.5f);
        };
        var second = deck.LoadAsync("b.wav");
        releaseOld.Set();
        Assert.Equal(LoadStatus.Failed, (await first).Status);
        Assert.Equal(DeckState.Loading, deck.State);
        releaseNew.Set();
        Assert.Equal(LoadStatus.Loaded, (await second).Status);
    }

    [Fact]
    public async Task 曲を下ろすと曲なし()
    {
        var deck = await NewDeck().LoadedAsync();
        Assert.True(deck.Eject());
        deck.Pump();
        Assert.Equal(DeckState.Empty, deck.State);
        Assert.Null(deck.Track);
    }

    [Fact]
    public async Task 再生と一時停止を切り替える()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.PlayPause();
        var buf = deck.Pump(1000);
        Assert.Equal(DeckState.Playing, deck.State);
        Assert.Equal(0.5f, buf[^1]);
        Assert.InRange(deck.PositionSeconds, 999.0 / 48000, 1001.0 / 48000);

        deck.PlayPause();
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.InRange(deck.PositionSeconds, 999.0 / 48000, 1001.0 / 48000);
    }

    [Fact]
    public async Task 再生の始めは5ミリ秒かけて大きくする()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.PlayPause();
        var buf = deck.Pump(DeckPlayer.RampFrames + 10);
        Assert.Equal(0f, buf[0]);
        Assert.Equal(0.25f, buf[DeckPlayer.RampFrames], 5);
        Assert.Equal(0.5f, buf[2 * DeckPlayer.RampFrames]);
        Assert.Equal(0.5f, buf[^1]);
    }

    [Fact]
    public async Task 停止中のCUEはその位置をCUE点にして押している間だけ鳴らす()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.Seek(0.5);
        deck.Pump(1);
        deck.CueDown();
        var buf = deck.Pump(4800);
        Assert.Equal(DeckState.CuePreview, deck.State);
        Assert.Equal(0.5, deck.CuePointSeconds, 6);
        Assert.Equal(0.5f, buf[^1]);
        Assert.InRange(deck.PositionSeconds, 0.59, 0.61);

        // もう一度押しても変わらない
        deck.CueDown();
        deck.Pump(1);
        Assert.Equal(DeckState.CuePreview, deck.State);

        deck.CueUp();
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.Equal(0.5, deck.PositionSeconds, 6);
    }

    [Fact]
    public async Task 再生中のCUEはCUE点へ戻って止まる()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.PlayPause();
        deck.Pump(4800);
        deck.CueDown();
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.Equal(0, deck.PositionSeconds);

        // 離しても何も起きない
        deck.CueUp();
        deck.Pump();
        Assert.Equal(DeckState.Paused, deck.State);
    }

    [Fact]
    public async Task CUEで鳴らしている間に再生を押すとそのまま再生を続ける()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.CueDown();
        deck.Pump(4800);
        deck.PlayPause();
        deck.CueUp();
        var buf = deck.Pump(4800);
        Assert.Equal(DeckState.Playing, deck.State);
        Assert.Equal(0.5f, buf[0]);
        Assert.InRange(deck.PositionSeconds, 0.19, 0.21);
    }

    [Fact]
    public async Task 位置の移動は曲の範囲に収める()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.Seek(-1);
        deck.Pump(1);
        Assert.Equal(0, deck.PositionSeconds);
        deck.Seek(5);
        deck.Pump(1);
        Assert.Equal(1, deck.PositionSeconds);
        deck.Nudge(-0.25);
        deck.Pump(1);
        Assert.Equal(0.75, deck.PositionSeconds, 6);
        deck.Nudge(-5);
        deck.Pump(1);
        Assert.Equal(0, deck.PositionSeconds);
        deck.Nudge(5);
        deck.Pump(1);
        Assert.Equal(1, deck.PositionSeconds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 曲の終わりで止まる(bool keyLock)
    {
        var deck = await NewDeck().LoadedAsync();
        deck.KeyLock = keyLock;
        deck.Seek(0.9);
        deck.PlayPause();
        var buf = deck.Pump(48000);
        Assert.Equal(DeckState.Paused, deck.State);
        Assert.Equal(1, deck.PositionSeconds);
        Assert.Equal(0f, buf[^1]);

        // 終わりで再生を押してもすぐ止まる
        deck.PlayPause();
        deck.Pump();
        Assert.Equal(DeckState.Paused, deck.State);
    }

    [Fact]
    public async Task CUEで鳴らしている間に終わりへ来たら離すまで無音で待つ()
    {
        var deck = await NewDeck().LoadedAsync();
        deck.Seek(0.95);
        deck.Pump(1);
        deck.CueDown();
        deck.Pump(48000);
        Assert.Equal(DeckState.CuePreview, deck.State);
        Assert.All(deck.Pump(), v => Assert.Equal(0f, v));
        deck.CueUp();
        deck.Pump(1);
        Assert.Equal(0.95, deck.PositionSeconds, 6);
    }

    [Fact]
    public void テンポの幅は4種類で狭めると今のテンポも収める()
    {
        var deck = NewDeck();
        Assert.Equal([6, 10, 16, 50], DeckPlayer.TempoRanges);
        Assert.Throws<ArgumentOutOfRangeException>(() => deck.TempoRange = 8);
        deck.TempoRange = 50;
        deck.TempoPercent = 40;
        Assert.Equal(40, deck.TempoPercent);
        deck.TempoPercent = -80;
        Assert.Equal(-50, deck.TempoPercent);
        deck.TempoRange = 6;
        Assert.Equal(-6, deck.TempoPercent);
        deck.TempoPercent = 7;
        Assert.Equal(6, deck.TempoPercent);
    }

    [Fact]
    public void ジョグの揺らしは20パーセントまでで速さに足す()
    {
        var deck = NewDeck();
        deck.BendPercent = 30;
        Assert.Equal(20, deck.BendPercent);
        deck.BendPercent = -30;
        Assert.Equal(-20, deck.BendPercent);
        deck.TempoRange = 50;
        deck.TempoPercent = -50;
        Assert.Equal(0.3, deck.Rate, 9);
        deck.BendPercent = 0;
        deck.TempoPercent = 10;
        Assert.Equal(1.1, deck.Rate, 9);
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(10, 1.1)]
    [InlineData(-10, 0.9)]
    public async Task キー固定オフは読む間隔を変えて速さと音程を一緒に変える(double tempo, double rate)
    {
        _decoder.Handler = (_, _) => Tracks.Ramp(2);
        var deck = await NewDeck().LoadedAsync();
        deck.TempoPercent = tempo;
        deck.PlayPause();
        var buf = deck.Pump(48000);
        Assert.Equal(rate, deck.PositionSeconds, 3);

        // 直線の音は補間しても直線のまま（n 番目の出力 = n × 速さ ÷ 1,000,000）
        int n = 30000;
        Assert.Equal(n * rate / 1_000_000, buf[2 * n], 4);
        Assert.Equal(buf[2 * n], buf[(2 * n) + 1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(-10)]
    public async Task キー固定オンは音程を保って速さだけ変える(double tempo)
    {
        _decoder.Handler = (_, _) => Tracks.Sine(4);
        var deck = new DeckPlayer(1, _decoder);
        await deck.LoadedAsync();
        deck.TempoPercent = tempo;
        deck.PlayPause();
        deck.Pump(4800);
        var buf = deck.Pump(48000);

        // 位置は速さの分だけ進む（時間伸縮の遅れの分だけ前後するので 0.05 秒まで許す）
        Assert.InRange(deck.PositionSeconds, (1.1 * (1 + (tempo / 100))) - 0.05, (1.1 * (1 + (tempo / 100))) + 0.05);

        // 音程（0 を上向きに通る回数 ≒ 440Hz）は変わらない
        int crossings = 0;
        for (int i = 1; i < 48000; i++)
        {
            if (buf[2 * (i - 1)] < 0 && buf[2 * i] >= 0)
            {
                crossings++;
            }
        }

        Assert.InRange(crossings, 430, 450);
    }

    [Fact]
    public async Task 再生中にキー固定を切り替えても位置が続く()
    {
        _decoder.Handler = (_, _) => Tracks.Sine(4);
        var deck = await NewDeck().LoadedAsync();
        deck.PlayPause();
        deck.Pump(24000);
        Assert.Equal(0.5, deck.PositionSeconds, 3);

        deck.KeyLock = true;
        deck.Pump(24000);
        Assert.InRange(deck.PositionSeconds, 0.95, 1.05);

        deck.KeyLock = false;
        double before = deck.PositionSeconds;
        deck.Pump(24000);
        Assert.Equal(before + 0.5, deck.PositionSeconds, 3);
    }

    [Fact]
    public async Task キー固定オンでCUEを押すとすぐCUE点から鳴る()
    {
        _decoder.Handler = (_, _) => Tracks.Sine(4);
        var deck = new DeckPlayer(1, _decoder);
        await deck.LoadedAsync();
        deck.Seek(1);
        deck.Pump(1);
        deck.CueDown();
        var buf = deck.Pump(4800);
        Assert.Contains(buf, v => Math.Abs(v) > 0.3f);
        Assert.InRange(deck.PositionSeconds, 1.0, 1.15);
    }

    [Fact]
    public void 補間は端の点を通る()
    {
        Assert.Equal(2f, DeckPlayer.Hermite(1, 2, 3, 4, 0));
        Assert.Equal(3f, DeckPlayer.Hermite(1, 2, 3, 4, 1), 5);
        Assert.Equal(2.5f, DeckPlayer.Hermite(1, 2, 3, 4, 0.5f), 5);
    }

    [Theory]
    [InlineData(DeckState.Empty, false)]
    [InlineData(DeckState.Loading, false)]
    [InlineData(DeckState.Paused, false)]
    [InlineData(DeckState.Playing, true)]
    [InlineData(DeckState.CuePreview, true)]
    public void 鳴らしている状態は再生中とCUEの間だけ(DeckState state, bool expected) =>
        Assert.Equal(expected, DeckPlayer.IsSounding(state));
}
