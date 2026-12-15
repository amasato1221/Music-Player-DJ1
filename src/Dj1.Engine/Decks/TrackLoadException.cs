namespace Dj1.Engine.Decks;

/// <summary>曲を読み込めなかったことを表す（メッセージは画面にそのまま出す日本語の理由）。</summary>
public sealed class TrackLoadException : Exception
{
    /// <summary>作成する。</summary>
    /// <param name="message">理由</param>
    public TrackLoadException(string message)
        : base(message)
    {
    }

    /// <summary>作成する。</summary>
    /// <param name="message">理由</param>
    /// <param name="inner">元の例外</param>
    public TrackLoadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
