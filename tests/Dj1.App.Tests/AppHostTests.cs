using Dj1.App.Hosting;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using Dj1.ViewModels;

namespace Dj1.App.Tests;

/// <summary>アプリの組み立て（テスト仕様書 T-A07〜A16）。</summary>
public class AppHostTests
{
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();
    private readonly ListLogger _log = new();
    private readonly FixedTime _time = new(DateTimeOffset.UnixEpoch);
    private Func<SettingsViewModel, Task<bool>> _show = _ => Task.FromResult(false);

    private AppHost Create() => new(_master, _cue, _store, _log, _time, vm => _show(vm));

    [Fact]
    public void 起動すると設定を読み出力を開き状態を出す()
    {
        _store.Sections[Dj1SettingsService.AudioSection] = new AudioSettings { CueDeviceId = "usb" };
        _store.Sections[Dj1SettingsService.DeckSection] = new DeckSettings { Count = DeckCount.Four };
        using var host = Create();
        var main = host.Start();
        Assert.Same(main, host.Main);
        Assert.True(main.IsFourDecks);
        Assert.Single(_master.Starts);
        Assert.Single(_cue.Starts);
        Assert.Equal("出力: スピーカー ／ 試聴: USB オーディオ", main.OutputText);
        Assert.Contains("INFO 起動しました", _log.Lines);
    }

    [Fact]
    public void 出力を開けなくても起動し状態に出す()
    {
        _master.StartError = new InvalidOperationException("装置なし");
        using var host = Create();
        var main = host.Start();
        Assert.Equal($"出力: {AppHost.OutputFailedText} ／ 試聴: なし", main.OutputText);
        Assert.Contains("ERROR 出力を開けませんでした", _log.Lines);
    }

    [Fact]
    public void 画面の切替は設定ファイルに保存する()
    {
        using var host = Create();
        var main = host.Start();
        main.SetFourDecksCommand.Execute(null);
        Assert.Equal(DeckCount.Four, ((DeckSettings)_store.Sections[Dj1SettingsService.DeckSection]).Count);
        Assert.Equal(1, _store.FlushCount);
    }

    [Fact]
    public async Task 設定を保存すると出力を開き直し保存する()
    {
        using var host = Create();
        host.Start();
        _show = vm =>
        {
            vm.SelectedCue = vm.CueChoices[2];
            return Task.FromResult(true);
        };
        Assert.True(await host.OpenSettingsAsync());
        Assert.Equal("usb", ((AudioSettings)_store.Sections[Dj1SettingsService.AudioSection]).CueDeviceId);
        Assert.Equal(2, _master.Starts.Count);
        Assert.Single(_cue.Starts);
        Assert.Equal("出力: スピーカー ／ 試聴: USB オーディオ", host.Main!.OutputText);
    }

    [Fact]
    public async Task テスト音を鳴らしてキャンセルすると元の出力に戻す()
    {
        using var host = Create();
        host.Start();
        _show = vm =>
        {
            vm.SelectedCue = vm.CueChoices[2];
            vm.TestCueCommand.Execute(null);
            return Task.FromResult(false);
        };
        Assert.False(await host.OpenSettingsAsync());
        Assert.Equal(1, host.Engine.ActiveInputCount(OutputTarget.Cue));
        Assert.Equal(3, _master.Starts.Count);
        Assert.False(host.Output.CueRoute.Enabled);
        Assert.False(_store.Sections.ContainsKey(Dj1SettingsService.AudioSection));
    }

    [Fact]
    public async Task 何もせずキャンセルすると開き直さない()
    {
        using var host = Create();
        host.Start();
        Assert.False(await host.OpenSettingsAsync());
        Assert.Single(_master.Starts);
    }

    [Fact]
    public void メイン画面の設定ボタンで設定画面を出す()
    {
        using var host = Create();
        var main = host.Start();
        int shown = 0;
        _show = _ =>
        {
            shown++;
            return Task.FromResult(false);
        };
        main.OpenSettingsCommand.Execute(null);
        Assert.Equal(1, shown);
    }

    [Fact]
    public async Task 装置の一覧が取れなくても設定画面を出す()
    {
        _master.DevicesError = new InvalidOperationException();
        using var host = Create();
        host.Start();
        SettingsViewModel? shownVm = null;
        _show = vm =>
        {
            shownVm = vm;
            return Task.FromResult(false);
        };
        await host.OpenSettingsAsync();
        Assert.Single(shownVm!.MasterChoices);
        Assert.Contains("ERROR 出力装置の一覧を取れませんでした", _log.Lines);
    }

    [Fact]
    public void 閉じると装置を閉じる()
    {
        var host = Create();
        host.Start();
        host.Dispose();
        Assert.True(_master.Disposed);
        Assert.True(_cue.Disposed);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new AppHost(_master, _cue, null!, _log, _time, _show));
        Assert.Throws<ArgumentNullException>(() => new AppHost(_master, _cue, _store, null!, _time, _show));
        Assert.Throws<ArgumentNullException>(() => new AppHost(_master, _cue, _store, _log, null!, _show));
        Assert.Throws<ArgumentNullException>(() => new AppHost(_master, _cue, _store, _log, _time, null!));
    }
}

/// <summary>組み立てとミキサー（ミキサー テスト仕様書 T-MA09〜MA10）。</summary>
public class AppHostMixerTests
{
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();

    private AppHost Create() => new(_master, _cue, _store, new ListLogger(), new FixedTime(DateTimeOffset.UnixEpoch), _ => Task.FromResult(false));

    [Fact]
    public void メイン画面のミキサーはエンジンのミキサーを動かす()
    {
        using var host = Create();
        var main = host.Start();
        main.Mixer.Channel1.Volume = 0.25;
        Assert.Equal(0.25f, host.Engine.Mixer.Channels[0].Volume);
    }

    [Theory]
    [InlineData(10, 60)]
    [InlineData(15, 60)]
    [InlineData(20, 80)]
    [InlineData(50, 200)]
    public void 試聴の遅れの上限は出力のバッファの4回分で最低60ミリ秒(int bufferMs, int expected)
    {
        _store.Sections[Dj1SettingsService.AudioSection] = new AudioSettings { BufferMs = bufferMs };
        using var host = Create();
        host.Start();
        Assert.Equal(expected, host.Engine.Mixer.CueLatencyMs);
    }
}
