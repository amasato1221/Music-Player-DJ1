using System.ComponentModel;
using Dj1.Core.Help;
using MusicSoftware.Core.Help;

namespace Dj1.Core.Tests;

/// <summary>説明書（PDF）を開く（説明書 テスト仕様書 T-M31〜M35）。</summary>
public class Dj1UserManualTests
{
    private readonly List<(string Title, string Message)> _messages = [];
    private readonly List<string> _opened = [];

    private UserManualOpenResult Open(bool exists, Action<string>? open = null) =>
        Dj1UserManual.Open("/app", _ => exists, open ?? _opened.Add, (t, m) => _messages.Add((t, m)));

    [Fact]
    public void T_M31_アプリのフォルダの_Manual_UserManual_pdf()
    {
        Assert.Equal(Path.Combine("/app", "Manual", "UserManual.pdf"), Dj1UserManual.PathIn("/app"));
    }

    [Fact]
    public void T_M32_あれば開いて案内は出さない()
    {
        Assert.Equal(UserManualOpenResult.Opened, Open(exists: true));
        Assert.Equal([Path.Combine("/app", "Manual", "UserManual.pdf")], _opened);
        Assert.Empty(_messages);
    }

    [Fact]
    public void T_M33_なければ_DJ1_のリリースのページを案内する()
    {
        Assert.Equal(UserManualOpenResult.NotFound, Open(exists: false));
        Assert.Empty(_opened);
        (string title, string message) = Assert.Single(_messages);
        Assert.Equal("説明書", title);
        Assert.Contains("https://github.com/amasato1221/Music-Player-DJ1/releases/latest", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Music-Software-P1", message, StringComparison.Ordinal);
    }

    public static TheoryData<Exception> OpenErrors() =>
    [
        new Win32Exception(2),
        new InvalidOperationException(),
        new IOException(),
        new PlatformNotSupportedException(),
    ];

    [Theory]
    [MemberData(nameof(OpenErrors))]
    public void T_M34_開けなければ場所を添えて案内する(Exception error)
    {
        Assert.Equal(UserManualOpenResult.Failed, Open(exists: true, _ => throw error));
        (_, string message) = Assert.Single(_messages);
        Assert.Contains("開けませんでした", message, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("/app", "Manual", "UserManual.pdf"), message, StringComparison.Ordinal);
    }

    [Fact]
    public void T_M35_ほかの例外はそのまま_引数が_null_なら例外()
    {
        Assert.Throws<UnauthorizedAccessException>(() => Open(exists: true, _ => throw new UnauthorizedAccessException()));
        Assert.Empty(_messages);
        Assert.Throws<ArgumentNullException>(() => Dj1UserManual.Open("/app", null!, _ => { }, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => Dj1UserManual.Open("/app", _ => true, null!, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => Dj1UserManual.Open("/app", _ => true, _ => { }, null!));
    }
}
