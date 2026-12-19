using Dj1.Analysis.Models;

namespace Dj1.ViewModels.Tests;

/// <summary>SYNC とループの計算（デッキ_テスト仕様書 3.7）。</summary>
public class BeatMathTests
{
    [Theory]
    [InlineData(128, 128, 0)]
    [InlineData(125, 128, 2.4)]
    [InlineData(70, 140, 0)]       // 倍で合う
    [InlineData(140, 70, 0)]       // 半分で合う
    [InlineData(100, 128, 28)]     // そのまま（半分は -36%、倍は +156%）
    [InlineData(100, 210, 5)]      // 半分（105）が一番近い
    [InlineData(100, 45, -10)]     // 倍（90）が一番近い
    public void テンポは変える量が一番少ない合わせ方を選ぶ(double track, double master, double expected) =>
        Assert.Equal(expected, BeatMath.MatchTempoPercent(track, master), 10);

    [Theory]
    [InlineData(0, 6)]
    [InlineData(-6, 6)]
    [InlineData(6.01, 10)]
    [InlineData(-16, 16)]
    [InlineData(30, 50)]
    [InlineData(-50, 50)]
    public void テンポが入る一番狭い幅(double percent, int expected) => Assert.Equal(expected, BeatMath.RangeFor(percent));

    [Fact]
    public void どの幅にも入らなければ一番広い幅() => Assert.Equal(50, BeatMath.RangeFor(50.1));

    [Fact]
    public void 位置を拍の数に直す()
    {
        Assert.Equal(2, BeatMath.BeatsAt(new BeatGrid(120, 0.5), 1.5), 10);
        Assert.Throws<ArgumentNullException>(() => BeatMath.BeatsAt(null!, 0));
    }

    [Theory]
    [InlineData(10.25, 3.0, 0.25)]
    [InlineData(3.0, 10.25, -0.25)]
    [InlineData(1.6, 1.0, -0.4)]     // 0.6 進んでいる → 0.4 遅れているとみなす
    [InlineData(1.0, 1.6, 0.4)]
    [InlineData(1.5, 1.0, -0.5)]     // ちょうど半分は -0.5
    [InlineData(1.0, 1.5, -0.5)]
    [InlineData(2.0, 2.0, 0)]
    public void 拍のずれは半拍以内に折り返す(double master, double beats, double expected) =>
        Assert.Equal(expected, BeatMath.PhaseError(master, beats), 10);

    [Theory]
    [InlineData(0.1, 0.5, 10)]
    [InlineData(-0.1, 0.5, -10)]
    [InlineData(0.0019, 0.5, 0)]
    [InlineData(-0.0019, 0.5, 0)]
    [InlineData(0.002, 0.5, 0.2)]
    public void ずれを半秒でなくす揺らし(double error, double beatSeconds, double expected) =>
        Assert.Equal(expected, BeatMath.CorrectionPercent(error, beatSeconds), 10);

    [Theory]
    [InlineData(1.7, 4, 1.5)]       // 拍（0.5 秒ごと）の前の線
    [InlineData(1.5, 4, 1.5)]       // ちょうど拍の上
    [InlineData(1.7, 0.25, 1.625)]  // 1/4 拍（0.125 秒ごと）
    [InlineData(0.1, 4, 0)]         // 最初の拍より前は曲の頭より前にしない
    public void 自動ループの始めは前の区切りに揃える(double seconds, double beats, double expected) =>
        Assert.Equal(expected, BeatMath.LoopStart(new BeatGrid(120, 0.5), seconds, beats), 10);

    [Fact]
    public void 拍の線が無ければ例外() => Assert.Throws<ArgumentNullException>(() => BeatMath.LoopStart(null!, 0, 1));

    [Theory]
    [InlineData(0.25, "1/4")]
    [InlineData(0.5, "1/2")]
    [InlineData(1, "1")]
    [InlineData(32, "32")]
    public void 拍の数の表示(double beats, string expected) => Assert.Equal(expected, BeatMath.FormatBeats(beats));

    [Theory]
    [InlineData(0, false, 9, true, true)]     // 同じ番号（平行調、8長と8短）
    [InlineData(0, false, 7, false, true)]    // 同じ長調で番号が +1（8長と9長）
    [InlineData(4, false, 11, false, true)]   // 12 と 1 は隣（12長と1長）
    [InlineData(0, false, 4, true, false)]    // 番号は隣でも長調と短調（8長と9短）
    [InlineData(0, false, 2, false, false)]   // 同じ長調で番号が 2 離れる（8長と10長）
    [InlineData(0, false, 11, true, false)]   // 2 離れて長調と短調（8長と10短）
    public void キーの相性は同じ番号か同じ調で隣の番号(int tonicA, bool minorA, int tonicB, bool minorB, bool expected)
    {
        var a = new MusicalKey(tonicA, minorA);
        var b = new MusicalKey(tonicB, minorB);
        Assert.Equal(expected, BeatMath.KeysCompatible(a, b));
        Assert.Equal(expected, BeatMath.KeysCompatible(b, a));
    }

    [Fact]
    public void キーがnullなら例外()
    {
        var c = new MusicalKey(0, false);
        Assert.Throws<ArgumentNullException>(() => BeatMath.KeysCompatible(null!, c));
        Assert.Throws<ArgumentNullException>(() => BeatMath.KeysCompatible(c, null!));
    }
}
