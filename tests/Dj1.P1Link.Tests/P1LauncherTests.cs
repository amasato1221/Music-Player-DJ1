using Dj1.P1Link.Locating;

namespace Dj1.P1Link.Tests;

/// <summary>P1 を起動してファイルを渡す（録音 テスト仕様書 3.8、T-R111〜R116）。</summary>
public class P1LauncherTests
{
    [Fact]
    public void T_R111_引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new P1Launcher(true, null!, "/h", (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => new P1Launcher(true, "/l", null!, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => new P1Launcher(true, "/l", "/h", null!));
        Assert.ThrowsAny<ArgumentException>(() => new P1Launcher(true, "/l", "/h", (_, _) => { }, _ => true).Open(" ", P1OpenTarget.Player));
    }

    [Fact]
    public void T_R112_WindowsはVelopackのインストール先を探す()
    {
        var launcher = new P1Launcher(true, "L", "H", (_, _) => { }, _ => false);
        Assert.Equal([Path.Combine("L", "MusicSoftwareP1", "current", "MusicSoftware.exe")], launcher.Candidates);
        Assert.Null(launcher.FindExecutable());
    }

    [Fact]
    public void T_R113_Macは全体と自分用のアプリケーションの順に探す()
    {
        string all = Path.Combine("/Applications", "Music Software P1.app", "Contents", "MacOS", "MusicSoftware.App.Avalonia");
        string mine = Path.Combine("H", "Applications", "Music Software P1.app", "Contents", "MacOS", "MusicSoftware.App.Avalonia");
        var found = new HashSet<string> { mine };
        var launcher = new P1Launcher(false, "L", "H", (_, _) => { }, found.Contains);
        Assert.Equal([all, mine], launcher.Candidates);
        Assert.Equal(mine, launcher.FindExecutable());
        found.Add(all);
        Assert.Equal(all, launcher.FindExecutable());
    }

    [Fact]
    public void T_R114_引数はプレイヤーならファイルだけ_録音エフェクトはモードの指定の後にファイル()
    {
        Assert.Equal(["a.m3u8"], P1Launcher.Arguments("a.m3u8", P1OpenTarget.Player));
        Assert.Equal(["--mode", "recorder", "a.wav"], P1Launcher.Arguments("a.wav", P1OpenTarget.Recorder));
    }

    [Fact]
    public void T_R115_見つかれば起動して引数を渡す_見つからなければ起動しない()
    {
        var started = new List<(string Exe, IReadOnlyList<string> Args)>();
        bool exists = true;
        var launcher = new P1Launcher(true, "L", "H", (exe, args) => started.Add((exe, args)), _ => exists);
        Assert.True(launcher.Open("x.wav", P1OpenTarget.Recorder));
        Assert.Single(started);
        Assert.Equal(launcher.Candidates[0], started[0].Exe);
        exists = false;
        Assert.False(launcher.Open("x.wav", P1OpenTarget.Recorder));
        Assert.Single(started);
    }

    [Fact]
    public void T_R117_Macはopenでアプリを開き_録音エフェクトはargsの後にモードを渡す()
    {
        var started = new List<(string Exe, IReadOnlyList<string> Args)>();
        var launcher = new P1Launcher(false, "L", "H", (exe, args) => started.Add((exe, args)), _ => true);
        string bundle = Path.Combine("/Applications", "Music Software P1.app");
        Assert.True(launcher.Open("/r/mix.wav", P1OpenTarget.Recorder));
        Assert.True(launcher.Open("/r/list.m3u8", P1OpenTarget.Player));
        Assert.Equal(P1Launcher.MacOpenCommand, started[0].Exe);
        Assert.Equal(["-a", bundle, "/r/mix.wav", "--args", "--mode", "recorder"], started[0].Args);
        Assert.Equal(["-a", bundle, "/r/list.m3u8"], started[1].Args);
    }

    [Fact]
    public void T_R116_ファイルがあるかの既定はFile_Exists()
    {
        var launcher = new P1Launcher(true, Path.Combine(Path.GetTempPath(), "dj1-none-" + Guid.NewGuid().ToString("N")), "H", (_, _) => { });
        Assert.Null(launcher.FindExecutable());
    }
}
