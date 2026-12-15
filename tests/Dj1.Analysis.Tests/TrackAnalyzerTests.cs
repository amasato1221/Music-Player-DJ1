using Dj1.Analysis.Detection;
using Dj1.Analysis.Models;

namespace Dj1.Analysis.Tests;

/// <summary>1 曲の解析（テスト仕様書 T-A27〜A31）。</summary>
public class TrackAnalyzerTests
{
    private static float[] Song(int rate, double seconds)
    {
        // A マイナーの和音（1 秒ごと）に 128 BPM のキックとハイハットを重ねる
        var beats = TestAudio.Beats(128, 0.25, seconds, rate);
        var chords = TestAudio.Chords(rate, seconds, [57, 60, 64], [62, 65, 69], [64, 67, 71], [57, 60, 64]);
        return [.. beats.Zip(chords, (a, b) => a + 0.5f * b)];
    }

    [Fact]
    public void T_A27_開く処理がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TrackAnalyzer(null!));
    }

    [Theory]
    [InlineData(44100, 2)]
    [InlineData(22050, 1)]
    [InlineData(48000, 2)]
    public void T_A28_曲のBPM_キー_波形_長さを求める(int rate, int channels)
    {
        const double seconds = 40;
        var decoder = new FakeDecoder(TestAudio.Interleave(Song(rate, seconds), channels), rate, channels);
        var analyzer = new TrackAnalyzer(_ => decoder);
        var r = analyzer.Analyze("song.wav", new AnalysisOptions(), CancellationToken.None);

        Assert.Equal(AnalysisStatus.Done, r.Status);
        Assert.InRange(r.Bpm!.Value, 127.8, 128.2);
        Assert.InRange(r.Grid!.FirstBeatSeconds, 0.22, 0.28);
        Assert.Equal(new MusicalKey(9, true), r.Key);
        Assert.InRange(r.DurationSeconds, seconds - 0.01, seconds + 0.01);
        Assert.InRange(r.Waveform.Count, 150 * seconds - 2, 150 * seconds + 2);
        Assert.Null(r.Error);
        Assert.True(decoder.Disposed);
    }

    [Fact]
    public void T_A29_無音の曲はBPMもキーもnull()
    {
        var decoder = new FakeDecoder(new float[22050 * 5], 22050, 1);
        var r = new TrackAnalyzer(_ => decoder).Analyze("x", new AnalysisOptions(), CancellationToken.None);
        Assert.Equal(AnalysisStatus.Done, r.Status);
        Assert.Null(r.Grid);
        Assert.Null(r.Bpm);
        Assert.Null(r.Key);
        Assert.Equal(750, r.Waveform.Count);
    }

    [Fact]
    public void T_A30_中止すると例外で止まる()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // 読み込みの途中で止まる（音がある）、読み終わってから止まる（音がない）の両方
        var withSound = new FakeDecoder(new float[22050], 22050, 1);
        Assert.Throws<OperationCanceledException>(() => new TrackAnalyzer(_ => withSound).Analyze("x", new AnalysisOptions(), cts.Token));
        var empty = new FakeDecoder([], 22050, 1);
        Assert.Throws<OperationCanceledException>(() => new TrackAnalyzer(_ => empty).Analyze("x", new AnalysisOptions(), cts.Token));
        Assert.True(withSound.Disposed);
        Assert.True(empty.Disposed);
    }

    [Fact]
    public void T_A31_読めないときや条件がnullのときは例外()
    {
        var broken = new FakeDecoder(new float[22050], 22050, 1) { ThrowAfterReads = 1 };
        Assert.Throws<IOException>(() => new TrackAnalyzer(_ => broken).Analyze("x", new AnalysisOptions(), CancellationToken.None));
        Assert.True(broken.Disposed);
        Assert.Throws<ArgumentNullException>(() => new TrackAnalyzer(_ => broken).Analyze("x", null!, CancellationToken.None));
    }

    [Theory]
    [InlineData(8000, 1)]
    [InlineData(22050, 1)]
    [InlineData(44099, 1)]
    [InlineData(44100, 2)]
    [InlineData(96000, 4)]
    public void T_A31_間引く割合(int rate, int factor)
    {
        Assert.Equal(factor, TrackAnalyzer.DecimationFactor(rate));
    }
}
