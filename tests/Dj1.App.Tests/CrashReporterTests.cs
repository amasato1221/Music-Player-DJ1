using Dj1.App.Diagnostics;
using Dj1.Tests.Shared;
using MusicSoftware.Core.Diagnostics;
using Sentry;
using Sentry.Protocol;

namespace Dj1.App.Tests;

/// <summary>不具合の送信の前処理（テスト仕様書 T-A60〜A66）。本物の Sentry には送らない。</summary>
public class CrashReporterTests
{
    private readonly ListLogger _log = new();
    private bool? _consent = true;
    private string? _logText = "1行目\n2行目";

    private Dj1CrashReporter Create() => new(() => _consent, () => _logText, _log);

    [Fact]
    public void 失敗の報告は頭に印を付けて種類と追加の情報を載せる()
    {
        var e = Dj1CrashReporter.BuildEvent(new ProblemReport("abnormal-exit", "止まりました", new Dictionary<string, string?> { ["last_mode"] = "dj1" }));
        Assert.Equal("【DJ1】止まりました", e.Message!.Message);
        Assert.Equal(SentryLevel.Warning, e.Level);
        Assert.Equal("abnormal-exit", e.Tags["category"]);
        Assert.Equal(["dj1", "abnormal-exit", "止まりました"], e.Fingerprint);
        Assert.Equal("dj1", e.Extra["last_mode"]);
        Assert.Throws<ArgumentNullException>(() => Dj1CrashReporter.BuildEvent(null!));
    }

    /// <summary>送るかどうか（同意 × 送った数。CrashReportPolicy の判定を通す）</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void 同意したときだけ送る(bool? consent, bool expected)
    {
        _consent = consent;
        Assert.Equal(expected, Create().Prepare(new SentryEvent()) is not null);
    }

    [Fact]
    public void 一回の起動で送るのは上限まで()
    {
        var reporter = Create();
        for (int i = 0; i < CrashReportPolicy.MaxReportsPerSession; i++)
        {
            Assert.NotNull(reporter.Prepare(new SentryEvent()));
        }

        Assert.Null(reporter.Prepare(new SentryEvent()));
    }

    [Fact]
    public void 送る前にDJ1の印を付け個人の情報を伏せログを添える()
    {
        string user = Environment.UserName;
        var e = new SentryEvent
        {
            Message = new SentryMessage { Message = $"C:\\Users\\{user}\\Music\\曲.mp3 を開けません", Formatted = "書式つき" },
            ServerName = "PC",
            User = new SentryUser { Username = "誰か" },
            SentryExceptions =
            [
                new SentryException
                {
                    Value = "読めません",
                    Stacktrace = new SentryStackTrace { Frames = [new SentryStackFrame { AbsolutePath = $"/Users/{user}/src/a.cs", FileName = "a.cs" }] },
                },
                new SentryException { Value = "【DJ1】中身" },
            ],
        };
        e.Contexts.Device.Name = "PC";
        e.SetExtra("path", $"/Users/{user}/x.wav");
        e.SetExtra("empty", null);

        var result = Create().Prepare(e)!;
        Assert.Null(result.ServerName);
        Assert.Null(result.User.Username);
        Assert.Null(result.Contexts.Device.Name);
        Assert.Equal("dj1", result.Tags["app"]);
        Assert.StartsWith("【DJ1】", result.Message!.Message);
        Assert.DoesNotContain(user, result.Message.Message!);
        Assert.Equal("【DJ1】書式つき", result.Message.Formatted);
        var exceptions = result.SentryExceptions!.ToList();
        Assert.Equal("【DJ1】読めません", exceptions[0].Value);
        Assert.DoesNotContain(user, exceptions[0].Stacktrace!.Frames[0].AbsolutePath!);
        Assert.Equal("【DJ1】中身", exceptions[1].Value);
        Assert.DoesNotContain(user, (string)result.Extra["path"]!);
        Assert.Equal("1行目\n2行目", result.Extra["log"]);
    }

    [Fact]
    public void 文や例外やログがなくても送れる()
    {
        _logText = null;
        var e = new SentryEvent { Message = new SentryMessage { Message = "文だけ" } };
        var result = Create().Prepare(e)!;
        Assert.Equal("【DJ1】文だけ", result.Message!.Message);
        Assert.Null(result.Message.Formatted);
        Assert.Equal(string.Empty, result.Extra["log"]);

        var bare = Create().Prepare(new SentryEvent { Message = null, SentryExceptions = null })!;
        Assert.Null(bare.Message);
        Assert.Empty(bare.SentryExceptions!);   // null を入れても空の一覧が返る
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new Dj1CrashReporter(null!, () => null, _log));
        Assert.Throws<ArgumentNullException>(() => new Dj1CrashReporter(() => null, null!, _log));
        Assert.Throws<ArgumentNullException>(() => new Dj1CrashReporter(() => null, () => null, null!));
    }
}
