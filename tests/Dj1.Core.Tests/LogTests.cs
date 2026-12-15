using Dj1.Core.Logging;
using MusicSoftware.Core.Logging;

namespace Dj1.Core.Tests;

/// <summary>ログの【DJ1】の印（テスト仕様書 T-C17〜C20）。</summary>
public class LogTests
{
    [Theory]
    [InlineData("起動しました", "【DJ1】起動しました")]
    [InlineData("【DJ1】起動しました", "【DJ1】起動しました")]
    [InlineData("", "【DJ1】")]
    [InlineData(null, "【DJ1】")]
    public void 頭に印を一つだけ付ける(string? message, string expected) => Assert.Equal(expected, Dj1Log.WithTag(message));

    [Fact]
    public void 印を付けて次のログへ渡す()
    {
        var inner = new Recorder();
        var logger = new TaggedLogger(inner);
        var ex = new InvalidOperationException();
        logger.Info("a");
        logger.Warn("b", ex);
        logger.Error("c");
        Assert.Equal(["I【DJ1】a", "W【DJ1】b", "E【DJ1】c"], inner.Lines);
        Assert.Same(ex, inner.LastException);
    }

    [Fact]
    public void 次のログがnullなら例外() => Assert.Throws<ArgumentNullException>(() => new TaggedLogger(null!));

    private sealed class Recorder : IAppLogger
    {
        public List<string> Lines { get; } = [];

        public Exception? LastException { get; private set; }

        public void Info(string message) => Lines.Add("I" + message);

        public void Warn(string message, Exception? ex = null)
        {
            Lines.Add("W" + message);
            LastException = ex;
        }

        public void Error(string message, Exception? ex = null) => Lines.Add("E" + message);
    }
}
