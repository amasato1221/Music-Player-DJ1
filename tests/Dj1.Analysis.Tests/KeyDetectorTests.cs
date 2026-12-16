using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;

namespace Dj1.Analysis.Tests;

/// <summary>キーの判定（テスト仕様書 T-A23〜A26）。決まったキーの和音の進行で正解と比べる。</summary>
public class KeyDetectorTests
{
    private const int Rate = 22050;

    public static TheoryData<string, int[][], int, bool> Progressions => new()
    {
        // Am - Dm - Em - Am
        { "Am", [[57, 60, 64], [62, 65, 69], [64, 67, 71], [57, 60, 64]], 9, true },

        // C - F - G - C
        { "C", [[60, 64, 67], [65, 69, 72], [67, 71, 74], [60, 64, 67]], 0, false },

        // F#m - Bm - C#m - F#m
        { "F#m", [[54, 57, 61], [59, 62, 66], [61, 64, 68], [54, 57, 61]], 6, true },

        // Eb - Ab - Bb - Eb
        { "D#", [[63, 67, 70], [56, 60, 63], [58, 62, 65], [63, 67, 70]], 3, false },
    };

    [Theory]
    [MemberData(nameof(Progressions))]
    public void T_A23_和音の進行からキーを判定する(string name, int[][] chords, int tonic, bool minor)
    {
        var s = TestAudio.Chords(Rate, 16, chords);
        var key = KeyDetector.Detect(s, Rate);
        Assert.Equal(new MusicalKey(tonic, minor), key);
        Assert.Equal(name, key!.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4000)]
    public void T_A24_無音や1回のFFTに足りない音はnull(int samples)
    {
        Assert.Null(KeyDetector.Detect(new float[samples], Rate));
    }

    [Theory]
    [InlineData(30.0)]
    [InlineData(8000.0)]
    public void T_A25_数える範囲の外の音だけならnull(double hz)
    {
        var s = new float[Rate * 2];
        for (int i = 0; i < s.Length; i++)
        {
            s[i] = (float)Math.Sin(2 * Math.PI * hz * i / Rate);
        }

        Assert.All(KeyDetector.ComputeChroma(s, Rate), v => Assert.True(v < 1e-3 * s.Length));
    }

    [Fact]
    public void T_A25_周波数が0なら例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => KeyDetector.Detect(new float[10], 0));
    }

    [Fact]
    public void T_A26_重要度そのもののクロマはそのキーになる()
    {
        // C の長調の重要度を 7 半音ずらす → G 長調
        var chroma = new double[12];
        for (int i = 0; i < 12; i++)
        {
            chroma[(i + 7) % 12] = KeyDetector.MajorProfile[i];
        }

        Assert.Equal(new MusicalKey(7, false), KeyDetector.Estimate(chroma));
        Assert.Equal(1.0, KeyDetector.Correlation(chroma, KeyDetector.MajorProfile, 7), 9);
        Assert.Null(KeyDetector.Estimate(new double[12]));
    }
}
