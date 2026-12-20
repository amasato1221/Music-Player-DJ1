using Dj1.Core.Settings;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace Dj1.Core.Tests;

/// <summary>設定の決まりと読み書き（テスト仕様書 T-C05〜C16）。</summary>
public class SettingsTests
{
    [Fact]
    public void 初期値は設計書9章どおり()
    {
        var s = new Dj1Settings();
        Assert.Null(s.Audio.MasterDeviceId);
        Assert.Null(s.Audio.CueDeviceId);
        Assert.Equal(10, s.Audio.BufferMs);
        Assert.Equal(AudioOutputMode.Shared, s.Audio.OutputMode);
        Assert.Equal(DeckCount.Two, s.Deck.Count);
        Assert.Equal(10, s.Deck.TempoRange);
        Assert.True(s.Deck.KeyLockDefault);
        Assert.True(s.Deck.Quantize);
        Assert.Equal(ScreenLayout.Standard, s.Display.Layout);
        Assert.Equal(KeyNotation.Name, s.Display.KeyNotation);
        Assert.Equal(UpdateChannel.Stable, s.General.UpdateChannel);
        Assert.True(s.General.AutoCheckUpdates);
        Assert.Null(s.General.SendCrashReports);
        Assert.Equal(0, s.General.AcceptedNoticeVersion);
    }

    [Fact]
    public void nullなら初期値を返す()
    {
        var s = SettingsRules.Normalize(null);
        Assert.Equal(10, s.Audio.BufferMs);
    }

    [Fact]
    public void 節がnullなら初期値で埋める()
    {
        var s = SettingsRules.Normalize(new Dj1Settings { Audio = null!, Deck = null!, Display = null!, Library = null!, General = null! });
        Assert.NotNull(s.Library);
        Assert.Empty(s.Library.Folders);
        Assert.Empty(s.Library.P1Folders);
        Assert.NotNull(s.Audio);
        Assert.NotNull(s.Deck);
        Assert.NotNull(s.Display);
        Assert.NotNull(s.General);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(50, 50)]
    [InlineData(500, 50)]
    public void バッファは5から50に収める(int value, int expected)
    {
        var s = SettingsRules.Normalize(new Dj1Settings { Audio = new AudioSettings { BufferMs = value } });
        Assert.Equal(expected, s.Audio.BufferMs);
    }

    [Fact]
    public void 範囲外の列挙値は初期値に戻す()
    {
        var s = SettingsRules.Normalize(new Dj1Settings
        {
            Audio = new AudioSettings { OutputMode = (AudioOutputMode)99 },
            Deck = new DeckSettings { Count = (DeckCount)3, TempoRange = 12 },
            Display = new DisplaySettings { Layout = (ScreenLayout)9, KeyNotation = (KeyNotation)9 },
            General = new GeneralSettings { UpdateChannel = (UpdateChannel)7, AcceptedNoticeVersion = -3 },
        });
        Assert.Equal(UpdateChannel.Stable, s.General.UpdateChannel);
        Assert.Equal(0, s.General.AcceptedNoticeVersion);
        Assert.Equal(AudioOutputMode.Shared, s.Audio.OutputMode);
        Assert.Equal(DeckCount.Two, s.Deck.Count);
        Assert.Equal(10, s.Deck.TempoRange);
        Assert.Equal(ScreenLayout.Standard, s.Display.Layout);
        Assert.Equal(KeyNotation.Name, s.Display.KeyNotation);
    }

    [Fact]
    public void 正しい値はそのまま残す()
    {
        var s = SettingsRules.Normalize(new Dj1Settings
        {
            Audio = new AudioSettings { MasterDeviceId = "a", CueDeviceId = "b", BufferMs = 20, OutputMode = AudioOutputMode.Exclusive },
            Deck = new DeckSettings { Count = DeckCount.Four, TempoRange = 50 },
            Display = new DisplaySettings { Layout = ScreenLayout.Library, KeyNotation = KeyNotation.Circle },
            General = new GeneralSettings { UpdateChannel = UpdateChannel.Developer, AutoCheckUpdates = false, SendCrashReports = false, AcceptedNoticeVersion = 2 },
        });
        Assert.Equal(UpdateChannel.Developer, s.General.UpdateChannel);
        Assert.False(s.General.AutoCheckUpdates);
        Assert.False(s.General.SendCrashReports);
        Assert.Equal(2, s.General.AcceptedNoticeVersion);
        Assert.Equal("a", s.Audio.MasterDeviceId);
        Assert.Equal("b", s.Audio.CueDeviceId);
        Assert.Equal(AudioOutputMode.Exclusive, s.Audio.OutputMode);
        Assert.Equal(DeckCount.Four, s.Deck.Count);
        Assert.Equal(50, s.Deck.TempoRange);
        Assert.Equal(ScreenLayout.Library, s.Display.Layout);
        Assert.Equal(KeyNotation.Circle, s.Display.KeyNotation);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    [InlineData("x", "x")]
    public void 装置IDの空文字はnullにする(string? id, string? expected)
    {
        var s = SettingsRules.Normalize(new Dj1Settings { Audio = new AudioSettings { MasterDeviceId = id, CueDeviceId = id } });
        Assert.Equal(expected, s.Audio.MasterDeviceId);
        Assert.Equal(expected, s.Audio.CueDeviceId);
    }

    [Fact]
    public void 保存して読み直すと同じ値になる()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dj1-test-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "settings.json");
        try
        {
            var service = new Dj1SettingsService(new JsonSettingsStore(file));
            var s = new Dj1Settings();
            s.Audio.CueDeviceId = "usb";
            s.Deck.Count = DeckCount.Four;
            s.Display.Layout = ScreenLayout.Waveform;
            s.Library.Folders = ["/music/a", "/music/b"];
            s.Library.P1Folders = ["/p1/out"];
            s.General.UpdateChannel = UpdateChannel.Developer;
            s.General.SendCrashReports = true;
            s.General.AcceptedNoticeVersion = 1;
            service.Save(s);

            var loaded = new Dj1SettingsService(new JsonSettingsStore(file)).Load();
            Assert.Equal("usb", loaded.Audio.CueDeviceId);
            Assert.Equal(DeckCount.Four, loaded.Deck.Count);
            Assert.Equal(ScreenLayout.Waveform, loaded.Display.Layout);
            Assert.Equal(["/music/a", "/music/b"], loaded.Library.Folders);
            Assert.Equal(["/p1/out"], loaded.Library.P1Folders);
            Assert.Equal(UpdateChannel.Developer, loaded.General.UpdateChannel);
            Assert.True(loaded.General.SendCrashReports);
            Assert.Equal(1, loaded.General.AcceptedNoticeVersion);
            Assert.Contains("\"general\"", File.ReadAllText(file));
            Assert.True(File.Exists(file));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    // 判定: 空でない && まだ入っていない（大文字・小文字は区別しない）
    [Fact]
    public void ライブラリのフォルダは空欄と重複を除き前後の空白を取る()
    {
        Assert.Equal(["/a", "/B"], SettingsRules.NormalizeFolders([" /a ", "", null, "  ", "/B", "/A", "/b"]));
        Assert.Empty(SettingsRules.NormalizeFolders(null));
        var s = SettingsRules.Normalize(new Dj1Settings { Library = new LibrarySettings { Folders = null!, P1Folders = [" /p ", "/P"] } });
        Assert.Empty(s.Library.Folders);
        Assert.Equal(["/p"], s.Library.P1Folders);
    }

    [Fact]
    public void 設定ファイルがnullなら例外() => Assert.Throws<ArgumentNullException>(() => new Dj1SettingsService(null!));
}
