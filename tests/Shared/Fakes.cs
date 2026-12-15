using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace Dj1.Tests.Shared;

/// <summary>テスト用の出力装置（開いた回数・つないだ音を記録する）。</summary>
public sealed class FakeOutputDevice : IAudioOutputDevice
{
    /// <summary>装置の一覧</summary>
    public List<AudioDeviceInfo> Devices { get; } =
    [
        new("spk", "スピーカー", true),
        new("usb", "USB オーディオ", false),
    ];

    /// <summary>Start の呼び出し（装置・バッファ・方式）</summary>
    public List<(string? DeviceId, int BufferMs, AudioOutputMode Mode)> Starts { get; } = [];

    /// <summary>つないでいる音</summary>
    public List<ISampleProvider> Sources { get; } = [];

    /// <summary>Start で投げる例外（null なら投げない）</summary>
    public Exception? StartError { get; set; }

    /// <summary>GetDevices で投げる例外（null なら投げない）</summary>
    public Exception? DevicesError { get; set; }

    /// <summary>排他モードを選べるか</summary>
    public bool Exclusive { get; set; }

    /// <summary>Dispose されたか</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public event EventHandler? DeviceChanged;

    /// <inheritdoc />
    public WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    /// <inheritdoc />
    public float MasterVolume { get; set; } = 1f;

    /// <inheritdoc />
    public string DeviceName { get; private set; } = "（未接続）";

    /// <inheritdoc />
    public TimeSpan Latency { get; } = TimeSpan.FromMilliseconds(12);

    /// <inheritdoc />
    public bool SupportsExclusiveMode => Exclusive;

    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices() => DevicesError is null ? Devices : throw DevicesError;

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs) => Start(deviceId, bufferMs, AudioOutputMode.Shared);

    /// <inheritdoc />
    public void Start(string? deviceId, int bufferMs, AudioOutputMode mode)
    {
        if (StartError is not null)
        {
            throw StartError;
        }

        Starts.Add((deviceId, bufferMs, mode));
        DeviceName = Devices.FirstOrDefault(d => d.Id == deviceId)?.Name ?? Devices.First(d => d.IsDefault).Name;
        DeviceChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public IDisposable AddSource(ISampleProvider source, string name)
    {
        Sources.Add(source);
        return new Link(() => Sources.Remove(source));
    }

    /// <inheritdoc />
    public void Dispose() => Disposed = true;

    private sealed class Link(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }
}

/// <summary>テスト用のログ（書いた内容を残す）。</summary>
public sealed class ListLogger : IAppLogger
{
    /// <summary>書いた行（"INFO 文" の形）</summary>
    public List<string> Lines { get; } = [];

    /// <inheritdoc />
    public void Info(string message) => Lines.Add("INFO " + message);

    /// <inheritdoc />
    public void Warn(string message, Exception? ex = null) => Lines.Add("WARN " + message);

    /// <inheritdoc />
    public void Error(string message, Exception? ex = null) => Lines.Add("ERROR " + message);
}

/// <summary>テスト用の設定ファイル（メモリだけ）。</summary>
public sealed class MemorySettingsStore : ISettingsStore
{
    /// <summary>節ごとの値</summary>
    public Dictionary<string, object> Sections { get; } = [];

    /// <summary>Flush の回数</summary>
    public int FlushCount { get; private set; }

    /// <inheritdoc />
    public T Load<T>(string section) where T : class, new() => Sections.TryGetValue(section, out var v) && v is T t ? t : new T();

    /// <inheritdoc />
    public void Save<T>(string section, T value) where T : class => Sections[section] = value;

    /// <inheritdoc />
    public void Flush() => FlushCount++;
}

/// <summary>テスト用の時刻（決まった時刻を返す）。</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    /// <summary>返す時刻</summary>
    public DateTimeOffset Now { get; set; } = now;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST");
}
