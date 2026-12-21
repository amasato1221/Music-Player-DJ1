using Dj1.Engine.Mixing;
using Dj1.Engine.Recording;

namespace Dj1.Engine.Tests.Recording;

/// <summary>ミックス録音（録音 テスト仕様書 T-R21〜R33）。</summary>
public class MixRecorderTests
{
    private static MixRecorder Manual(string folder, long max = MixWavWriter.DefaultMaxDataBytes, int seconds = 1, Func<string, Stream>? open = null) =>
        new(folder, "rec", max, seconds, TimeSpan.Zero, open);

    [Fact]
    public void T_R21_引数の確認()
    {
        Assert.ThrowsAny<ArgumentException>(() => new MixRecorder("", "a"));
        Assert.ThrowsAny<ArgumentException>(() => new MixRecorder("x", " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MixRecorder("x", "a", bufferSeconds: 0));
    }

    [Fact]
    public void T_R22_始める前の音は受け取らない_始めずに止めるとファイルなし()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path);
        Assert.False(rec.IsRecording);
        rec.Write([1f, 1f]);
        rec.Pump();
        Assert.Equal(TimeSpan.Zero, rec.Elapsed);
        var result = rec.Stop();
        Assert.Empty(result.Files);
        Assert.Empty(result.FileDurations);
        Assert.Equal(TimeSpan.Zero, result.Duration);
        Assert.Null(result.Failure);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void T_R23_受け取った音を書き_止めると閉じる_2回目の停止は同じ結果()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path);
        rec.Start();
        rec.Start();
        Assert.True(rec.IsRecording);
        rec.Write(new float[48000 * 2]);
        Assert.Equal(TimeSpan.FromSeconds(1), rec.Elapsed);
        rec.Pump();
        rec.Write([0.5f, -0.5f]);
        var result = rec.Stop();
        Assert.False(rec.IsRecording);
        Assert.Same(result, rec.Stop());
        Assert.Single(result.Files);
        Assert.Equal(48001, WavReader.Read(result.Files[0]).Samples.Length / 2);
        Assert.Equal(TimeSpan.FromSeconds(48001 / 48000d), result.Duration);
        Assert.Equal([result.Duration], result.FileDurations);
        Assert.Equal(0, result.DroppedFrames);
        rec.Write([1f, 1f]);
        rec.Pump();
        Assert.Equal(48001, WavReader.Read(result.Files[0]).Samples.Length / 2);
    }

    [Fact]
    public void T_R24_書き込みが追いつかない分は捨てて数える()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, seconds: 1);
        rec.Start();
        rec.Write(new float[48000 * 2 * 2]);
        Assert.Equal(48000, rec.DroppedFrames);
        Assert.Equal(TimeSpan.FromSeconds(2), rec.Elapsed);
        var result = rec.Stop();
        Assert.Equal(48000, result.DroppedFrames);
        Assert.Equal(TimeSpan.FromSeconds(1), result.Duration);
    }

    [Fact]
    public void T_R25_上限で分けたファイルと長さを返す()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, max: 48000 * MixWavWriter.BytesPerFrame);
        rec.Start();
        rec.Write(new float[48000 * 2]);
        rec.Pump();
        rec.Write(new float[24000 * 2]);
        var result = rec.Stop();
        Assert.Equal(2, result.Files.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.5)], result.FileDurations);
        Assert.Equal(TimeSpan.FromSeconds(1.5), result.Duration);
    }

    [Fact]
    public void T_R26_書けなくなったら録音をやめて知らせ_書けた分は残す()
    {
        using var temp = new TempFolder();
        var stream = new FailingStream(44 + 600);
        var rec = Manual(temp.Path, open: _ => stream);
        Exception? failed = null;
        rec.Failed += (_, ex) => failed = ex;
        rec.Start();
        rec.Write(new float[100 * 2]);
        rec.Pump();
        Assert.Null(failed);
        rec.Write(new float[100 * 2]);
        rec.Pump();
        Assert.IsType<IOException>(failed);
        Assert.False(rec.IsRecording);
        rec.Write([1f, 1f]);
        rec.Pump();
        var result = rec.Stop();
        Assert.Same(failed, result.Failure);
        Assert.Single(result.Files);
        Assert.Equal(TimeSpan.FromSeconds(100 / 48000d), result.Duration);
    }

    [Fact]
    public void T_R27_書けなくなって閉じるのにも失敗しても最初の理由を返す()
    {
        using var temp = new TempFolder();
        var stream = new FailingStream(44, failOnFlush: true);
        var rec = Manual(temp.Path, open: _ => stream);
        rec.Start();
        rec.Write([0f, 0f]);
        rec.Pump();
        var result = rec.Stop();
        Assert.Equal("ディスクの空きがありません", result.Failure!.Message);
    }

    [Fact]
    public void T_R28_止めるときに閉じられなければ理由を返す()
    {
        using var temp = new TempFolder();
        var stream = new FailingStream(long.MaxValue, failOnFlush: true);
        var rec = Manual(temp.Path, open: _ => stream);
        rec.Start();
        var result = rec.Stop();
        Assert.Equal("閉じられません", result.Failure!.Message);
    }

    [Fact]
    public void T_R34_書いた後にファイルへ送れなければ録音をやめる()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, open: _ => new FailingStream(long.MaxValue, failOnFlush: true));
        rec.Start();
        rec.Write([0f, 0f]);
        rec.Pump();
        Assert.False(rec.IsRecording);
        Assert.Equal("閉じられません", rec.Stop().Failure!.Message);
    }

    [Fact]
    public void T_R35_書く権限が無くなっても録音をやめる()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, open: _ => new ThrowingStream(() => new UnauthorizedAccessException("書けません")));
        rec.Start();
        rec.Write([0f, 0f]);
        rec.Pump();
        Assert.False(rec.IsRecording);
        Assert.IsType<UnauthorizedAccessException>(rec.Stop().Failure);
    }

    [Fact]
    public void T_R36_思わぬ例外は受け止めずに出す()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, open: _ => new ThrowingStream(() => new InvalidOperationException("想定外")));
        rec.Start();
        rec.Write([0f, 0f]);
        Assert.Throws<InvalidOperationException>(rec.Pump);
        Assert.True(rec.IsRecording);
        Assert.Null(rec.Stop().Failure);
    }

    [Fact]
    public void T_R29_知らせる先が無くても書けなくなったら止まる()
    {
        using var temp = new TempFolder();
        var rec = Manual(temp.Path, open: _ => new FailingStream(44));
        rec.Start();
        rec.Write([0f, 0f]);
        rec.Pump();
        Assert.False(rec.IsRecording);
        Assert.NotNull(rec.Stop().Failure);
    }

    [Fact]
    public void T_R30_裏の作業が一定間隔で書く_Disposeで止まる()
    {
        using var temp = new TempFolder();
        var rec = new MixRecorder(temp.Path, "auto", pumpInterval: TimeSpan.FromMilliseconds(10));
        rec.Start();
        rec.Write(new float[480 * 2]);
        string file = Path.Combine(temp.Path, "auto.wav");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (new FileInfo(file).Length < 44 + (480 * 6) && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }

        Assert.Equal(44 + (480 * 6), new FileInfo(file).Length);
        rec.Dispose();
        Assert.False(rec.IsRecording);
        Assert.Equal(480, WavReader.Read(file).Samples.Length / 2);
    }

    [Fact]
    public void T_R31_既定の値()
    {
        using var temp = new TempFolder();
        var rec = new MixRecorder(temp.Path, "default");
        rec.Start();
        Assert.True(rec.IsRecording);
        Assert.Single(rec.Stop().Files);
        Assert.Equal(10, MixRecorder.DefaultBufferSeconds);
        Assert.Equal(TimeSpan.FromMilliseconds(100), MixRecorder.DefaultPumpInterval);
    }

    [Fact]
    public void T_R32_ミキサーはリミッターの後のマスターを録音の口へ渡す()
    {
        var mixer = new DjMixer();
        var tap = new ListTap();
        mixer.MasterTap = tap;
        Assert.Same(tap, mixer.MasterTap);
        var buf = new float[8];
        mixer.MasterOutput.Read(buf);
        Assert.Equal(8, tap.Count);
        mixer.MasterTap = null;
        mixer.MasterOutput.Read(buf);
        Assert.Equal(8, tap.Count);
    }

    [Fact]
    public void T_R33_ミキサーにつないだ録音でマスターの音が録れる()
    {
        using var temp = new TempFolder();
        var mixer = new DjMixer();
        var rec = Manual(temp.Path);
        mixer.MasterTap = rec;
        rec.Start();
        mixer.MasterOutput.Read(new float[960]);
        var result = rec.Stop();
        Assert.Equal(TimeSpan.FromMilliseconds(10), result.Duration);
    }

    private sealed class ListTap : IMasterTap
    {
        public int Count { get; private set; }

        public void Write(ReadOnlySpan<float> samples) => Count += samples.Length;
    }
}
