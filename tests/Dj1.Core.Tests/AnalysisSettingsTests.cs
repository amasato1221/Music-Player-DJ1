using Dj1.Core.Settings;

namespace Dj1.Core.Tests;

/// <summary>解析の設定（"analysis" 節）の初期値と決まり（テスト仕様書 解析 T-A58〜A60）。</summary>
public class AnalysisSettingsTests
{
    [Fact]
    public void T_A58_初期値は設計書9章どおり()
    {
        var a = new Dj1Settings().Analysis;
        Assert.Equal(70, a.BpmMin);
        Assert.Equal(180, a.BpmMax);
        Assert.True(a.WhilePlaying);
    }

    [Fact]
    public void T_A59_節がnullなら初期値で作る()
    {
        var s = new Dj1Settings { Analysis = null! };
        Assert.Equal(70, SettingsRules.Normalize(s).Analysis.BpmMin);
    }

    [Theory]
    // 下限が範囲外 / 上限が範囲外 / 差が狭すぎる / すべて正しい（境界値）
    [InlineData(39, 180, 70, 180)]
    [InlineData(40, 251, 70, 180)]
    [InlineData(100, 119, 70, 180)]
    [InlineData(40, 250, 40, 250)]
    [InlineData(100, 120, 100, 120)]
    [InlineData(78, 155, 78, 155)]
    public void T_A60_BPMの範囲が正しくなければ両方を初期値に戻す(int min, int max, int expectedMin, int expectedMax)
    {
        var s = new Dj1Settings();
        s.Analysis.BpmMin = min;
        s.Analysis.BpmMax = max;
        s.Analysis.WhilePlaying = false;
        SettingsRules.Normalize(s);
        Assert.Equal(expectedMin, s.Analysis.BpmMin);
        Assert.Equal(expectedMax, s.Analysis.BpmMax);
        Assert.False(s.Analysis.WhilePlaying);
    }

    [Fact]
    public void T_A79_解析の節を保存して読み直せる()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dj1-an-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "settings.json");
        try
        {
            var s = new Dj1Settings();
            s.Analysis.BpmMin = 88;
            s.Analysis.BpmMax = 175;
            s.Analysis.WhilePlaying = false;
            new Dj1SettingsService(new MusicSoftware.Core.Settings.JsonSettingsStore(file)).Save(s);

            var loaded = new Dj1SettingsService(new MusicSoftware.Core.Settings.JsonSettingsStore(file)).Load();
            Assert.Equal((88, 175, false), (loaded.Analysis.BpmMin, loaded.Analysis.BpmMax, loaded.Analysis.WhilePlaying));
            Assert.Contains("\"" + Dj1SettingsService.AnalysisSection + "\"", File.ReadAllText(file));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
