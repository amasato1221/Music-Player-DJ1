using Dj1.Library.Tests;
using Dj1.P1Link.Locating;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Platform;

namespace Dj1.P1Link.Tests;

/// <summary>P1 の場所を探す（P1連携_テスト仕様書 3.3、T-P01〜P06）。</summary>
public sealed class P1LocatorTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly AppPaths _paths;

    public P1LocatorTests()
    {
        _paths = AppPaths.Create(OsKind.Windows, f => Path.Combine(_dir.Path, f.ToString()));
    }

    public void Dispose() => _dir.Dispose();

    private void WriteSettings(string json)
    {
        Directory.CreateDirectory(_paths.RoamingData);
        File.WriteAllText(Path.Combine(_paths.RoamingData, "settings.json"), json);
    }

    [Fact]
    public void T_P01_設定ファイルが無ければP1なしで既定のフォルダ()
    {
        var env = new P1Locator(_paths).Locate();
        Assert.False(env.IsInstalled);
        Assert.Equal(Path.Combine(_paths.RoamingData, "settings.json"), env.SettingsFile);
        Assert.Equal(Path.Combine(_paths.LocalData, "models"), env.ModelFolder);
        Assert.Equal(Path.Combine(_paths.Music, "パート分離"), env.StemSaveFolder);
    }

    [Fact]
    public void T_P02_設定に保存先があればその場所()
    {
        WriteSettings("""{ "player.stems": { "saveFolder": "  D:\\stems  " } }""");
        var env = new P1Locator(_paths).Locate();
        Assert.True(env.IsInstalled);
        Assert.Equal("D:\\stems", env.StemSaveFolder);
    }

    [Theory]
    [InlineData("""{ "player.stems": { "saveFolder": "   " } }""")]
    [InlineData("""{ "player.stems": { "saveFolder": null } }""")]
    [InlineData("""{ "other": 1 }""")]
    public void T_P03_保存先が空か区画が無ければ既定のフォルダ(string json)
    {
        WriteSettings(json);
        var env = new P1Locator(_paths).Locate();
        Assert.True(env.IsInstalled);
        Assert.Equal(Path.Combine(_paths.Music, "パート分離"), env.StemSaveFolder);
    }

    [Fact]
    public void T_P04_P1がモデルを取得済みならP1のフォルダ_無ければDJ1のフォルダ()
    {
        var locator = new P1Locator(_paths);
        var env = locator.Locate();
        Assert.Equal("dj1models", locator.ChooseModelFolder(env, "dj1models"));
        Directory.CreateDirectory(env.ModelFolder);
        File.WriteAllText(Path.Combine(env.ModelFolder, StemModelInfo.FileName), "m");
        Assert.Equal(env.ModelFolder, locator.ChooseModelFolder(env, "dj1models"));
    }

    [Fact]
    public void T_P05_ファイルの有無を差し替えられる()
    {
        var locator = new P1Locator(_paths, _ => true);
        var env = locator.Locate();
        Assert.True(env.IsInstalled);   // ファイルは無いが「ある」とした（読めない設定は既定値）
        Assert.Equal(Path.Combine(_paths.Music, "パート分離"), env.StemSaveFolder);
        Assert.Equal(env.ModelFolder, locator.ChooseModelFolder(env, "x"));
    }

    [Fact]
    public void T_P06_引数の誤りは例外()
    {
        var locator = new P1Locator(_paths);
        Assert.Throws<ArgumentNullException>(() => new P1Locator(null!));
        Assert.Throws<ArgumentNullException>(() => locator.ChooseModelFolder(null!, "x"));
        Assert.ThrowsAny<ArgumentException>(() => locator.ChooseModelFolder(locator.Locate(), " "));
    }
}
