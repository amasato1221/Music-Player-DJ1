using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;

namespace Dj1.Analysis.Tests;

/// <summary>BPM と拍の線（テスト仕様書 T-A16〜A22）。合成した一定テンポのキックで正解と比べる。</summary>
public class BeatGridDetectorTests
{
    private static readonly AnalysisOptions Default = new();

    [Theory]
    [InlineData(128, 0.25, 22050)]
    [InlineData(128, 0.25, 24000)]
    [InlineData(174, 0.1, 22050)]
    [InlineData(90, 0.4, 24000)]
    [InlineData(120.5, 0.2, 22050)]
    [InlineData(75, 0.33, 24000)]
    public void T_A16_一定テンポのBPMと最初の拍(double bpm, double first, int rate)
    {
        var s = TestAudio.Beats(bpm, first, 60, rate);
        var g = BeatGridDetector.Detect(s, rate, Default);
        Assert.NotNull(g);
        Assert.InRange(g!.Bpm, bpm - 0.2, bpm + 0.2);
        Assert.InRange(g.FirstBeatSeconds, first - 0.03, first + 0.03);

        // 曲の終わり近くでも拍の線が 1/20 拍以内に合っている
        double t = first + 100 * 60 / bpm;
        Assert.InRange(g.NearestBeatTime(t), t - 0.05 * 60 / bpm, t + 0.05 * 60 / bpm);
    }

    [Fact]
    public void T_A17_頭の拍が1拍の終わりに回り込んでも0秒にする()
    {
        // 24000Hz の 140 BPM は折りたたみの位置が 1 拍の終わり（-0.007 秒相当）に出る例
        var s = TestAudio.Beats(140, 0, 30, 24000);
        var g = BeatGridDetector.Detect(s, 24000, Default);
        Assert.Equal(0, g!.FirstBeatSeconds);
        Assert.InRange(g.Bpm, 139.8, 140.2);
    }

    [Fact]
    public void T_A18_裏拍にも低音があれば倍のBPMにする()
    {
        // TempoDetector が 70 を返す例（22050Hz の 140 BPM）。低域の裏にもキックがあるので 140 に直す
        var s = TestAudio.Beats(140, 0.1, 30, 22050);
        var g = BeatGridDetector.Detect(s, 22050, Default);
        Assert.InRange(g!.Bpm, 139.8, 140.2);
    }

    [Fact]
    public void T_A18_倍にすると上限を超えるなら倍にしない()
    {
        var s = TestAudio.Beats(140, 0.1, 30, 22050);
        var g = BeatGridDetector.Detect(s, 22050, new AnalysisOptions(60, 130));
        Assert.InRange(g!.Bpm, 69.8, 70.2);
    }

    [Fact]
    public void T_A19_低音がない曲は全帯域で合わせる()
    {
        var s = TestAudio.Beats(120, 0.1, 30, 22050, hiHat: true, kick: false);
        var g = BeatGridDetector.Detect(s, 22050, Default);
        Assert.NotNull(g);

        // ハイハットは裏拍（0.1＋0.25 秒）にあるので、そこが拍になる
        Assert.InRange(g!.Bpm, 119.8, 120.2);
        Assert.InRange(g.FirstBeatSeconds, 0.32, 0.38);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void T_A20_無音や短すぎる音はnull(double seconds)
    {
        Assert.Null(BeatGridDetector.Detect(new float[(int)(seconds * 22050)], 22050, Default));
    }

    [Fact]
    public void T_A20_条件がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => BeatGridDetector.Detect(new float[10], 22050, null!));
    }

    [Theory]
    [InlineData(120, 70, 180, 120)] // 範囲内
    [InlineData(50, 70, 180, 100)] // 倍にして入る
    [InlineData(25, 70, 180, 100)] // 倍を 2 回
    [InlineData(200, 70, 180, 100)] // 半分にして入る
    [InlineData(90, 100, 120, 100)] // 倍だと上限を超える → 下限に寄せる
    [InlineData(150, 100, 120, 120)] // 半分だと下限を下回る → 上限に寄せる
    public void T_A21_BPMを範囲に入れる(double bpm, double min, double max, double expected)
    {
        Assert.Equal(expected, BeatGridDetector.FoldIntoRange(bpm, min, max));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(double.NaN)]
    public void T_A21_BPMが0以下なら例外(double bpm)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BeatGridDetector.FoldIntoRange(bpm, 70, 180));
    }

    [Theory]
    [InlineData(0.10, 0.10)]
    [InlineData(0.45, 0.45)]
    [InlineData(0.46, 0)]
    public void T_A22_最初の拍の回り込み(double phase, double expected)
    {
        Assert.Equal(expected, BeatGridDetector.FirstBeatSeconds(phase, 0.5));
    }

    [Fact]
    public void T_A22_表が0なら裏の割合は0()
    {
        Assert.Equal(0, BeatGridDetector.OffbeatRatio(new float[100], 10, 0));
    }

    [Fact]
    public void T_A22_折りたたみの一番強い位置()
    {
        var v = new float[100];
        for (int i = 3; i < 100; i += 10)
        {
            v[i] = 1;
        }

        (double phase, double score, double[] sums) = BeatGridDetector.Fold(v, 10);
        Assert.Equal(3, phase);
        Assert.Equal(10, score, 6);
        Assert.Equal(40, sums.Length);

        // 1 拍が 1 箱より短くても箱は 1 つ
        Assert.Single(BeatGridDetector.Fold(v, 0.1).Sums);
    }

    [Fact]
    public void T_A22_探す範囲が逆でも最初の候補を返す()
    {
        (double bpm, _) = BeatGridDetector.Scan(new float[100], 0.01, 120, 110, 1);
        Assert.Equal(120, bpm);
    }

    [Fact]
    public void T_A22_音の大きさ()
    {
        Assert.Equal(0.5, BeatGridDetector.Rms(new float[] { 0.5f, -0.5f }), 9);
    }

    [Theory]
    [InlineData(5.0, 3.0, 2.0)]
    [InlineData(-1.0, 3.0, 2.0)]
    public void T_A22_正の余り(double x, double m, double expected)
    {
        Assert.Equal(expected, BeatGridDetector.PositiveModulo(x, m), 9);
    }
}
