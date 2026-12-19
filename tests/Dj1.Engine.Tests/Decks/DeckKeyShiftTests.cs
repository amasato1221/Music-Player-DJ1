using Dj1.Engine.Decks;

namespace Dj1.Engine.Tests.Decks;

/// <summary>移調（デッキ_テスト仕様書 3.13）。</summary>
public class DeckKeyShiftTests
{
    private readonly FakeDecoder _decoder = new() { Handler = (_, _) => Tracks.Sine(4) };

    private static int Crossings(float[] buf)
    {
        int n = 0;
        for (int i = 1; i < buf.Length / 2; i++)
        {
            if (buf[2 * (i - 1)] < 0 && buf[2 * i] >= 0)
            {
                n++;
            }
        }

        return n;
    }

    [Fact]
    public void 移調は上下12半音まで()
    {
        var deck = new DeckPlayer(1, _decoder);
        Assert.Equal(0, deck.KeyShift);
        deck.KeyShift = 20;
        Assert.Equal(12, deck.KeyShift);
        deck.KeyShift = -20;
        Assert.Equal(-12, deck.KeyShift);
    }

    [Theory]
    [InlineData(true, 12, 0, 880)]       // キー固定オン: 1 オクターブ上
    [InlineData(true, -12, 0, 220)]      // 1 オクターブ下
    [InlineData(false, 12, 10, 968)]     // キー固定オフ: 速さで 1.1 倍、さらに 1 オクターブ上
    [InlineData(false, 0, 10, 484)]      // 移調なし（読む間隔を変える）
    public async Task 移調は速さを変えずに音程を変える(bool keyLock, int shift, double tempo, int hz)
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = keyLock, KeyShift = shift, TempoPercent = tempo };
        await deck.LoadedAsync();
        deck.PlayPause();
        deck.Pump(4800);
        var buf = deck.Pump(48000);
        Assert.InRange(Crossings(buf), hz * 0.97, hz * 1.03);

        // 位置は速さの分だけ進む（時間伸縮の遅れの分 ±0.05 秒）
        double expected = 1.1 * (1 + (tempo / 100));
        Assert.InRange(deck.PositionSeconds, expected - 0.05, expected + 0.05);
    }
}
