using Dj1.Library.Editing;

namespace Dj1.Library.Tests;

/// <summary>拍の線の手直しの計算と TAP（曲情報と元に戻す_テスト仕様書 3.5・3.6）。</summary>
public sealed class BeatGridEditingTests
{
    // G-01 判定: 最初の拍を 0〜1 拍未満にそろえる（120 BPM = 0.5 秒）
    [Theory]
    [InlineData(0.2, 0.2)]      // そのまま
    [InlineData(1.2, 0.2)]      // 1 拍より後 → 前へ
    [InlineData(-0.1, 0.4)]     // 負 → 後ろへ
    [InlineData(0.5, 0.0)]      // ちょうど 1 拍 → 0
    [InlineData(-0.5, 0.0)]     // 負のちょうど 1 拍 → 0
    [InlineData(0.4999999999, 0.0)] // 誤差で 1 拍ちょうどになった → 0
    public void 最初の拍をそろえる(double first, double expected)
        => Assert.Equal(expected, BeatGridEditing.Normalize(first, 120), 6);

    // G-02 BPM が範囲外・位置が数でないと例外
    [Theory]
    [InlineData(0.1, 29.9)]
    [InlineData(0.1, 300.1)]
    [InlineData(double.NaN, 120)]
    [InlineData(double.PositiveInfinity, 120)]
    public void そろえられない値は例外(double first, double bpm)
        => Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridEditing.Normalize(first, bpm));

    // G-03 ずらす（1ms・10ms、前後）
    [Theory]
    [InlineData(0.1, BeatGridEditing.FineStepSeconds, 0.101)]
    [InlineData(0.1, -BeatGridEditing.CoarseStepSeconds, 0.09)]
    [InlineData(0.005, -BeatGridEditing.CoarseStepSeconds, 0.495)]   // 0 を下回る → 1 拍分後ろ
    public void 拍の線をずらす(double first, double delta, double expected)
        => Assert.Equal(expected, BeatGridEditing.Shift(first, 120, delta), 6);

    // G-04 判定: 今の位置を拍にする（0 以上 / 負 / 数でない）
    [Fact]
    public void 位置を拍にする()
    {
        Assert.Equal(0.25, BeatGridEditing.AlignTo(10.25, 120), 6);
        Assert.Equal(0, BeatGridEditing.AlignTo(0, 120), 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridEditing.AlignTo(-0.1, 120));
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridEditing.AlignTo(double.NaN, 120));
    }

    // G-05 判定: 倍・半分（範囲内 / 範囲外の境界）
    [Theory]
    [InlineData(150, 300.0, 75.0)]
    [InlineData(150.02, null, 75.01)]   // 倍は 300.04 で範囲外
    [InlineData(60, 120.0, 30.0)]
    [InlineData(59.98, 119.96, null)]   // 半分は 29.99 で範囲外
    public void 倍と半分(double bpm, double? doubled, double? halved)
    {
        Assert.Equal(doubled, BeatGridEditing.Double(bpm));
        Assert.Equal(halved, BeatGridEditing.Half(bpm));
    }

    // T-01 TAP: 1 回目は出さず、2 回目から間隔の平均で出す
    [Fact]
    public void 叩いた間隔からBPMを出す()
    {
        var time = new FakeTime();
        var tap = new TapTempo(time);
        Assert.Null(tap.Tap());
        Assert.Equal(1, tap.Count);
        time.Now += TimeSpan.FromSeconds(0.5);
        Assert.Equal(120, tap.Tap());
        time.Now += TimeSpan.FromSeconds(0.4);
        Assert.Equal(133.33, tap.Tap());   // 平均 0.45 秒
        Assert.Equal(133.33, tap.Bpm);
        Assert.Null(new TapTempo().Tap());   // 本物の時刻でも作れる
    }

    // T-02 判定: 2 秒より空いた → 数え直す（ちょうど 2 秒は続ける）。時計が戻った → 数え直す
    [Fact]
    public void 間が空いたら数え直す()
    {
        var time = new FakeTime();
        var tap = new TapTempo(time);
        tap.Tap();
        time.Now += TimeSpan.FromSeconds(2);
        Assert.Equal(30, tap.Tap());       // ちょうど 2 秒 → 続ける（30 BPM）
        time.Now += TimeSpan.FromSeconds(2.001);
        Assert.Null(tap.Tap());            // 空いた → 数え直し
        Assert.Equal(1, tap.Count);
        time.Now -= TimeSpan.FromSeconds(1);
        Assert.Null(tap.Tap());            // 時計が戻った → 数え直し
        Assert.Equal(1, tap.Count);
    }

    // T-03 直近 8 回分の間隔だけ使う
    [Fact]
    public void 直近8回の間隔で出す()
    {
        var time = new FakeTime();
        var tap = new TapTempo(time);
        tap.Tap();
        time.Now += TimeSpan.FromSeconds(1.5);   // 最初だけ遅い（40 BPM）
        tap.Tap();
        for (int i = 0; i < 8; i++)
        {
            time.Now += TimeSpan.FromSeconds(0.5);
            tap.Tap();
        }

        Assert.Equal(9, tap.Count);
        Assert.Equal(120, tap.Bpm);   // 遅い間隔は押し出された
    }

    // T-04 判定: 範囲外の BPM（間隔 0 / 速すぎ）は出さない。Reset で数え直す
    [Fact]
    public void 範囲外は出さない()
    {
        var time = new FakeTime();
        var tap = new TapTempo(time);
        tap.Tap();
        Assert.Null(tap.Tap());   // 間隔 0
        time.Now += TimeSpan.FromSeconds(0.1);
        Assert.Null(tap.Tap());   // 平均 0.05 秒 = 1200 BPM
        tap.Reset();
        Assert.Equal(0, tap.Count);
        Assert.Null(tap.Bpm);
    }
}
