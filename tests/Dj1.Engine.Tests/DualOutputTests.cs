using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Engine.Output;
using Dj1.Tests.Shared;
using MusicSoftware.Core.Settings;

namespace Dj1.Engine.Tests;

/// <summary>2 つの出力装置の開き方（テスト仕様書 T-E18〜E26）。</summary>
public class DualOutputTests
{
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly DjEngine _engine = new();
    private readonly ListLogger _log = new();

    private DualOutput Create() => new(_master, _cue, _engine, _log);

    [Fact]
    public void ヘッドホンなしはマスターだけ開く()
    {
        using var output = Create();
        output.Apply(new AudioSettings { BufferMs = 20, OutputMode = AudioOutputMode.Exclusive });
        Assert.Equal([(null, 20, AudioOutputMode.Exclusive)], _master.Starts);
        Assert.Empty(_cue.Starts);
        Assert.Same(_engine.MasterBus, Assert.Single(_master.Sources));
        Assert.Empty(_cue.Sources);
        Assert.Equal("スピーカー", output.MasterDeviceName);
        Assert.Null(output.CueDeviceName);
        Assert.DoesNotContain(_log.Lines, l => l.StartsWith("WARN", StringComparison.Ordinal));
    }

    [Fact]
    public void ヘッドホンありは別の装置を共有モードで開く()
    {
        using var output = Create();
        output.Apply(new AudioSettings { CueDeviceId = "usb", BufferMs = 10, OutputMode = AudioOutputMode.Exclusive });
        Assert.Equal([("usb", 10, AudioOutputMode.Shared)], _cue.Starts);
        Assert.Same(_engine.CueBus, Assert.Single(_cue.Sources));
        Assert.True(output.CueRoute.Enabled);
        Assert.Equal("USB オーディオ", output.CueDeviceName);
    }

    [Fact]
    public void 開き直してもつなぐのは一度だけ()
    {
        using var output = Create();
        var s = new AudioSettings { CueDeviceId = "usb" };
        output.Apply(s);
        output.Apply(s);
        Assert.Single(_master.Sources);
        Assert.Single(_cue.Sources);
        Assert.Equal(2, _master.Starts.Count);
    }

    [Fact]
    public void ヘッドホンをなしに戻すと出口を外す()
    {
        using var output = Create();
        output.Apply(new AudioSettings { CueDeviceId = "usb" });
        output.Apply(new AudioSettings());
        Assert.Empty(_cue.Sources);
        Assert.False(output.CueRoute.Enabled);
    }

    [Fact]
    public void マスターと同じ装置なら鳴らさず警告を書く()
    {
        using var output = Create();
        output.Apply(new AudioSettings { CueDeviceId = "spk" });
        Assert.Empty(_cue.Starts);
        Assert.Contains("WARN " + CueRoutingPolicy.SameAsMasterReason, _log.Lines);
    }

    [Fact]
    public void 状態を返す()
    {
        _master.Exclusive = true;
        using var output = Create();
        Assert.True(output.SupportsExclusiveMode);
        Assert.Equal(2, output.GetDevices().Count);
        Assert.Equal(TimeSpan.FromMilliseconds(12), output.MasterLatency);
        Assert.Equal(AudioOutputMode.Shared, output.MasterMode);
    }

    [Fact]
    public void 閉じると装置もつなぎも閉じ二度目は何もしない()
    {
        var output = Create();
        output.Apply(new AudioSettings { CueDeviceId = "usb" });
        output.Dispose();
        output.Dispose();
        Assert.True(_master.Disposed);
        Assert.True(_cue.Disposed);
        Assert.Empty(_master.Sources);
        Assert.Empty(_cue.Sources);
        Assert.Throws<ObjectDisposedException>(() => output.Apply(new AudioSettings()));
    }

    [Fact]
    public void 開く前に閉じても大丈夫()
    {
        var output = Create();
        output.Dispose();
        Assert.True(_master.Disposed);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new DualOutput(null!, _cue, _engine, _log));
        Assert.Throws<ArgumentNullException>(() => new DualOutput(_master, null!, _engine, _log));
        Assert.Throws<ArgumentNullException>(() => new DualOutput(_master, _cue, null!, _log));
        Assert.Throws<ArgumentNullException>(() => new DualOutput(_master, _cue, _engine, null!));
        using var output = Create();
        Assert.Throws<ArgumentNullException>(() => output.Apply(null!));
    }
}
