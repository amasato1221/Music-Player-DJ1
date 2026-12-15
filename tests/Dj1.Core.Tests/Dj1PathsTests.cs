using Dj1.Core.Platform;
using MusicSoftware.Core.Platform;

namespace Dj1.Core.Tests;

/// <summary>保存場所（テスト仕様書 T-C01〜C04）。</summary>
public class Dj1PathsTests
{
    private static string Folder(Environment.SpecialFolder f) => f switch
    {
        Environment.SpecialFolder.ApplicationData => "/roaming",
        Environment.SpecialFolder.LocalApplicationData => "/local",
        Environment.SpecialFolder.MyMusic => "/music",
        Environment.SpecialFolder.UserProfile => "/home/u",
        _ => "/other",
    };

    [Theory]
    [InlineData(OsKind.Windows)]
    [InlineData(OsKind.Other)]
    public void Windowsとそれ以外はAppDataとミュージックに置く(OsKind os)
    {
        var p = Dj1Paths.Create(os, Folder);
        Assert.Equal(Path.Combine("/roaming", "Music-Player-DJ1"), p.RoamingData);
        Assert.Equal(Path.Combine("/local", "Music-Player-DJ1"), p.LocalData);
        Assert.Equal(Path.Combine("/local", "Music-Player-DJ1", "logs"), p.Logs);
        Assert.Equal(Path.Combine("/music", "DJ1 録音"), p.Recordings);
        Assert.Equal(Path.Combine("/roaming", "Music-Player-DJ1", "settings.json"), p.SettingsFile);
        Assert.Equal(Path.Combine("/local", "Music-Player-DJ1", "analysis"), p.Analysis);
        Assert.Equal(Path.Combine("/local", "Music-Player-DJ1", "stems"), p.Stems);
        Assert.Equal(Path.Combine("/local", "Music-Player-DJ1", "library"), p.Library);
    }

    [Fact]
    public void MacはApplicationSupportとLogsとMusicに置く()
    {
        var p = Dj1Paths.Create(OsKind.MacOS, Folder);
        string support = Path.Combine("/home/u", "Library", "Application Support", "Music-Player-DJ1");
        Assert.Equal(support, p.RoamingData);
        Assert.Equal(support, p.LocalData);
        Assert.Equal(Path.Combine("/home/u", "Library", "Logs", "Music-Player-DJ1"), p.Logs);
        Assert.Equal(Path.Combine("/home/u", "Music", "DJ1 録音"), p.Recordings);
    }

    [Fact]
    public void 関数がnullなら例外() => Assert.Throws<ArgumentNullException>(() => Dj1Paths.Create(OsKind.Windows, null!));

    [Fact]
    public void 今のOSの保存場所はP1と別のフォルダ()
    {
        Assert.Contains("Music-Player-DJ1", Dj1Paths.Current.RoamingData, StringComparison.Ordinal);
        Assert.DoesNotContain("MusicSoftwareP1", Dj1Paths.Current.RoamingData, StringComparison.Ordinal);
    }
}
