using Dj1.Core.Diagnostics;
using Dj1.Core.Help;
using MusicSoftware.Core.Diagnostics;

namespace Dj1.Core.Tests;

/// <summary>利用上の注意と不具合の報告の決まり（テスト仕様書 T-C34〜C39）。</summary>
public class NoticeAndReportingTests
{
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(Dj1Notices.Version, false)]
    [InlineData(Dj1Notices.Version + 1, false)]
    public void 同意した版が古ければ聞き直す(int accepted, bool expected) =>
        Assert.Equal(expected, Dj1Notices.NeedsAgreement(accepted));

    [Fact]
    public void 注意書きは権利と音量と送信とソフトについての4つ()
    {
        Assert.Equal(["曲の権利について", "音量と耳について", "不具合の情報の送信について", "このソフトについて"], Dj1Notices.All.Select(n => n.Title));
        Assert.All(Dj1Notices.All, n => Assert.False(string.IsNullOrWhiteSpace(n.Body)));
        Assert.Equal("利用上の注意", Dj1Notices.Title);
    }

    [Fact]
    public void リリース名はDJ1の名前で付ける() => Assert.Equal("music-player-dj1@0.1.0", Dj1Reporting.Release("0.1.0"));

    [Fact]
    public void 同意の文は送るものと送らないものを書く()
    {
        Assert.Contains("送るもの", Dj1Reporting.ConsentMessage);
        Assert.Contains("送らないもの", Dj1Reporting.ConsentMessage);
        Assert.Contains("「更新」ページ", Dj1Reporting.GuideMessage);
    }

    [Fact]
    public void 報告の要約の頭に印を付けて渡す()
    {
        var inner = new ListReporter();
        var tagged = new TaggedProblemReporter(inner);
        var details = new Dictionary<string, string?> { ["k"] = "v" };
        tagged.Report(new ProblemReport("abnormal-exit", "前回の起動が正常に終了しませんでした", details));
        tagged.Report(new ProblemReport("x", "【DJ1】済み", details));
        Assert.Equal("【DJ1】前回の起動が正常に終了しませんでした", inner.Reports[0].Summary);
        Assert.Equal("abnormal-exit", inner.Reports[0].Category);
        Assert.Same(details, inner.Reports[0].Details);
        Assert.Equal("【DJ1】済み", inner.Reports[1].Summary);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new TaggedProblemReporter(null!));
        Assert.Throws<ArgumentNullException>(() => new TaggedProblemReporter(new ListReporter()).Report(null!));
    }

    private sealed class ListReporter : IProblemReporter
    {
        public List<ProblemReport> Reports { get; } = [];

        public void Report(ProblemReport report) => Reports.Add(report);
    }
}
