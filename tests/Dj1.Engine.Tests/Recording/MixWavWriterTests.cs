using Dj1.Engine.Recording;

namespace Dj1.Engine.Tests.Recording;

/// <summary>WAV の書き込み（録音 テスト仕様書 T-R11〜R19）。</summary>
public class MixWavWriterTests
{
    [Fact]
    public void T_R11_引数の確認()
    {
        Assert.ThrowsAny<ArgumentException>(() => new MixWavWriter(" ", "a"));
        Assert.ThrowsAny<ArgumentException>(() => new MixWavWriter("x", ""));
    }

    [Fact]
    public void T_R12_48kHz_24bit_ステレオで書きヘッダーを直す()
    {
        using var temp = new TempFolder();
        string folder = Path.Combine(temp.Path, "新しいフォルダ");
        string path;
        using (var writer = new MixWavWriter(folder, "mix"))
        {
            writer.Write([0f, 1f, -1f, 0.5f, float.NaN, -2f, 2f]);
            Assert.Equal(3, writer.TotalFrames);
            path = writer.Files[0];
        }

        Assert.Equal(Path.Combine(folder, "mix.wav"), path);
        var (rate, channels, bits, samples) = WavReader.Read(path);
        Assert.Equal(48000, rate);
        Assert.Equal(2, channels);
        Assert.Equal(24, bits);
        Assert.Equal([0, 8388607, -8388607, 4194304, 0, -8388607], samples);
    }

    [Fact]
    public void T_R13_上限に達したら次のファイルへ分ける()
    {
        using var temp = new TempFolder();
        using var writer = new MixWavWriter(temp.Path, "mix", (2 * MixWavWriter.BytesPerFrame) + 1);
        Assert.Equal(2 * MixWavWriter.BytesPerFrame, writer.MaxDataBytes);
        writer.Write(new float[10]); // 5 フレーム → 2・2・1
        writer.Dispose();
        Assert.Equal(
            [Path.Combine(temp.Path, "mix.wav"), Path.Combine(temp.Path, "mix (2).wav"), Path.Combine(temp.Path, "mix (3).wav")],
            writer.Files);
        Assert.Equal([2L, 2L, 1L], writer.FileFrames);
        Assert.Equal(5, writer.TotalFrames);
        Assert.Equal(2, WavReader.Read(writer.Files[2]).Samples.Length);
    }

    [Fact]
    public void T_R14_上限が1フレーム未満なら1フレーム()
    {
        using var temp = new TempFolder();
        using var writer = new MixWavWriter(temp.Path, "mix", 1);
        Assert.Equal(MixWavWriter.BytesPerFrame, writer.MaxDataBytes);
    }

    [Fact]
    public void T_R15_既定の上限はフレームの倍数で4GB未満()
    {
        Assert.Equal(0, MixWavWriter.DefaultMaxDataBytes % MixWavWriter.BytesPerFrame);
        Assert.True(MixWavWriter.DefaultMaxDataBytes + 44 < uint.MaxValue);
        Assert.Equal(288000, MixWavWriter.BytesPerSecond);
    }

    [Fact]
    public void T_R16_ファイルの名前()
    {
        Assert.Equal(Path.Combine("d", "a.wav"), MixWavWriter.FilePath("d", "a", 0));
        Assert.Equal(Path.Combine("d", "a.wav"), MixWavWriter.FilePath("d", "a", 1));
        Assert.Equal(Path.Combine("d", "a (2).wav"), MixWavWriter.FilePath("d", "a", 2));
    }

    [Fact]
    public void T_R17_閉じた後に書くと例外_2回閉じてもよい()
    {
        using var temp = new TempFolder();
        var writer = new MixWavWriter(temp.Path, "mix");
        writer.Dispose();
        writer.Dispose();
        Assert.Throws<ObjectDisposedException>(() => writer.Write([0f, 0f]));
        Assert.Throws<ObjectDisposedException>(writer.Flush);
    }

    [Fact]
    public void T_R18_閉じるときに書けなくてもファイルの流れは閉じる()
    {
        using var temp = new TempFolder();
        var stream = new FailingStream(long.MaxValue, failOnFlush: true);
        var writer = new MixWavWriter(temp.Path, "mix", MixWavWriter.DefaultMaxDataBytes, _ => stream);
        Assert.Throws<IOException>(writer.Dispose);
        Assert.False(stream.CanWrite);
        writer.Dispose();
    }

    [Fact]
    public void T_R20_次のファイルを作れなかった後も閉じられる()
    {
        using var temp = new TempFolder();
        int opened = 0;
        var writer = new MixWavWriter(temp.Path, "mix", MixWavWriter.BytesPerFrame, _ => ++opened == 1 ? new MemoryStream() : throw new IOException("作れません"));
        Assert.Throws<IOException>(() => writer.Write(new float[4]));
        writer.Dispose();
        Assert.Single(writer.Files);
        Assert.Equal(1, writer.TotalFrames);
    }

    [Fact]
    public void T_R19_書き込みのバッファは大きい塊で広げ直す()
    {
        using var temp = new TempFolder();
        var stream = new MemoryStream();
        using var writer = new MixWavWriter(temp.Path, "mix", MixWavWriter.DefaultMaxDataBytes, _ => stream);
        writer.Write(new float[4]);
        writer.Write(new float[2]);
        writer.Write(new float[8]);
        Assert.Equal(7, writer.TotalFrames);
        Assert.Equal(44 + (7 * 6), stream.Length);
    }
}
