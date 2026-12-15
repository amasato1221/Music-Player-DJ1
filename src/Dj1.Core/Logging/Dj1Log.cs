using MusicSoftware.Core.Logging;

namespace Dj1.Core.Logging;

/// <summary>
/// DJ1 のログの見分け方。不具合の報告は P1 と同じ送り先を使うため、DJ1 のものは頭に【DJ1】を付ける（2026-12-15 本人指示）。
/// </summary>
public static class Dj1Log
{
    /// <summary>頭に付ける印</summary>
    public const string Tag = "【DJ1】";

    /// <summary>
    /// 頭に【DJ1】を付ける（既に付いていればそのまま）。
    /// </summary>
    /// <param name="message">文</param>
    public static string WithTag(string? message)
    {
        string text = message ?? string.Empty;
        return text.StartsWith(Tag, StringComparison.Ordinal) ? text : Tag + text;
    }
}

/// <summary>頭に【DJ1】を付けてから次のログへ渡すログ。</summary>
public sealed class TaggedLogger : IAppLogger
{
    private readonly IAppLogger _inner;

    /// <summary>作成する。</summary>
    /// <param name="inner">次のログ</param>
    public TaggedLogger(IAppLogger inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <inheritdoc />
    public void Info(string message) => _inner.Info(Dj1Log.WithTag(message));

    /// <inheritdoc />
    public void Warn(string message, Exception? ex = null) => _inner.Warn(Dj1Log.WithTag(message), ex);

    /// <inheritdoc />
    public void Error(string message, Exception? ex = null) => _inner.Error(Dj1Log.WithTag(message), ex);
}
