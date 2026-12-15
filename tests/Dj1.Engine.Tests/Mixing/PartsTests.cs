using Dj1.Engine.Mixing;

namespace Dj1.Engine.Tests.Mixing;

/// <summary>メーターの受け渡し・クロスフェーダー・リミッター・試聴のバッファ（ミキサー テスト仕様書 T-M12〜M24）。</summary>
public class PartsTests
{
    [Theory]
    [InlineData(0f)]
    [InlineData(-0.5f)]
    [InlineData(float.NaN)]
    public void メーターは0以下とNaNを無視する(float value)
    {
        var p = new PeakHolder();
        p.Offer(value);
        Assert.Equal(0f, p.Take());
    }

    [Fact]
    public void メーターは前に読んでからの最大を返し0に戻す()
    {
        var p = new PeakHolder();
        p.Offer(0.5f);
        p.Offer(0.3f);
        Assert.Equal(0.5f, p.Take());
        Assert.Equal(0f, p.Take());
        p.Offer(0.2f);
        p.Offer(0.7f);
        Assert.Equal(0.7f, p.Take());
    }

    [Fact]
    public void メーターは同時に書かれても最大を残す()
    {
        var p = new PeakHolder();
        Parallel.For(1, 20001, i => p.Offer(i / 20000f));
        Assert.Equal(1f, p.Take());
    }

    [Theory]
    [InlineData(0.9f, 0.9f)]
    [InlineData(0.4f, 0.5f)]
    public void 書く途中でほかのスレッドが書いても大きいほうを残す(float other, float expected)
    {
        var p = new PeakHolder();
        p.BeforeExchange = () =>
        {
            p.BeforeExchange = null;
            p.Offer(other);
        };
        p.Offer(0.5f);
        Assert.Equal(expected, p.Take());
    }

    [Theory]
    // なめらか: 端で 1/0、中央で両方 cos(π/4)
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.A, -1f, 1f)]
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.A, 0f, 0.70711f)]
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.A, 1f, 0f)]
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.B, -1f, 0f)]
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.B, 0f, 0.70711f)]
    [InlineData(CrossfaderCurve.Smooth, CrossfaderSide.B, 1f, 1f)]
    // 標準: 中央で両方 1、反対の端で 0
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.A, 0f, 1f)]
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.A, 0.5f, 0.5f)]
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.A, 1f, 0f)]
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.B, -0.5f, 0.5f)]
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.B, 1f, 1f)]
    // 急: 端の 0.1 の幅で一気に切れる
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.A, 0.85f, 1f)]
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.A, 0.95f, 0.5f)]
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.A, 1f, 0f)]
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.B, -0.95f, 0.5f)]
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.B, -1f, 0f)]
    // 割り当てなしは常に 1、範囲外の位置は端に寄せる
    [InlineData(CrossfaderCurve.Sharp, CrossfaderSide.Thru, 1f, 1f)]
    [InlineData(CrossfaderCurve.Standard, CrossfaderSide.A, 3f, 0f)]
    public void クロスフェーダーのカーブ(CrossfaderCurve curve, CrossfaderSide side, float pos, float expected) =>
        Assert.Equal(expected, Crossfader.Gain(side, pos, curve), 4);

    [Fact]
    public void クロスフェーダーの位置とカーブの範囲外とNaNを丸める()
    {
        var x = new Crossfader();
        Assert.Equal(0f, x.Position);
        Assert.Equal(CrossfaderCurve.Standard, x.Curve);
        x.Position = 5f;
        Assert.Equal(1f, x.Position);
        x.Position = -5f;
        Assert.Equal(-1f, x.Position);
        x.Position = float.NaN;
        Assert.Equal(0f, x.Position);
        x.Curve = CrossfaderCurve.Sharp;
        Assert.Equal(CrossfaderCurve.Sharp, x.Curve);
        x.Curve = (CrossfaderCurve)99;
        Assert.Equal(CrossfaderCurve.Standard, x.Curve);
        x.Position = 1f;
        Assert.Equal(0f, x.GainFor(CrossfaderSide.A));
        Assert.Equal(1f, x.GainFor(CrossfaderSide.B));
    }

    [Fact]
    public void リミッターは上限より小さい音を変えない()
    {
        var lim = new PeakLimiter(48000);
        var buf = TestSignals.Sine(440, 4800, 0.5f);
        var copy = (float[])buf.Clone();
        lim.Process(buf);
        Assert.Equal(copy, buf);
        Assert.Equal(1f, lim.CurrentGain);
        Assert.Equal(0f, lim.Reduction.Take());
    }

    [Fact]
    public void リミッターは上限を超えさせずあとでゆっくり戻す()
    {
        var lim = new PeakLimiter(48000);
        var loud = TestSignals.Sine(440, 4800, 2f);
        lim.Process(loud);
        Assert.All(loud, v => Assert.True(MathF.Abs(v) <= PeakLimiter.Ceiling + 1e-6f));
        Assert.True(lim.CurrentGain < 1f);
        Assert.True(lim.Reduction.Take() > 0.4f);

        float before = lim.CurrentGain;
        var quiet = TestSignals.Sine(440, 480, 0.1f);
        lim.Process(quiet);
        Assert.True(lim.CurrentGain > before);
        Assert.True(lim.CurrentGain < 1f);

        lim.Reset();
        Assert.Equal(1f, lim.CurrentGain);
    }

    [Fact]
    public void リミッターは左右どちらが大きくても両方を下げる()
    {
        var lim = new PeakLimiter(48000);
        float[] buf = [0.5f, 2f, 2f, 0.5f];
        lim.Process(buf);
        Assert.True(MathF.Abs(buf[1]) <= PeakLimiter.Ceiling + 1e-6f);
        Assert.True(buf[0] < 0.5f);
        Assert.True(MathF.Abs(buf[2]) <= PeakLimiter.Ceiling + 1e-6f);
        Assert.Equal(-0.3f, PeakLimiter.CeilingDb);
    }

    [Fact]
    public void 試聴のバッファは長さ0以下で作れない() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new CueRingBuffer(0, 1));

    [Fact]
    public void 試聴のバッファは書いた順に読み足りない分を無音にする()
    {
        var ring = new CueRingBuffer(8, 8);
        Assert.Equal(DjEngine.MixFormat, ring.WaveFormat);
        Assert.Equal(8, ring.CapacityFrames);
        Assert.Equal(4, ring.Write([1, 2, 3, 4]));
        Assert.Equal(2, ring.BufferedFrames);
        var buf = new float[6];
        Assert.Equal(6, ring.Read(buf));
        Assert.Equal(new float[] { 1, 2, 3, 4, 0, 0 }, buf);
        Assert.Equal(0, ring.BufferedFrames);
    }

    [Fact]
    public void 試聴のバッファは入りきらない分を捨て一周しても順番を保つ()
    {
        var ring = new CueRingBuffer(2, 2);
        Assert.Equal(4, ring.Write([1, 2, 3, 4, 5, 6]));
        var buf = new float[2];
        ring.Read(buf);
        Assert.Equal(new float[] { 1, 2 }, buf);
        Assert.Equal(2, ring.Write([7, 8, 9, 10]));
        var all = new float[4];
        ring.Read(all);
        Assert.Equal(new float[] { 3, 4, 7, 8 }, all);
    }

    [Fact]
    public void 試聴のバッファは溜まりすぎると古い音を捨てて遅れを上限に抑える()
    {
        var ring = new CueRingBuffer(8, 2);
        ring.Write([1, 1, 2, 2, 3, 3, 4, 4]);
        var buf = new float[8];
        ring.Read(buf);
        Assert.Equal(new float[] { 3, 3, 4, 4, 0, 0, 0, 0 }, buf);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    [InlineData(100, 8)]
    public void 試聴の遅れの上限は1から容量までに寄せる(int value, int expected)
    {
        var ring = new CueRingBuffer(8, 1) { MaxLatencyFrames = value };
        Assert.Equal(expected, ring.MaxLatencyFrames);
    }
}
