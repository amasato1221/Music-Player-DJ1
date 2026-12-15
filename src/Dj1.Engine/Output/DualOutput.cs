using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;

namespace Dj1.Engine.Output;

/// <summary>
/// マスター出力とヘッドホン出力の 2 つの装置を開き、エンジンの 2 つの出口をつなぐ（基本設計書 3.3）。
/// 装置は P1 の出力部品（Windows は WASAPI、Mac は PortAudio）を 2 つ使う。
/// </summary>
public sealed class DualOutput : IDisposable
{
    private readonly IAudioOutputDevice _master;
    private readonly IAudioOutputDevice _cue;
    private readonly DjEngine _engine;
    private readonly IAppLogger _logger;
    private IDisposable? _masterLink;
    private IDisposable? _cueLink;
    private bool _disposed;

    /// <summary>作成する（装置はまだ開かない）。</summary>
    /// <param name="master">マスター用の出力装置</param>
    /// <param name="cue">ヘッドホン用の出力装置</param>
    /// <param name="engine">エンジン</param>
    /// <param name="logger">ログ</param>
    public DualOutput(IAudioOutputDevice master, IAudioOutputDevice cue, DjEngine engine, IAppLogger logger)
    {
        _master = master ?? throw new ArgumentNullException(nameof(master));
        _cue = cue ?? throw new ArgumentNullException(nameof(cue));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>今のヘッドホン出力の状態</summary>
    public CueRoute CueRoute { get; private set; } = CueRoute.None;

    /// <summary>マスター出力の装置名</summary>
    public string MasterDeviceName => _master.DeviceName;

    /// <summary>ヘッドホン出力の装置名（鳴らしていないときは null）</summary>
    public string? CueDeviceName => CueRoute.Enabled ? _cue.DeviceName : null;

    /// <summary>マスター出力の遅れ</summary>
    public TimeSpan MasterLatency => _master.Latency;

    /// <summary>マスター出力を実際に鳴らしている方式</summary>
    public AudioOutputMode MasterMode => _master.ActiveMode;

    /// <summary>出力装置の一覧（マスター・ヘッドホン共通）</summary>
    public IReadOnlyList<MusicSoftware.Audio.Abstractions.AudioDeviceInfo> GetDevices() => _master.GetDevices();

    /// <summary>マスター出力で低遅延（排他モード）を選べるか</summary>
    public bool SupportsExclusiveMode => _master.SupportsExclusiveMode;

    /// <summary>
    /// 設定どおりに装置を開く（開き直しにも使う）。
    /// </summary>
    /// <param name="settings">音声出力の設定</param>
    public void Apply(AudioSettings settings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(settings);

        _master.Start(settings.MasterDeviceId, settings.BufferMs, settings.OutputMode);
        _masterLink ??= _master.AddSource(_engine.MasterBus, "DJ1 マスター");
        _logger.Info($"マスター出力を開きました: {_master.DeviceName}");

        CueRoute = CueRoutingPolicy.Resolve(settings.MasterDeviceId, settings.CueDeviceId, _master.GetDevices());
        if (CueRoute.Enabled)
        {
            _cue.Start(CueRoute.DeviceId, settings.BufferMs, AudioOutputMode.Shared);
            _cueLink ??= _cue.AddSource(_engine.CueBus, "DJ1 ヘッドホン");
            _logger.Info($"ヘッドホン出力を開きました: {_cue.DeviceName}");
            return;
        }

        // 鳴らさないときは出口を外す（装置は開いたままでも無音）
        _cueLink?.Dispose();
        _cueLink = null;
        if (CueRoute.Reason is not null)
        {
            _logger.Warn(CueRoute.Reason);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _masterLink?.Dispose();
        _cueLink?.Dispose();
        _cue.Dispose();
        _master.Dispose();
    }
}
