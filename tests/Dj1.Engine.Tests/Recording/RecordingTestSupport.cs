namespace Dj1.Engine.Tests.Recording;

/// <summary>テスト用の一時フォルダ（終わったら消す）。</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dj1-rec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}

/// <summary>決まったバイト数を超えて書くと IOException を出す流れ（空き容量の不足の代わり）。</summary>
internal sealed class FailingStream(long limit, bool failOnFlush = false) : MemoryStream
{
    public override void Write(byte[] buffer, int offset, int count)
    {
        if (Position + count > limit)
        {
            throw new IOException("ディスクの空きがありません");
        }

        base.Write(buffer, offset, count);
    }

    public override void Flush()
    {
        if (failOnFlush)
        {
            throw new IOException("閉じられません");
        }

        base.Flush();
    }
}

/// <summary>WAV の読み取り（確認用）。</summary>
internal static class WavReader
{
    public static (int Rate, int Channels, int Bits, int[] Samples) Read(string path) => Read(File.ReadAllBytes(path));

    public static (int Rate, int Channels, int Bits, int[] Samples) Read(byte[] bytes)
    {
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(bytes.Length - 8, BitConverter.ToInt32(bytes, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(bytes, 8, 4));
        Assert.Equal(1, BitConverter.ToInt16(bytes, 20));
        int channels = BitConverter.ToInt16(bytes, 22);
        int rate = BitConverter.ToInt32(bytes, 24);
        int bits = BitConverter.ToInt16(bytes, 34);
        Assert.Equal("data", System.Text.Encoding.ASCII.GetString(bytes, 36, 4));
        int dataBytes = BitConverter.ToInt32(bytes, 40);
        Assert.Equal(bytes.Length - 44, dataBytes);
        var samples = new int[dataBytes / 3];
        for (int i = 0; i < samples.Length; i++)
        {
            int at = 44 + (i * 3);
            int v = bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16);
            samples[i] = (v << 8) >> 8;
        }

        return (rate, channels, bits, samples);
    }
}

/// <summary>書くと決まった例外を出す流れ（権限がない・思わぬ失敗の代わり）。ヘッダーの 44 バイトまでは書ける。</summary>
internal sealed class ThrowingStream(Func<Exception> error) : MemoryStream
{
    public override void Write(byte[] buffer, int offset, int count)
    {
        if (Position >= 44)
        {
            throw error();
        }

        base.Write(buffer, offset, count);
    }
}
