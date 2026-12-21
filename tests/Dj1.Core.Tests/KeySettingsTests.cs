using Dj1.Core.Settings;
using MusicSoftware.Core.Settings;

namespace Dj1.Core.Tests;

/// <summary>キー割り当ての設定 "keys" 節（キー割り当て テスト仕様書 T-K01〜K04）。</summary>
public class KeySettingsTests
{
    [Fact]
    public void T_K01_初期値は空で節がnullなら空で埋める()
    {
        Assert.Empty(new Dj1Settings().Keys.Bindings);
        var s = SettingsRules.Normalize(new Dj1Settings { Keys = null! });
        Assert.NotNull(s.Keys);
        Assert.Empty(s.Keys.Bindings);
        var s2 = SettingsRules.Normalize(new Dj1Settings { Keys = new KeySettings { Bindings = null! } });
        Assert.Empty(s2.Keys.Bindings);
    }

    // 判定: コマンド ID が空欄でない（真・偽）× 値が null か（真・偽）
    [Fact]
    public void T_K02_空欄のIDは除き値のnullはなしにする()
    {
        var input = new Dictionary<string, string>
        {
            ["Deck1.PlayPause"] = "Space",
            ["Deck2.PlayPause"] = null!,
            [" "] = "A",
            [string.Empty] = "B",
            ["Edit.Undo"] = string.Empty,
        };
        Dictionary<string, string> result = SettingsRules.NormalizeBindings(input);
        Assert.Equal(3, result.Count);
        Assert.Equal("Space", result["Deck1.PlayPause"]);
        Assert.Equal(string.Empty, result["Deck2.PlayPause"]);
        Assert.Equal(string.Empty, result["Edit.Undo"]);
        Assert.Empty(SettingsRules.NormalizeBindings(null));
    }

    [Fact]
    public void T_K03_IDの大文字小文字は区別する()
    {
        var result = SettingsRules.NormalizeBindings(new Dictionary<string, string> { ["a"] = "A", ["A"] = "B" });
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void T_K04_keys節に保存して読み直せる()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dj1-test-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "settings.json");
        try
        {
            var s = new Dj1Settings();
            s.Keys.Bindings["Deck1.PlayPause"] = "Space";
            s.Keys.Bindings["Future.Command"] = "Ctrl+Q";
            new Dj1SettingsService(new JsonSettingsStore(file)).Save(s);

            var loaded = new Dj1SettingsService(new JsonSettingsStore(file)).Load();
            Assert.Equal("Space", loaded.Keys.Bindings["Deck1.PlayPause"]);
            Assert.Equal("Ctrl+Q", loaded.Keys.Bindings["Future.Command"]);
            Assert.Contains("\"keys\"", File.ReadAllText(file));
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
