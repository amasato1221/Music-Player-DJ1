using System.Text;
using Dj1.Library.Scanning;
using MusicSoftware.Core.Logging;

namespace Dj1.Library.Tests;

/// <summary>テスト用の一時フォルダ（終わったら消す）。</summary>
public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dj1-lib-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>中のファイルの場所（フォルダも作る）</summary>
    public string File(params string[] parts)
    {
        string p = System.IO.Path.Combine([Path, .. parts]);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);
        return p;
    }

    /// <summary>中身のあるファイルを作る</summary>
    public string Touch(params string[] parts)
    {
        string p = File(parts);
        System.IO.File.WriteAllText(p, "x");
        return p;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>ログを記録する。</summary>
public sealed class RecordingLogger : IAppLogger
{
    public List<string> Infos { get; } = [];

    public List<string> Warns { get; } = [];

    public List<string> Errors { get; } = [];

    public void Info(string message) => Infos.Add(message);

    public void Warn(string message, Exception? ex = null) => Warns.Add(message);

    public void Error(string message, Exception? ex = null) => Errors.Add(message);
}

/// <summary>時刻を決められる TimeProvider（地域は UTC+9 固定）。</summary>
public sealed class FakeTime : TimeProvider
{
    public static readonly TimeZoneInfo Tokyo = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");

    public DateTimeOffset Now { get; set; } = new(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => Tokyo;
}

/// <summary>決めたタグを返す（場所ごと。なければ null = 読めない）。</summary>
public sealed class FakeTagReader : ITagReader
{
    public Dictionary<string, TrackTags> Tags { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Reads { get; } = [];

    public TrackTags? Read(string path)
    {
        Reads.Add(path);
        return Tags.TryGetValue(path, out TrackTags? t) ? t : null;
    }
}

/// <summary>テスト用の音声ファイルを作る。</summary>
public static class AudioFiles
{
    /// <summary>無音の WAV（16bit モノラル 8kHz）を書く。</summary>
    public static string WriteWav(string path, double seconds)
    {
        const int rate = 8000;
        int samples = (int)(rate * seconds);
        int dataBytes = samples * 2;
        using var fs = System.IO.File.Create(path);
        using var w = new BinaryWriter(fs, Encoding.ASCII);
        w.Write("RIFF"u8);
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(dataBytes);
        w.Write(new byte[dataBytes]);
        return path;
    }
}
