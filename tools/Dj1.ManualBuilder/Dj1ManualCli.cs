using System.Diagnostics.CodeAnalysis;
using MusicSoftware.ManualBuilder;

namespace Dj1.ManualBuilder;

/// <summary>
/// DJ1 の説明書を作るコマンドラインの処理（引数を読む → P1 の部品で HTML を作る → 題名を DJ1 にする → Chrome で PDF に印刷する）。
/// 引数は P1 の ManualBuilder と同じ（<c>--platform windows|mac</c>・<c>--source</c>・<c>--images</c>・<c>--version</c>・<c>--icon</c>・<c>--html</c>・<c>--pdf</c>・<c>--chrome</c>）。
/// </summary>
public static class Dj1ManualCli
{
    /// <summary>説明書の題名</summary>
    public const string Title = "DJ1 説明書";

    /// <summary>表紙の大きな名前</summary>
    public const string CoverName = "DJ1";

    /// <summary>
    /// P1 の部品が作った HTML の題名を DJ1 にする（窓の題名と表紙の名前の 2 か所。本文は原稿のまま）。
    /// </summary>
    /// <param name="html">P1 の部品が作った HTML</param>
    public static string Rebrand(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return html
            .Replace("<title>" + ManualDocument.Title, "<title>" + Title, StringComparison.Ordinal)
            .Replace("<p class=\"cover-title\">Music Software P1</p>", $"<p class=\"cover-title\">{CoverName}</p>", StringComparison.Ordinal);
    }

    /// <summary>実行する。成功なら 0、失敗なら 1（理由は <paramref name="error"/> に書く）。</summary>
    /// <param name="args">引数</param>
    /// <param name="output">知らせの出力</param>
    /// <param name="error">警告・エラーの出力</param>
    /// <param name="runner">Chrome を動かす部品</param>
    /// <param name="os">動いている OS</param>
    /// <param name="env">環境変数を読む処理（Chrome を探すとき）</param>
    /// <param name="today">表紙に出す作成日</param>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, IProcessRunner runner, HostOs os, Func<string, string?> env, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            ManualOptions options = ManualOptions.Parse(args);
            ManualResult result = ManualDocument.Build(options, today);
            foreach (string warning in result.Warnings)
            {
                error.WriteLine($"警告：{warning}");
            }

            string html = options.HtmlPath ?? Path.Combine(Path.GetTempPath(), $"dj1-manual-{Guid.NewGuid():N}.html");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(html))!);
            File.WriteAllText(html, Rebrand(result.Html));
            output.WriteLine($"HTML を作りました：{html}");
            if (options.PdfPath is not null)
            {
                try
                {
                    string chrome = ChromePdfPrinter.Find(options.ChromePath, os, File.Exists, env);
                    new ChromePdfPrinter(runner).Print(chrome, html, options.PdfPath, os);
                    output.WriteLine($"PDF を作りました：{options.PdfPath}");
                }
                finally
                {
                    if (options.HtmlPath is null)
                    {
                        File.Delete(html);
                    }
                }
            }

            return 0;
        }
        catch (ManualException ex)
        {
            error.WriteLine($"エラー：{ex.Message}");
            return 1;
        }
    }
}

/// <summary>入口。</summary>
[ExcludeFromCodeCoverage(Justification = "本物の標準出力・プロセス・時計（日本時間）を Dj1ManualCli に渡すだけ")]
public static class Program
{
    /// <summary>入口。</summary>
    public static int Main(string[] args) =>
        Dj1ManualCli.Run(args, Console.Out, Console.Error, new SystemProcessRunner(), ChromePdfPrinter.CurrentOs(), Environment.GetEnvironmentVariable, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9)));
}
