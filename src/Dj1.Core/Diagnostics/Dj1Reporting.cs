using Dj1.Core.Logging;
using MusicSoftware.Core.Diagnostics;

namespace Dj1.Core.Diagnostics;

/// <summary>
/// 不具合の報告の決まり。送り先は P1 と同じ Sentry のプロジェクトなので、DJ1 のものは見分けられるようにする
/// （頭に【DJ1】、タグ app=dj1、リリース名 music-player-dj1@版。2026-12-15 本人指示）。
/// </summary>
public static class Dj1Reporting
{
    /// <summary>見分けるためのタグの名前</summary>
    public const string AppTagName = "app";

    /// <summary>見分けるためのタグの値</summary>
    public const string AppTagValue = "dj1";

    /// <summary>Sentry のリリース名の頭（P1 は music-software-p1@）</summary>
    public const string ReleasePrefix = "music-player-dj1@";

    /// <summary>初回に送信の同意を聞く題名</summary>
    public const string ConsentTitle = "不具合の情報の送信";

    /// <summary>初回に送信の同意を聞く文</summary>
    public const string ConsentMessage =
        "DJ1 で不具合やクラッシュが起きたとき、その情報を作成者に自動で送ってもよいですか？\n\n"
        + "送るもの：エラーの内容、アプリと OS の版、直前のログ（50行まで）\n"
        + "送らないもの：ユーザー名、PC 名、IP アドレス、ファイルの名前と場所（拡張子だけ残します）\n\n"
        + "あとから設定の「更新」ページでいつでも変えられます。";

    /// <summary>前回の異常終了を送ったときの上部バーの表示</summary>
    public const string ReportedStatus = "前回は正常に終了しなかったため、そのときの状況を作成者に送りました";

    /// <summary>前回の異常終了を送らなかったときの案内（DJ1 には意見送信の画面がないため設定へ案内する）</summary>
    public const string GuideMessage =
        "前回は DJ1 が正常に終了しませんでした。\n\n"
        + "不具合の情報を送る設定になっていないため、作成者には届いていません。\n"
        + "よければ設定の「更新」ページで「不具合の情報を作成者へ送る」をオンにしてください。";

    /// <summary>Sentry のリリース名（例 music-player-dj1@0.1.0）。</summary>
    /// <param name="version">アプリの版数</param>
    public static string Release(string version) => ReleasePrefix + version;
}

/// <summary>
/// 要約の頭に【DJ1】を付けてから次の窓口へ渡す報告の窓口（異常終了の報告など）。
/// </summary>
public sealed class TaggedProblemReporter : IProblemReporter
{
    private readonly IProblemReporter _inner;

    /// <summary>作成する。</summary>
    /// <param name="inner">次の窓口</param>
    public TaggedProblemReporter(IProblemReporter inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <inheritdoc />
    public void Report(ProblemReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _inner.Report(report with { Summary = Dj1Log.WithTag(report.Summary) });
    }
}
