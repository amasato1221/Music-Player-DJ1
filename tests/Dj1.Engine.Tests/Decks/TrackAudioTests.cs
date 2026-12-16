using Dj1.Engine.Decks;
using NAudio.Wave;

namespace Dj1.Engine.Tests.Decks;

/// <summary>曲のメモリ展開（デッキ_テスト仕様書 3.1）。</summary>
public class TrackAudioTests
{
    private static readonly WaveFormat Stereo48 = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    [Fact]
    public void FromSamplesは空や左右がそろわない音を受け付けない()
    {
        Assert.Throws<ArgumentNullException>(() => TrackAudio.FromSamples(null!));
        Assert.Throws<ArgumentException>(() => TrackAudio.FromSamples(new float[3]));
        var t = TrackAudio.FromSamples(new float[96000]);
        Assert.Equal(48000, t.FrameCount);
        Assert.Equal(1.0, t.DurationSeconds);
    }

    [Fact]
    public void 元が48kHzステレオならそのまま展開する()
    {
        var src = new FakeProvider(Stereo48, 100_001 * 2, n => n / 1e6f);
        var t = TrackAudio.Decode(src, CancellationToken.None);
        Assert.Equal(100_001, t.FrameCount);
        Assert.Equal(12345 / 1e6f, t.Samples[12345]);
    }

    [Fact]
    public void モノラルは左右に同じ音を入れる()
    {
        var src = new FakeProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1), 1000, n => n);
        var t = TrackAudio.Decode(src, CancellationToken.None);
        Assert.Equal(1000, t.FrameCount);
        Assert.Equal(7f, t.Samples[14]);
        Assert.Equal(7f, t.Samples[15]);
    }

    [Fact]
    public void チャンネルが3つ以上なら先頭の2つを使う()
    {
        // 4 チャンネル。各サンプルの値をチャンネル番号にする
        var src = new FakeProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 4), 4000, n => n % 4);
        var t = TrackAudio.Decode(src, CancellationToken.None);
        Assert.Equal(1000, t.FrameCount);
        Assert.Equal(0f, t.Samples[10]);
        Assert.Equal(1f, t.Samples[11]);
    }

    [Fact]
    public void 周波数が違えば48kHzに直す()
    {
        var src = new FakeProvider(WaveFormat.CreateIeeeFloatWaveFormat(44100, 2), 44100 * 2);
        var t = TrackAudio.Decode(src, CancellationToken.None);
        Assert.InRange(t.DurationSeconds, 0.98, 1.02);
    }

    [Fact]
    public void 浮動小数でない音は読み込めない()
    {
        var src = new FakeProvider(new WaveFormat(48000, 16, 2), 100);
        var ex = Assert.Throws<TrackLoadException>(() => TrackAudio.Decode(src, CancellationToken.None));
        Assert.Equal("音の形式が浮動小数ではありません", ex.Message);
    }

    [Fact]
    public void 音が無ければ読み込めない()
    {
        Assert.Throws<ArgumentNullException>(() => TrackAudio.Decode(null!, CancellationToken.None));
        var ex = Assert.Throws<TrackLoadException>(() => TrackAudio.Decode(new FakeProvider(Stereo48, 0), CancellationToken.None));
        Assert.Equal("音が入っていません", ex.Message);

        // 1 サンプルだけ（左右がそろわない端数を捨てると 0）
        ex = Assert.Throws<TrackLoadException>(() => TrackAudio.Decode(new FakeProvider(Stereo48, 1), CancellationToken.None));
        Assert.Equal("音が入っていません", ex.Message);
    }

    [Fact]
    public void 左右がそろわない端数は捨てる()
    {
        var t = TrackAudio.Decode(new FakeProvider(Stereo48, 2001), CancellationToken.None);
        Assert.Equal(1000, t.FrameCount);
    }

    [Fact]
    public void 上限より長い曲は読み込めない()
    {
        // 上限 1 秒に 1 秒＋1 フレームの音
        var src = new FakeProvider(Stereo48, (48000 + 1) * 2);
        var ex = Assert.Throws<TrackLoadException>(() => TrackAudio.Decode(src, TimeSpan.FromSeconds(1), CancellationToken.None));
        Assert.Equal("曲が長すぎます（0 分まで）", ex.Message);

        // ちょうど上限なら読める
        var ok = TrackAudio.Decode(new FakeProvider(Stereo48, 96000 * 2), TimeSpan.FromSeconds(2), CancellationToken.None);
        Assert.Equal(96000, ok.FrameCount);
        Assert.Equal(30, TrackAudio.MaxDuration.TotalMinutes);
    }

    [Fact]
    public void 取り消されたら途中でやめる()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => TrackAudio.Decode(new FakeProvider(Stereo48, 100), cts.Token));
    }

    [Fact]
    public void 全体波形は区間ごとの最大の大きさ()
    {
        var s = new float[8 * 2];
        s[0] = -0.25f;  // 区間 0
        s[5] = 0.5f;    // 区間 1（フレーム 2）
        s[12] = 3f;     // 区間 3（フレーム 6）は 1 に抑える
        var t = TrackAudio.FromSamples(s);
        Assert.Equal([0.25f, 0.5f, 0f, 1f], t.BuildOverview(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => t.BuildOverview(0));

        // フレームより区間が多いときは空の区間が 0
        var many = t.BuildOverview(16);
        Assert.Equal(16, many.Length);
        Assert.Equal(0f, many[0]);
        Assert.Equal(0.25f, many[1]);
    }
}
