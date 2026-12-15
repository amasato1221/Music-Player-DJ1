using MusicSoftware.Core.Help;

namespace Dj1.Core.Help;

/// <summary>
/// 利用上の注意（W-07、F-06）。初回に同意してもらい、以後は「ヘルプ」からいつでも読める（P1 と同じ決まり）。
/// 中身を大きく変えたら <see cref="Version"/> を上げる（次の起動でもう一度同意してもらう）。
/// </summary>
public static class Dj1Notices
{
    /// <summary>注意書きの版</summary>
    public const int Version = 1;

    /// <summary>画面の題名</summary>
    public const string Title = "利用上の注意";

    /// <summary>注意書きの一覧</summary>
    public static IReadOnlyList<UsageNotice> All { get; } =
    [
        new("曲の権利について",
            "DJ1 で使う曲の権利は、それぞれの作者・権利者にあります。ミックスを録音したものを公開・配布・配信するときは、使った曲の権利者の許可が必要です。個人で楽しむ範囲で使ってください。"),
        new("音量と耳について",
            "ヘッドホンやスピーカーの音量に気をつけてください。大きな音を長い時間聞き続けると耳を傷めることがあります。出力の装置を切り替えるときは、先に音量を下げてください。"),
        new("不具合の情報の送信について",
            "同意した場合だけ、不具合やクラッシュの情報（エラーの内容、アプリと OS の版、直前のログ）を作成者へ送ります。ユーザー名・PC 名・IP アドレス・ファイルの名前と場所は送りません。設定の「更新」ページでいつでも変えられます。"),
        new("このソフトについて",
            "DJ1 は作成者と知人が使うための非商用のソフトです。動作の保証はありません。大切な録音や曲のファイルは、別の場所にも保存しておいてください。"),
    ];

    /// <summary>
    /// 同意を聞く必要があるか（同意した版が今の版より古いとき）。
    /// </summary>
    /// <param name="acceptedVersion">同意した版（0 はまだ同意していない）</param>
    public static bool NeedsAgreement(int acceptedVersion) => acceptedVersion < Version;
}
