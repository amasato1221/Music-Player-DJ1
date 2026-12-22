using System.Text.RegularExpressions;
using Dj1.ManualBuilder;
using MusicSoftware.ManualBuilder;

namespace Dj1.ManualBuilder.Tests;

/// <summary>
/// 説明書を作る道具のテスト（説明書 テスト仕様書 T-M01〜M12）。
/// Chrome は動かさず、<see cref="FakeRunner"/> が PDF の代わりのファイルを書く。
/// </summary>
public sealed class Dj1ManualCliTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-manual-tests-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _out = new();
    private readonly StringWriter _err = new();

    public Dj1ManualCliTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        Directory.CreateDirectory(Path.Combine(_dir, "img"));
        File.WriteAllText(Chrome, "chrome");
    }

    /// <summary>Chrome の代わりのファイル（ある場所を指定しないと探しに行くため）</summary>
    private string Chrome => Path.Combine(_dir, "chrome");

    public void Dispose()
    {
        _out.Dispose();
        _err.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Chrome の代わり。--print-to-pdf の場所に中身を書く。</summary>
    private sealed class FakeRunner : IProcessRunner
    {
        public int ExitCode { get; init; }

        public bool WritePdf { get; init; } = true;

        public IReadOnlyList<string> Arguments { get; private set; } = [];

        /// <summary>呼ばれたときに HTML がまだあったか</summary>
        public bool HtmlExistedWhileRunning { get; private set; }

        public int Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
        {
            Arguments = arguments;
            HtmlExistedWhileRunning = HtmlPath(arguments) is { } h && File.Exists(h);
            if (WritePdf)
            {
                string pdf = arguments.First(a => a.StartsWith("--print-to-pdf=", StringComparison.Ordinal))["--print-to-pdf=".Length..];
                File.WriteAllText(pdf, "%PDF-1.7");
            }

            return ExitCode;
        }

        /// <summary>引数の最後（file:// の URL）から HTML の場所を取り出す。</summary>
        internal static string? HtmlPath(IReadOnlyList<string> arguments) =>
            arguments.Count == 0 ? null : new Uri(arguments[^1]).LocalPath;
    }

    private void WriteSource(string markdown) => File.WriteAllText(Path.Combine(_dir, "src", "00_a.md"), markdown);

    private int Run(IReadOnlyList<string> extra, IProcessRunner? runner = null) =>
        Dj1ManualCli.Run(
            [.. new[] { "--platform", "windows", "--source", Path.Combine(_dir, "src"), "--images", Path.Combine(_dir, "img"), "--version", "1.0.0" }, .. extra],
            _out,
            _err,
            runner ?? new FakeRunner(),
            HostOs.Linux,
            _ => null,
            Today);

    /// <summary>1×1 の PNG（幅・高さだけ正しい形）と部品の位置の json を置く。</summary>
    internal static void WriteShot(string dir, string name, IEnumerable<string> targets)
    {
        byte[] png = new byte[33];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
        sig.CopyTo(png, 0);
        png[16 + 3] = 1;
        png[20 + 3] = 1;
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), png);
        string items = string.Join(",", targets.Select(t => $"\"{t}\":{{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}"));
        File.WriteAllText(Path.Combine(dir, name + ".json"), $"{{\"width\":1,\"height\":1,\"targets\":{{{items}}}}}");
    }

    [Fact]
    public void T_M01_題名と表紙の名前を_DJ1_にする()
    {
        string html = $"<title>{ManualDocument.Title}（Windows 版）</title><p class=\"cover-title\">Music Software P1</p><p>Music Software P1 と一緒に</p>";
        string result = Dj1ManualCli.Rebrand(html);
        Assert.Contains("<title>DJ1 説明書（Windows 版）</title>", result, StringComparison.Ordinal);
        Assert.Contains("<p class=\"cover-title\">DJ1</p>", result, StringComparison.Ordinal);
        // 本文の「Music Software P1」は原稿のまま残す
        Assert.Contains("<p>Music Software P1 と一緒に</p>", result, StringComparison.Ordinal);
        Assert.DoesNotContain(ManualDocument.Title, result, StringComparison.Ordinal);
    }

    [Fact]
    public void T_M02_題名の無い_HTML_はそのまま_null_は例外()
    {
        Assert.Equal("<p>本文</p>", Dj1ManualCli.Rebrand("<p>本文</p>"));
        Assert.Throws<ArgumentNullException>(() => Dj1ManualCli.Rebrand(null!));
    }

    [Fact]
    public void T_M03_HTML_だけを作る()
    {
        WriteSource("# はじめに\n\n{{OS}} 版 {{版}}\n");
        string html = Path.Combine(_dir, "out", "manual.html");
        Assert.Equal(0, Run(["--html", html]));
        string text = File.ReadAllText(html);
        Assert.Contains("<title>DJ1 説明書", text, StringComparison.Ordinal);
        Assert.Contains("Windows 版 1.0.0", text, StringComparison.Ordinal);
        Assert.Contains("HTML を作りました", _out.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("PDF を作りました", _out.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, _err.ToString());
    }

    [Fact]
    public void T_M04_PDF_を作り_一時の_HTML_は消す()
    {
        WriteSource("# はじめに\n");
        var runner = new FakeRunner();
        string pdf = Path.Combine(_dir, "out", "UserManual.pdf");
        Assert.Equal(0, Run(["--pdf", pdf, "--chrome", Chrome], runner));
        Assert.True(File.Exists(pdf));
        Assert.True(runner.HtmlExistedWhileRunning);
        string temp = FakeRunner.HtmlPath(runner.Arguments)!;
        Assert.StartsWith("dj1-manual-", Path.GetFileName(temp), StringComparison.Ordinal);
        Assert.False(File.Exists(temp));
        Assert.Contains("PDF を作りました", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void T_M05_HTML_を指定して_PDF_も作ると_HTML_は残す()
    {
        WriteSource("# はじめに\n");
        var runner = new FakeRunner();
        string html = Path.Combine(_dir, "out", "manual.html");
        Assert.Equal(0, Run(["--html", html, "--pdf", Path.Combine(_dir, "out", "m.pdf"), "--chrome", Chrome], runner));
        Assert.True(File.Exists(html));
        Assert.Equal(Path.GetFullPath(html), FakeRunner.HtmlPath(runner.Arguments));
    }

    [Fact]
    public void T_M06_PDF_を作れなければ_1_で一時の_HTML_も消す()
    {
        WriteSource("# はじめに\n");
        var runner = new FakeRunner { ExitCode = 1, WritePdf = false };
        Assert.Equal(1, Run(["--pdf", Path.Combine(_dir, "out", "m.pdf"), "--chrome", Chrome], runner));
        Assert.False(File.Exists(FakeRunner.HtmlPath(runner.Arguments)!));
        Assert.Contains("エラー：PDF を作れませんでした", _err.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void T_M07_引数が足りなければ_1()
    {
        int code = Dj1ManualCli.Run(["--source", "x"], _out, _err, new FakeRunner(), HostOs.Linux, _ => null, Today);
        Assert.Equal(1, code);
        Assert.StartsWith("エラー：", _err.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void T_M08_原稿の誤りは_1()
    {
        WriteSource("# はじめに\n::: screen 01_メイン画面 見出し\n");
        WriteShot(Path.Combine(_dir, "img"), "01_メイン画面", []);
        Assert.Equal(1, Run(["--html", Path.Combine(_dir, "o.html")]));
        Assert.Contains("閉じられていません", _err.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void T_M09_写真に無い部品は警告して続ける()
    {
        WriteSource("# 画面\n::: screen 01_メイン画面 見出し\n1 TopBar 上部バー\n2 NoSuchPart 無い部品\n:::\n");
        WriteShot(Path.Combine(_dir, "img"), "01_メイン画面", ["TopBar"]);
        Assert.Equal(0, Run(["--html", Path.Combine(_dir, "o.html")]));
        string err = _err.ToString();
        Assert.Contains("警告：", err, StringComparison.Ordinal);
        Assert.Contains("NoSuchPart", err, StringComparison.Ordinal);
        Assert.DoesNotContain("TopBar", err, StringComparison.Ordinal);
    }

    [Fact]
    public void T_M10_出力先が_null_なら例外()
    {
        Assert.Throws<ArgumentNullException>(() => Dj1ManualCli.Run([], null!, _err, new FakeRunner(), HostOs.Linux, _ => null, Today));
        Assert.Throws<ArgumentNullException>(() => Dj1ManualCli.Run([], _out, null!, new FakeRunner(), HostOs.Linux, _ => null, Today));
    }

    /// <summary>本物の原稿（docs/説明書）が、Windows 版・Mac 版とも警告なしで HTML になるか（T-M11・M12）。</summary>
    [Theory]
    [InlineData("windows", "Windows", "MusicPlayerDJ1-win-Setup.exe", "MusicPlayerDJ1-osx-arm64-Setup.pkg", "Ctrl+R")]
    [InlineData("mac", "Mac", "MusicPlayerDJ1-osx-arm64-Setup.pkg", "MusicPlayerDJ1-win-Setup.exe", "⌘+R")]
    public void T_M11_本物の原稿が警告なしで作れる(string platform, string osName, string present, string absent, string recordKey)
    {
        string root = RepositoryRoot();
        string source = Path.Combine(root, "docs", "説明書");
        string img = Path.Combine(_dir, "img");
        foreach (var shot in ScreenTargets(source))
        {
            WriteShot(img, shot.Key, shot.Value);
        }

        string html = Path.Combine(_dir, platform + ".html");
        int code = Dj1ManualCli.Run(
            ["--platform", platform, "--source", source, "--images", img, "--version", "1.0.0", "--html", html],
            _out,
            _err,
            new FakeRunner(),
            HostOs.Linux,
            _ => null,
            Today);
        Assert.Equal(0, code);
        Assert.Equal(string.Empty, _err.ToString());
        string text = File.ReadAllText(html);
        Assert.Contains($"<title>DJ1 説明書（{osName} 版）", text, StringComparison.Ordinal);
        Assert.Contains(present, text, StringComparison.Ordinal);
        Assert.DoesNotContain(absent, text, StringComparison.Ordinal);
        Assert.Contains(recordKey, text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
        Assert.DoesNotContain(":::", text, StringComparison.Ordinal);
    }

    /// <summary>原稿の写真の名前ごとの、番号の行の目印。</summary>
    private static Dictionary<string, List<string>> ScreenTargets(string folder)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(folder, "*.md").Where(f => Path.GetFileName(f) != "README.md"))
        {
            List<string>? current = null;
            foreach (string raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.StartsWith("::: screen ", StringComparison.Ordinal))
                {
                    string name = line["::: screen ".Length..].Trim().Split(' ')[0];
                    current = result.TryGetValue(name, out var list) ? list : result[name] = [];
                }
                else if (line == ":::")
                {
                    current = null;
                }
                else if (current is not null && Regex.Match(line, @"^\d+\s+(\S+)\s") is { Success: true } m)
                {
                    current.Add(m.Groups[1].Value);
                }
            }
        }

        return result;
    }

    private static string RepositoryRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Dj1.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Dj1.slnx が見つかりません");
    }
}
