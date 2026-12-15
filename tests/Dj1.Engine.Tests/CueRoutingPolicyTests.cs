using Dj1.Engine.Output;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.Engine.Tests;

/// <summary>
/// ヘッドホン出力の決まり（テスト仕様書 T-E01〜E08）。
/// 「同じ装置か」の判定 A: masterId == cue.Id、B1: masterId が null、B2: cue が既定の装置 の複数条件をすべて確かめる。
/// </summary>
public class CueRoutingPolicyTests
{
    private static readonly AudioDeviceInfo[] Devices =
    [
        new("spk", "スピーカー", true),
        new("usb", "USB オーディオ", false),
    ];

    [Fact]
    public void なしを選ぶと鳴らさず理由もない()
    {
        var r = CueRoutingPolicy.Resolve("spk", null, Devices);
        Assert.Same(CueRoute.None, r);
        Assert.False(r.Enabled);
        Assert.Null(r.Reason);
    }

    [Fact]
    public void 見つからない装置は鳴らさない()
    {
        var r = CueRoutingPolicy.Resolve(null, "gone", Devices);
        Assert.False(r.Enabled);
        Assert.Equal(CueRoutingPolicy.NotFoundReason, r.Reason);
    }

    // 複数条件: A || (B1 && B2)
    [Theory]
    [InlineData("usb", "usb", false)]   // A=真
    [InlineData(null, "spk", false)]    // A=偽, B1=真, B2=真
    [InlineData(null, "usb", true)]     // A=偽, B1=真, B2=偽
    [InlineData("usb", "spk", true)]    // A=偽, B1=偽, B2=真
    [InlineData("spk", "usb", true)]    // A=偽, B1=偽, B2=偽
    public void マスターと同じ装置は選べない(string? master, string cue, bool enabled)
    {
        var r = CueRoutingPolicy.Resolve(master, cue, Devices);
        Assert.Equal(enabled, r.Enabled);
        if (enabled)
        {
            Assert.Equal(cue, r.DeviceId);
            Assert.Null(r.Reason);
        }
        else
        {
            Assert.Null(r.DeviceId);
            Assert.Equal(CueRoutingPolicy.SameAsMasterReason, r.Reason);
        }
    }

    [Fact]
    public void 一覧がnullなら例外() => Assert.Throws<ArgumentNullException>(() => CueRoutingPolicy.Resolve(null, null, null!));
}
