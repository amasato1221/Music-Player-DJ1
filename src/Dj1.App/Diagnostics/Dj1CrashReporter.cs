using System.Diagnostics.CodeAnalysis;
using Dj1.Core.Diagnostics;
using Dj1.Core.Logging;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Logging;
using Sentry;

namespace Dj1.App.Diagnostics;

/// <summary>
/// 不具合やクラッシュの情報を Sentry 経由で作成者へ送る（P1 の CrashReporter と同じ決まり）。
/// 送り先は P1 と同じプロジェクトで、DJ1 のものは頭に【DJ1】・タグ app=dj1・リリース名 music-player-dj1@版 で見分ける（2026-12-15 本人指示）。
/// 送るのは利用者が同意したときだけ。送る前にユーザー名・PC 名・ファイルの場所を伏せる。
/// </summary>
public sealed class Dj1CrashReporter : IProblemReporter, IDisposable
{
    /// <summary>送り先（P1 と同じ Sentry の DSN。送ることしかできない値なので公開リポジトリに書いてよい）</summary>
    public const string Dsn = "https://9b68d2d03fbad682cb3ae4184cd5dea0@o4512558931378176.ingest.us.sentry.io/4512558942191616";

    private readonly Func<bool?> _consent;
    private readonly Func<string?> _readLog;
    private readonly IAppLogger _logger;
    private readonly PrivacyScrubber _scrubber = new(Environment.UserName, Environment.MachineName);
    private readonly IDisposable? _sdk;
    private int _sentThisSession;

    /// <summary>作成して Sentry を準備する。</summary>
    /// <param name="appVersion">アプリの版</param>
    /// <param name="consent">そのときの同意（設定の値を毎回読む）</param>
    /// <param name="readLog">今日のログの内容を読む（読めなければ null）</param>
    /// <param name="logger">ログ</param>
    [ExcludeFromCodeCoverage(Justification = "本物の Sentry を準備する。送る前の処理（Prepare）はテストで確かめる")]
    public Dj1CrashReporter(string appVersion, Func<bool?> consent, Func<string?> readLog, IAppLogger logger)
        : this(consent, readLog, logger)
    {
        try
        {
            _sdk = SentrySdk.Init(o =>
            {
                o.Dsn = Dsn;
                o.Release = Dj1Reporting.Release(appVersion);
                o.Environment = "production";
                o.IsGlobalModeEnabled = true;     // デスクトップアプリ向けの設定
                o.SendDefaultPii = false;         // ユーザー名や IP アドレスを付けない
                o.ServerName = string.Empty;      // PC 名を付けない
                o.AutoSessionTracking = false;    // 利用状況は送らない
                o.MaxBreadcrumbs = 0;             // 操作の履歴は送らない（ログの最後の行だけ添える）
                o.SetBeforeSend((e, _) => Prepare(e));
            });
        }
        catch (Exception ex)
        {
            _logger.Warn("不具合の送信の準備に失敗しました", ex);
        }
    }

    /// <summary>Sentry を準備せずに作る（送る前の処理を確かめるテスト用）。</summary>
    internal Dj1CrashReporter(Func<bool?> consent, Func<string?> readLog, IAppLogger logger)
    {
        _consent = consent ?? throw new ArgumentNullException(nameof(consent));
        _readLog = readLog ?? throw new ArgumentNullException(nameof(readLog));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>画面の処理で起きた想定外のエラーを送る（同意がなければ Prepare が止める）。</summary>
    [ExcludeFromCodeCoverage(Justification = "本物の Sentry に送る")]
    public void Capture(Exception exception)
    {
        try
        {
            SentrySdk.CaptureException(exception);
            SentrySdk.Flush(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            _logger.Warn("不具合の送信に失敗しました", ex);
        }
    }

    /// <summary>例外ではない失敗（前回の異常終了など）を送る（同意がなければ Prepare が止める）。</summary>
    [ExcludeFromCodeCoverage(Justification = "本物の Sentry に送る。中身は BuildEvent・Prepare をテストで確かめる")]
    public void Report(ProblemReport report)
    {
        try
        {
            SentrySdk.CaptureEvent(BuildEvent(report));
            SentrySdk.Flush(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            _logger.Warn("失敗の報告の送信に失敗しました", ex);
        }
    }

    /// <inheritdoc />
    [ExcludeFromCodeCoverage(Justification = "本物の Sentry を閉じる")]
    public void Dispose() => _sdk?.Dispose();

    /// <summary>例外ではない失敗を Sentry の出来事にする（同じ種類・同じ要約は 1 つの issue にまとまる）。</summary>
    internal static SentryEvent BuildEvent(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var e = new SentryEvent
        {
            Message = new SentryMessage { Message = Dj1Log.WithTag(report.Summary) },
            Level = SentryLevel.Warning,
        };
        e.SetTag("category", report.Category);
        e.SetFingerprint(Dj1Reporting.AppTagValue, report.Category, report.Summary);
        foreach (KeyValuePair<string, string?> item in report.Details)
        {
            e.SetExtra(item.Key, item.Value);
        }

        return e;
    }

    /// <summary>送る直前に呼ばれる。送らないときは null を返す。DJ1 の印を付け、個人の情報を伏せる。</summary>
    internal SentryEvent? Prepare(SentryEvent e)
    {
        if (!CrashReportPolicy.ShouldSend(_consent(), hasDestination: true, _sentThisSession))
        {
            return null;
        }

        _sentThisSession++;
        e.ServerName = null;
        e.User = new SentryUser();
        e.Contexts.Device.Name = null;
        e.SetTag(Dj1Reporting.AppTagName, Dj1Reporting.AppTagValue);
        if (e.Message is not null)
        {
            e.Message.Message = Dj1Log.WithTag(_scrubber.Scrub(e.Message.Message));
            e.Message.Formatted = e.Message.Formatted is null ? null : Dj1Log.WithTag(_scrubber.Scrub(e.Message.Formatted));
        }

        // 例外の一覧は null を入れても空の一覧が返る（Sentry の決まり。テストで確かめている）
        foreach (Sentry.Protocol.SentryException ex in e.SentryExceptions!)
        {
            // Sentry の題名は「例外の型: 文」になるので、文の頭に【DJ1】を付ける
            ex.Value = Dj1Log.WithTag(_scrubber.Scrub(ex.Value));
            foreach (SentryStackFrame frame in ex.Stacktrace?.Frames ?? [])
            {
                frame.AbsolutePath = _scrubber.Scrub(frame.AbsolutePath);
                frame.FileName = _scrubber.Scrub(frame.FileName);
            }
        }

        foreach (KeyValuePair<string, object?> item in e.Extra.ToList())
        {
            e.SetExtra(item.Key, _scrubber.Scrub(item.Value?.ToString()));
        }

        e.SetExtra("log", _scrubber.Scrub(CrashReportPolicy.Tail(_readLog())));
        return e;
    }
}
