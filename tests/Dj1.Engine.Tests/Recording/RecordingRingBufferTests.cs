using Dj1.Engine.Recording;

namespace Dj1.Engine.Tests.Recording;

/// <summary>録音のリングバッファ（録音 テスト仕様書 T-R01〜R06）。</summary>
public class RecordingRingBufferTests
{
    [Fact]
    public void T_R01_長さが1未満なら例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RecordingRingBuffer(0));
        Assert.Equal(3, new RecordingRingBuffer(3).CapacityFrames);
    }

    [Fact]
    public void T_R02_書いた順に読める_端数の1サンプルは捨てる()
    {
        var ring = new RecordingRingBuffer(4);
        Assert.Equal(4, ring.Write([1f, 2f, 3f, 4f, 5f]));
        Assert.Equal(2, ring.BufferedFrames);
        var buf = new float[8];
        Assert.Equal(4, ring.Read(buf));
        Assert.Equal([1f, 2f, 3f, 4f], buf[..4]);
        Assert.Equal(0, ring.BufferedFrames);
        Assert.Equal(0, ring.DroppedFrames);
    }

    [Fact]
    public void T_R03_入りきらない分は捨てて数える()
    {
        var ring = new RecordingRingBuffer(2);
        Assert.Equal(4, ring.Write([1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f]));
        Assert.Equal(2, ring.DroppedFrames);
        Assert.Equal(0, ring.Write([9f, 10f]));
        Assert.Equal(3, ring.DroppedFrames);
    }

    [Fact]
    public void T_R04_一周して書いても順番どおり()
    {
        var ring = new RecordingRingBuffer(2);
        var buf = new float[4];
        ring.Write([1f, 2f, 3f, 4f]);
        Assert.Equal(2, ring.Read(buf.AsSpan(0, 2)));
        ring.Write([5f, 6f]);
        Assert.Equal(4, ring.Read(buf));
        Assert.Equal([3f, 4f, 5f, 6f], buf);
    }

    [Fact]
    public void T_R05_読む先が奇数の長さなら偶数だけ読む()
    {
        var ring = new RecordingRingBuffer(4);
        ring.Write([1f, 2f, 3f, 4f]);
        var buf = new float[3];
        Assert.Equal(2, ring.Read(buf));
        Assert.Equal(1, ring.BufferedFrames);
    }

    [Fact]
    public void T_R06_空なら0を返す()
    {
        var ring = new RecordingRingBuffer(4);
        Assert.Equal(0, ring.Read(new float[4]));
    }
}
