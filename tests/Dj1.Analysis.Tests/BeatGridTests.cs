using Dj1.Analysis.Models;

namespace Dj1.Analysis.Tests;

/// <summary>拍の線（テスト仕様書 T-A07〜A09）。</summary>
public class BeatGridTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void T_A07_BPMが正しくなければ例外(double bpm)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BeatGrid(bpm, 0));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void T_A07_最初の拍が正しくなければ例外(double first)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BeatGrid(120, first));
    }

    [Fact]
    public void T_A08_拍の位置()
    {
        var g = new BeatGrid(120, 0.25);
        Assert.Equal(120, g.Bpm);
        Assert.Equal(0.25, g.FirstBeatSeconds);
        Assert.Equal(0.5, g.BeatSeconds);
        Assert.Equal(0.25, g.TimeOfBeat(0));
        Assert.Equal(1.25, g.TimeOfBeat(2));
        Assert.Equal(-0.25, g.TimeOfBeat(-1));
    }

    [Theory]
    [InlineData(0.0, -1)] // ちょうど中間（-0.5 拍）は 0 から遠い方
    [InlineData(0.49, 0)]
    [InlineData(0.5, 1)]
    [InlineData(1.3, 2)]
    [InlineData(-0.6, -2)]
    public void T_A09_一番近い拍(double seconds, long index)
    {
        var g = new BeatGrid(120, 0.25);
        Assert.Equal(index, g.NearestBeatIndex(seconds));
        Assert.Equal(g.TimeOfBeat(index), g.NearestBeatTime(seconds));
    }
}
