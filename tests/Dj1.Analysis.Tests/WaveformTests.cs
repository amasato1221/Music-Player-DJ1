using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;

namespace Dj1.Analysis.Tests;

/// <summary>波形（テスト仕様書 T-A10〜A15）。</summary>
public class WaveformTests
{
    [Fact]
    public void T_A10_帯域がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new WaveformData(null!, [], []));
        Assert.Throws<ArgumentNullException>(() => new WaveformData([], null!, []));
        Assert.Throws<ArgumentNullException>(() => new WaveformData([], [], null!));
    }

    [Fact]
    public void T_A11_帯域の長さが違えば例外()
    {
        // 低≠中、低＝中で低≠高
        Assert.Throws<ArgumentException>(() => new WaveformData([1], [], [1]));
        Assert.Throws<ArgumentException>(() => new WaveformData([1], [1], []));
    }

    [Fact]
    public void T_A12_点の数と長さ()
    {
        var w = new WaveformData(new byte[300], new byte[300], new byte[300]);
        Assert.Equal(300, w.Count);
        Assert.Equal(2.0, w.DurationSeconds);
        Assert.Equal(0, WaveformData.Empty.Count);
    }

    [Theory]
    [InlineData(4000)]
    [InlineData(100)]
    public void T_A13_周波数が低すぎれば例外(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WaveformBuilder(rate));
    }

    [Fact]
    public void T_A14_1秒の無音は150点の0()
    {
        var b = new WaveformBuilder(22050);
        Assert.Equal(22050, b.SampleRate);
        b.Add(new float[22050]);
        var w = b.Build();
        Assert.Equal(150, w.Count);
        Assert.All(w.Low, v => Assert.Equal(0, v));
        Assert.Equal(0, new WaveformBuilder(4001).Build().Count);
    }

    [Fact]
    public void T_A14_端数も1点にする()
    {
        // 15000Hz は 1 点 100 サンプル。ちょうど 100 なら 1 点、100＋50 なら端数の 50 も 1 点で 2 点
        var b = new WaveformBuilder(15000);
        b.Add(new float[100]);
        Assert.Equal(1, b.Build().Count);
        var c = new WaveformBuilder(15000);
        c.Add(new float[100]);
        c.Add(new float[50]);
        Assert.Equal(2, c.Build().Count);
    }

    [Theory]
    [InlineData(60, 0)]
    [InlineData(700, 1)]
    [InlineData(6000, 2)]
    public void T_A15_音の高さで強い帯域が変わる(double hz, int band)
    {
        const int rate = 22050;
        var s = new float[rate];
        for (int i = 0; i < s.Length; i++)
        {
            s[i] = (float)(0.8 * Math.Sin(2 * Math.PI * hz * i / rate));
        }

        var b = new WaveformBuilder(rate);
        b.Add(s);
        var w = b.Build();

        // 立ち上がりのゆらぎを除くため、後半の平均で比べる
        double[] mean = [w.Low.Skip(75).Average(v => v), w.Mid.Skip(75).Average(v => v), w.High.Skip(75).Average(v => v)];
        Assert.Equal(band, Array.IndexOf(mean, mean.Max()));
        Assert.True(mean[band] > 100);
    }

    [Theory]
    [InlineData(-0.5f, 0)]
    [InlineData(0f, 0)]
    [InlineData(0.5f, 128)]
    [InlineData(1f, 255)]
    [InlineData(2f, 255)]
    public void T_A15_山の高さを0から255にする(float peak, byte expected)
    {
        Assert.Equal(expected, WaveformBuilder.ToByte(peak));
    }
}
