using Dj1.App.Hosting;
using Dj1.Core.Diagnostics;
using Dj1.Core.Help;
using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Update;

namespace Dj1.App.Tests;

/// <summary>アプリの組み立て（テスト仕様書 T-A07〜A16、T-A30〜A52）。</summary>
public class AppHostTests
{
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();
    private readonly ListLogger _log = new();
    private readonly FixedTime _time = new(DateTimeOffset.UnixEpoch);
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeUpdateClient _updates = new();
    private readonly ListProblemReporter _problems = new();
    private readonly List<Action> _posted = [];
    private IReadOnlyList<RunMarker> _exits = [];
    private int _shutdowns;
    private bool _postNow = true;

    private Dj1.Engine.Decks.ITrackDecoder? _decoder;

    private AppHost Create() => new(new AppHostOptions
    {
        MasterDevice = _master,
        CueDevice = _cue,
        TrackDecoder = _decoder,
        Settings = _store,
        Logger = _log,
        Time = _time,
        Dialogs = _dialogs,
        CreateUpdateClient = channel =>
        {
            _updates.Channel = channel;
            return _updates;
        },
        RequestShutdown = () => _shutdowns++,
        Problems = _problems,
        PreviousAbnormalExits = _exits,
        ReadLog = _ => "2026-12-15 10:00:00.000 INFO 【DJ1】起動しました",
        StartedLocal = new DateTime(2026, 12, 15, 11, 0, 0),
        AppVersion = "0.1.0",
        LogFolder = "/logs",
        Post = action =>
        {
            if (_postNow)
            {
                action();
            }
            else
            {
                _posted.Add(action);
            }
        },
        RunInBackground = action =>
        {
            action();
            return Task.CompletedTask;
        },
    });

    /// <summary>利用上の注意に同意済み・送信に回答済みの設定にする。</summary>
    private void AlreadyAnswered(bool send = true) =>
        _store.Sections[Dj1SettingsService.GeneralSection] = new GeneralSettings { AcceptedNoticeVersion = Dj1Notices.Version, SendCrashReports = send };

    private GeneralSettings SavedGeneral => (GeneralSettings)_store.Sections[Dj1SettingsService.GeneralSection];

    [Fact]
    public void 起動すると設定を読み出力を開き状態を出す()
    {
        _store.Sections[Dj1SettingsService.AudioSection] = new AudioSettings { CueDeviceId = "usb" };
        _store.Sections[Dj1SettingsService.DeckSection] = new DeckSettings { Count = DeckCount.Four };
        using var host = Create();
        var main = host.Start();
        Assert.Same(main, host.Main);
        Assert.Equal(DeckCount.Four, host.Settings.Deck.Count);
        Assert.True(main.IsFourDecks);
        Assert.Single(_master.Starts);
        Assert.Single(_cue.Starts);
        Assert.Equal("出力: スピーカー ／ 試聴: USB オーディオ", main.OutputText);
        Assert.Equal("DJ1", main.WindowTitle);
        Assert.Contains("INFO 起動しました（版 0.1.0）", _log.Lines);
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
        _dialogs.Settings = vm =>
        {
            vm.SelectedCue = vm.CueChoices[2];
            return Task.FromResult(true);
        };
        Assert.True(await host.OpenSettingsAsync());
        Assert.Equal("usb", ((AudioSettings)_store.Sections[Dj1SettingsService.AudioSection]).CueDeviceId);
        Assert.Equal(2, _master.Starts.Count);
        Assert.Single(_cue.Starts);
        Assert.Equal("出力: スピーカー ／ 試聴: USB オーディオ", host.Main!.OutputText);
        Assert.Empty(_updates.CheckedChannels);   // 系統を変えていないので確かめ直さない
    }

    [Fact]
    public async Task テスト音を鳴らしてキャンセルすると元の出力に戻す()
    {
        using var host = Create();
        host.Start();
        _dialogs.Settings = vm =>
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
        main.OpenSettingsCommand.Execute(null);
        Assert.Equal(["settings"], _dialogs.Shown);
    }

    [Fact]
    public async Task 装置の一覧が取れなくても設定画面を出す()
    {
        _master.DevicesError = new InvalidOperationException();
        using var host = Create();
        host.Start();
        SettingsViewModel? shownVm = null;
        _dialogs.Settings = vm =>
        {
            shownVm = vm;
            return Task.FromResult(false);
        };
        await host.OpenSettingsAsync();
        Assert.Single(shownVm!.MasterChoices);
        Assert.Contains("ERROR 出力装置の一覧を取れませんでした", _log.Lines);
    }

    [Fact]
    public async Task 更新の系統を変えて保存すると全体の設定を保存し確かめ直す()
    {
        AlreadyAnswered();
        using var host = Create();
        host.Start();
        SettingsViewModel? shownVm = null;
        _dialogs.Settings = vm =>
        {
            shownVm = vm;
            vm.SelectedChannel = vm.ChannelChoices[1];
            vm.SendCrashReports = false;
            return Task.FromResult(true);
        };
        Assert.True(await host.OpenSettingsAsync());
        Assert.Equal("今の版: 0.1.0", shownVm!.VersionText);
        Assert.Equal(UpdateChannel.Developer, SavedGeneral.UpdateChannel);
        Assert.False(SavedGeneral.SendCrashReports);
        Assert.Equal(Dj1Notices.Version, SavedGeneral.AcceptedNoticeVersion);
        Assert.Equal([UpdateChannel.Developer], _updates.CheckedChannels);
    }

    [Fact]
    public void 閉じると装置を閉じ更新がなければ何もしない()
    {
        var host = Create();
        host.Start();
        host.Dispose();
        host.Dispose();   // 2 回目は何もしない
        Assert.True(_master.Disposed);
        Assert.True(_cue.Disposed);
        Assert.Empty(_updates.AppliedOnExit);
        Assert.Single(_log.Lines, l => l == "INFO 終了しました");
    }

    [Fact]
    public void 引数がnullなら例外() => Assert.Throws<ArgumentNullException>(() => new AppHost(null!));

    // ── 起動時の確認（画面遷移図 2章）──

    [Fact]
    public async Task 初回は利用上の注意と送信の同意を聞いて保存する()
    {
        _updates.IsInstalled = false;
        using var host = Create();
        host.Start();
        Assert.True(await host.RunStartupAsync());
        Assert.Equal(["notice", "ask:" + Dj1Reporting.ConsentTitle], _dialogs.Shown);
        Assert.Equal(Dj1Reporting.ConsentMessage, _dialogs.Messages[0]);
        Assert.Equal(Dj1Notices.Version, SavedGeneral.AcceptedNoticeVersion);
        Assert.True(SavedGeneral.SendCrashReports);
        Assert.Equal(2, _store.FlushCount);
        Assert.Equal(UpdateState.NotInstalled, host.Updates.State);
        Assert.Equal(0, _shutdowns);
    }

    [Fact]
    public async Task 利用上の注意に同意しないと終了しほかは聞かない()
    {
        _dialogs.AgreeNotice = false;
        using var host = Create();
        host.Start();
        Assert.False(await host.RunStartupAsync());
        Assert.Equal(["notice"], _dialogs.Shown);
        Assert.Equal(1, _shutdowns);
        Assert.False(_store.Sections.ContainsKey(Dj1SettingsService.GeneralSection));
        Assert.Equal(UpdateState.Idle, host.Updates.State);
        Assert.Contains("INFO 利用上の注意に同意しなかったため終了します", _log.Lines);
    }

    [Fact]
    public async Task 送信に同意しなければいいえで保存する()
    {
        _store.Sections[Dj1SettingsService.GeneralSection] = new GeneralSettings { AcceptedNoticeVersion = Dj1Notices.Version };
        _dialogs.AskAnswer = false;
        using var host = Create();
        host.Start();
        Assert.True(await host.RunStartupAsync());
        Assert.Equal(["ask:" + Dj1Reporting.ConsentTitle], _dialogs.Shown);
        Assert.False(SavedGeneral.SendCrashReports);
    }

    [Fact]
    public async Task 二回目以降は何も聞かず更新を確かめる()
    {
        AlreadyAnswered();
        using var host = Create();
        host.Start();
        Assert.True(await host.RunStartupAsync());
        Assert.Empty(_dialogs.Shown);
        Assert.Equal([UpdateChannel.Stable], _updates.CheckedChannels);
        Assert.Equal(UpdateState.UpToDate, host.Updates.State);
        Assert.Null(host.AbnormalExitReport);
        Assert.Equal(0, _store.FlushCount);
    }

    [Fact]
    public async Task 前回が異常終了で送信に同意していれば印を付けて送りお知らせを出す()
    {
        AlreadyAnswered(send: true);
        _exits = [new RunMarker { ProcessId = 1, Version = "0.1.0", StartedLocal = new DateTime(2026, 12, 15, 9, 59, 0), LastModeId = "dj1" }];
        using var host = Create();
        host.Start();
        await host.RunStartupAsync();
        await host.AbnormalExitReport!;
        var report = Assert.Single(_problems.Reports);
        Assert.StartsWith("【DJ1】前回の起動が正常に終了しませんでした", report.Summary);
        Assert.Contains("起動しました", report.Details["previous_log"]);
        Assert.Equal(Dj1Reporting.ReportedStatus, host.Main!.NoticeText);
        Assert.Empty(_dialogs.Shown);
    }

    [Fact]
    public async Task 前回が異常終了で送信に同意していなければ設定へ案内する()
    {
        AlreadyAnswered(send: false);
        _exits = [RunMarker.Unreadable];
        using var host = Create();
        host.Start();
        await host.RunStartupAsync();
        Assert.Equal(["inform:" + AbnormalExitPolicy.GuideTitle], _dialogs.Shown);
        Assert.Equal(Dj1Reporting.GuideMessage, _dialogs.Messages[0]);
        Assert.Empty(_problems.Reports);
        Assert.Null(host.Main!.NoticeText);
    }

    // ── 自動更新（基本設計書 8章）──

    [Fact]
    public async Task 新しい版を見つけるとダウンロードして帯を出す()
    {
        AlreadyAnswered();
        _updates.Result = new UpdateCheckResult("0.2.0", null);
        using var host = Create();
        var main = host.Start();
        Assert.Equal(UpdateState.ReadyToApply, await host.CheckForUpdateAsync(manual: false));
        Assert.True(main.IsUpdateReady);
        Assert.True(main.CanRestartToUpdate);
        Assert.Contains("0.2.0", main.UpdateText);
    }

    [Fact]
    public async Task 更新の知らせは画面のスレッドに渡してから表示する()
    {
        _postNow = false;
        _updates.Result = new UpdateCheckResult("0.2.0", null);
        using var host = Create();
        var main = host.Start();
        await host.CheckForUpdateAsync(manual: false);
        Assert.False(main.IsUpdateReady);
        foreach (var action in _posted)
        {
            action();
        }

        Assert.True(main.IsUpdateReady);
    }

    [Fact]
    public async Task 画面を作る前に更新を確かめても落ちない()
    {
        using var host = Create();
        Assert.Equal(UpdateState.UpToDate, await host.CheckForUpdateAsync(manual: true));
        Assert.Null(host.Main);
    }

    [Fact]
    public async Task 自動確認がオフなら手で確かめたときだけ確かめる()
    {
        _store.Sections[Dj1SettingsService.GeneralSection] = new GeneralSettings { AutoCheckUpdates = false };
        using var host = Create();
        host.Start();
        Assert.Equal(UpdateState.Disabled, await host.CheckForUpdateAsync(manual: false));
        Assert.Equal(UpdateState.UpToDate, await host.CheckForUpdateAsync(manual: true));
        Assert.Single(_updates.CheckedChannels);
    }

    [Fact]
    public async Task 再起動して更新は終了の後に適用して起動し直す()
    {
        _updates.Result = new UpdateCheckResult("0.2.0", null);
        var host = Create();
        var main = host.Start();
        await host.CheckForUpdateAsync(manual: false);
        main.RestartToUpdateCommand.Execute(null);
        Assert.Equal([true], _updates.AppliedOnExit);
        Assert.Equal(1, _shutdowns);
        host.Dispose();
        Assert.Equal([true], _updates.AppliedOnExit);   // 終了の処理で重ねて予約しない
    }

    [Fact]
    public async Task 演奏中は再起動して更新を押せず終了時に適用する()
    {
        _updates.Result = new UpdateCheckResult("0.2.0", null);
        var host = Create();
        var main = host.Start();
        await host.CheckForUpdateAsync(manual: false);
        main.IsPerforming = true;
        Assert.False(host.RestartToUpdate());
        Assert.Equal(0, _shutdowns);
        host.Dispose();
        Assert.Equal([false], _updates.AppliedOnExit);
    }

    [Fact]
    public void 起動前や準備ができていなければ再起動しない()
    {
        using var host = Create();
        Assert.False(host.RestartToUpdate());   // Start の前
        host.Start();
        Assert.False(host.RestartToUpdate());   // 準備ができていない
        Assert.Equal(0, _shutdowns);
    }

    [Fact]
    public void 画面だけが準備完了でも更新がなければ終了しない()
    {
        using var host = Create();
        var main = host.Start();
        main.SetUpdateStatus(UpdateState.ReadyToApply, "準備完了");
        Assert.False(host.RestartToUpdate());
        Assert.Equal(0, _shutdowns);
        Assert.Empty(_updates.AppliedOnExit);
    }

    // ── ヘルプ（W-09）──

    [Fact]
    public async Task ヘルプは版と更新の状態を出し今すぐ確認できる()
    {
        using var host = Create();
        var main = host.Start();
        HelpViewModel? shown = null;
        _dialogs.Help = vm =>
        {
            shown = vm;
            return Task.CompletedTask;
        };
        main.OpenHelpCommand.Execute(null);
        Assert.Equal(["help"], _dialogs.Shown);
        Assert.Equal("DJ1 版 0.1.0", shown!.VersionText);
        Assert.Equal("ログの場所: /logs", shown.LogFolderText);
        Assert.Equal(AppHost.NotCheckedText, shown.UpdateStatus);
        await shown.CheckForUpdateAsync();
        Assert.Equal("最新版を使用しています", shown.UpdateStatus);
    }

    [Fact]
    public async Task デッキはエンジンのデッキにつながり渡した読み込みを使う()
    {
        var decoder = new CountingDecoder();
        _decoder = decoder;
        using var host = Create();
        var main = host.Start();
        Assert.Equal(host.Engine.Decks, main.Decks.Select(d => d.Deck));
        Assert.Equal(Dj1.Engine.Decks.LoadStatus.Loaded, (await host.Engine.Decks[0].LoadAsync("a.wav")).Status);
        Assert.Equal(1, decoder.Count);

        // 省いたときも 4 台つながる
        _decoder = null;
        using var basic = Create();
        Assert.Equal(basic.Engine.Decks, basic.Start().Decks.Select(d => d.Deck));
    }

    private sealed class CountingDecoder : Dj1.Engine.Decks.ITrackDecoder
    {
        public int Count { get; private set; }

        public Dj1.Engine.Decks.TrackAudio Decode(string path, CancellationToken cancellationToken)
        {
            Count++;
            return Dj1.Engine.Decks.TrackAudio.FromSamples(new float[96]);
        }
    }
}

/// <summary>組み立てとミキサー（ミキサー テスト仕様書 T-MA09〜MA10）。</summary>
public class AppHostMixerTests
{
    private readonly FakeOutputDevice _master = new();
    private readonly FakeOutputDevice _cue = new();
    private readonly MemorySettingsStore _store = new();

    private AppHost Create() => new(new AppHostOptions
    {
        MasterDevice = _master,
        CueDevice = _cue,
        Settings = _store,
        Logger = new ListLogger(),
        Time = new FixedTime(DateTimeOffset.UnixEpoch),
        Dialogs = new FakeDialogs(),
        CreateUpdateClient = _ => new FakeUpdateClient(),
        RequestShutdown = () => { },
    });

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
