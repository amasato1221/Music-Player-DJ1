using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Tests.Shared;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Update;

namespace Dj1.ViewModels.Tests;

/// <summary>メイン画面の中身（テスト仕様書 T-V01〜V14）。</summary>
public class MainViewModelTests
{
    private readonly Dj1Settings _settings = new();
    private readonly List<Dj1Settings> _saved = [];
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 15, 5, 32, 0, TimeSpan.Zero));

    private MainViewModel Create() => new(_settings, _saved.Add, _time);

    [Fact]
    public void 初期は設定どおり2デッキ標準でデッキ3と4は隠れる()
    {
        var vm = Create();
        Assert.True(vm.IsTwoDecks);
        Assert.False(vm.IsFourDecks);
        Assert.True(vm.IsStandardLayout);
        Assert.Equal([true, true, false, false], vm.Decks.Select(d => d.IsVisible));
        Assert.Same(vm.Decks[0], vm.Deck1);
        Assert.Same(vm.Decks[1], vm.Deck2);
        Assert.Same(vm.Decks[2], vm.Deck3);
        Assert.Same(vm.Decks[3], vm.Deck4);
        Assert.Empty(_saved);
    }

    [Fact]
    public void 設定が4デッキなら4台とも出す()
    {
        _settings.Deck.Count = DeckCount.Four;
        var vm = Create();
        Assert.All(vm.Decks, d => Assert.True(d.IsVisible));
    }

    [Fact]
    public void 四デッキにすると表示と設定が変わり通知する()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SetFourDecksCommand.Execute(null);
        Assert.True(vm.IsFourDecks);
        Assert.True(vm.Deck4.IsVisible);
        Assert.Equal(DeckCount.Four, _settings.Deck.Count);
        Assert.Single(_saved);
        Assert.Contains(nameof(MainViewModel.IsFourDecks), changed);
        Assert.Contains(nameof(MainViewModel.IsTwoDecks), changed);
    }

    [Fact]
    public void 同じデッキ数を選んでも保存しない()
    {
        var vm = Create();
        vm.SetTwoDecksCommand.Execute(null);
        Assert.Empty(_saved);
    }

    [Fact]
    public void Tabの切替で2と4を行き来する()
    {
        var vm = Create();
        vm.ToggleDeckCountCommand.Execute(null);
        Assert.Equal(DeckCount.Four, vm.DeckCount);
        vm.ToggleDeckCountCommand.Execute(null);
        Assert.Equal(DeckCount.Two, vm.DeckCount);
        Assert.Equal(2, _saved.Count);
    }

    [Theory]
    [InlineData("Waveform", ScreenLayout.Waveform)]
    [InlineData("Library", ScreenLayout.Library)]
    [InlineData(ScreenLayout.Waveform, ScreenLayout.Waveform)]
    public void 並びを変えると表示と設定が変わる(object parameter, ScreenLayout expected)
    {
        var vm = Create();
        Assert.True(vm.SetLayoutCommand.CanExecute(parameter));
        vm.SetLayoutCommand.Execute(parameter);
        Assert.Equal(expected, vm.Layout);
        Assert.Equal(expected, _settings.Display.Layout);
        Assert.Equal(expected == ScreenLayout.Waveform, vm.IsWaveformLayout);
        Assert.Equal(expected == ScreenLayout.Library, vm.IsLibraryLayout);
        Assert.False(vm.IsStandardLayout);
        Assert.Single(_saved);
    }

    [Fact]
    public void 同じ並びを選んでも保存しない()
    {
        var vm = Create();
        vm.SetLayoutCommand.Execute("Standard");
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Unknown")]
    [InlineData("9")]
    [InlineData(5)]
    public void 正しくない並びの指定は実行できない(object? parameter)
    {
        var vm = Create();
        Assert.False(vm.SetLayoutCommand.CanExecute(parameter));
        vm.SetLayoutCommand.Execute(parameter);
        Assert.Equal(ScreenLayout.Standard, vm.Layout);
    }

    [Fact]
    public void 範囲外の列挙値の並びは実行できない()
    {
        Assert.False(MainViewModel.TryParseLayout((ScreenLayout)9, out var layout));
        Assert.Equal(ScreenLayout.Standard, layout);
    }

    [Fact]
    public void FXの帯を開閉する()
    {
        var vm = Create();
        vm.ToggleFxCommand.Execute(null);
        Assert.True(vm.IsFxOpen);
        vm.ToggleFxCommand.Execute(null);
        Assert.False(vm.IsFxOpen);
    }

    [Fact]
    public void 時刻は現地の時分で出し定期的に更新する()
    {
        var vm = Create();
        Assert.Equal("14:32", vm.ClockText);
        _time.Now = _time.Now.AddMinutes(1);
        vm.Tick();
        Assert.Equal("14:33", vm.ClockText);
    }

    [Theory]
    [InlineData("スピーカー", null, "出力: スピーカー ／ 試聴: なし")]
    [InlineData("スピーカー", "USB", "出力: スピーカー ／ 試聴: USB")]
    public void 出力の状態を出す(string master, string? cue, string expected)
    {
        var vm = Create();
        vm.SetOutputStatus(master, cue);
        Assert.Equal(expected, vm.OutputText);
    }

    [Fact]
    public void 設定を開くよう知らせる()
    {
        var vm = Create();
        int count = 0;
        vm.SettingsRequested += (_, _) => count++;
        vm.OpenSettingsCommand.Execute(null);
        Assert.Equal(1, count);
    }

    [Fact]
    public void 聞き手がいなくても設定を開く操作で落ちない() => Create().OpenSettingsCommand.Execute(null);

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(null!, _saved.Add, _time));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(_settings, null!, _time));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(_settings, _saved.Add, null!));
    }

    [Fact]
    public void デッキは4台渡す()
    {
        var decks = Enumerable.Range(1, 3).Select(n => new DeckPlayer(n, new PlatformTrackDecoder(BasicAudioFileReaders.Instance))).ToArray();
        Assert.Throws<ArgumentException>(() => new MainViewModel(_settings, _saved.Add, _time, null, decks));
    }

    [Fact]
    public void デッキはエンジンのデッキと同じ順に並びファイル選択の画面を使う()
    {
        var decks = Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new PlatformTrackDecoder(BasicAudioFileReaders.Instance))).ToArray();
        var vm = new MainViewModel(_settings, _saved.Add, _time, null, decks);
        Assert.Equal(decks, vm.Decks.Select(d => d.Deck));
        Assert.Null(vm.FilePicker);
        vm.RefreshDecks();
        Assert.All(vm.Decks, d => Assert.Equal(DeckSlotViewModel.NoTrackText, d.TrackTitle));

        // 引数を省くと単独のデッキを作る
        var alone = new MainViewModel(_settings, _saved.Add, _time);
        Assert.Equal([1, 2, 3, 4], alone.Decks.Select(d => d.Number));
    }

    [Theory]
    [InlineData("0.1.0", "DJ1")]
    [InlineData("0.2.0-beta.1", "DJ1（開発者版）")]
    public void 版数でタイトルを決める(string version, string expected)
    {
        var vm = Create();
        Assert.Equal("DJ1", vm.WindowTitle);
        vm.SetAppVersion(version);
        Assert.Equal(expected, vm.WindowTitle);
    }

    [Theory]
    [InlineData(UpdateState.Idle, "", false, false)]
    [InlineData(UpdateState.UpToDate, "", false, false)]
    [InlineData(UpdateState.Failed, "", false, false)]
    [InlineData(UpdateState.NotInstalled, "", false, false)]
    [InlineData(UpdateState.Downloading, "文", true, false)]
    [InlineData(UpdateState.ReadyToApply, "文", true, true)]
    [InlineData(UpdateState.Applying, "文", true, false)]
    public void 上部バーにはダウンロード中と準備完了と適用中だけ出す(UpdateState state, string expectedText, bool hasText, bool ready)
    {
        var vm = Create();
        vm.SetUpdateStatus(state, "文");
        Assert.Equal(expectedText, vm.UpdateText);
        Assert.Equal(hasText, vm.HasUpdateText);
        Assert.Equal(ready, vm.IsUpdateReady);
    }

    [Fact]
    public void 更新の文がnullなら空にする()
    {
        var vm = Create();
        vm.SetUpdateStatus(UpdateState.Downloading, null);
        Assert.False(vm.HasUpdateText);
    }

    /// <summary>再起動して更新の押せる条件（複数条件網羅: 準備完了 × 演奏中）</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void 再起動して更新は準備完了で演奏中でないときだけ押せる(bool ready, bool performing, bool expected)
    {
        var vm = Create();
        int raised = 0;
        vm.RestartToUpdateCommand.CanExecuteChanged += (_, _) => raised++;
        vm.SetUpdateStatus(ready ? UpdateState.ReadyToApply : UpdateState.Idle, "文");
        vm.IsPerforming = performing;
        vm.IsPerforming = performing;   // 同じ値では知らせない
        Assert.Equal(expected, vm.CanRestartToUpdate);
        Assert.Equal(expected, vm.RestartToUpdateCommand.CanExecute(null));
        Assert.Equal((ready ? 1 : 0) + (performing ? 1 : 0), raised);
    }

    [Fact]
    public void 再起動して更新とヘルプを知らせる()
    {
        var vm = Create();
        int restart = 0;
        int help = 0;
        vm.RestartToUpdateRequested += (_, _) => restart++;
        vm.HelpRequested += (_, _) => help++;
        vm.SetUpdateStatus(UpdateState.ReadyToApply, "文");
        vm.RestartToUpdateCommand.Execute(null);
        vm.OpenHelpCommand.Execute(null);
        Assert.Equal(1, restart);
        Assert.Equal(1, help);
    }

    [Fact]
    public void 聞き手がいなくても再起動とヘルプの操作で落ちない()
    {
        var vm = Create();
        vm.SetUpdateStatus(UpdateState.ReadyToApply, "文");
        vm.RestartToUpdateCommand.Execute(null);
        vm.OpenHelpCommand.Execute(null);
    }

    [Fact]
    public void お知らせを出して閉じる()
    {
        var vm = Create();
        Assert.False(vm.HasNoticeText);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.NoticeText = "送りました";
        vm.NoticeText = "送りました";   // 同じ文では知らせない
        Assert.True(vm.HasNoticeText);
        vm.DismissNoticeCommand.Execute(null);
        Assert.Null(vm.NoticeText);
        Assert.False(vm.HasNoticeText);
        Assert.Equal(2, changed.Count(n => n == nameof(MainViewModel.HasNoticeText)));
    }

    [Fact]
    public async Task デッキが鳴っている間は演奏中()
    {
        var decks = Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new StubDecoder())).ToArray();
        var vm = new MainViewModel(_settings, _saved.Add, _time, null, decks);
        await decks[1].LoadAsync("a.wav");
        decks[1].Read(new float[96]);
        vm.RefreshDecks();
        Assert.False(vm.IsPerforming);
        decks[1].PlayPause();
        decks[1].Read(new float[96]);
        vm.RefreshDecks();
        Assert.True(vm.IsPerforming);
        decks[1].PlayPause();
        decks[1].CueDown();
        decks[1].Read(new float[96]);
        vm.RefreshDecks();
        Assert.True(vm.IsPerforming);
        decks[1].CueUp();
        decks[1].Read(new float[96]);
        vm.RefreshDecks();
        Assert.False(vm.IsPerforming);

        // デッキが止まったままなら、ほかの理由で演奏中にした分は消さない
        vm.IsPerforming = true;
        vm.RefreshDecks();
        Assert.True(vm.IsPerforming);
    }

    [Fact]
    public async Task T_R100_録音中は演奏中_録音の問題はお知らせに出る_外すと切る()
    {
        string folder = Path.Combine(Path.GetTempPath(), "dj1-mainrec-" + Guid.NewGuid().ToString("N"));
        try
        {
            var mixer = new Dj1.Engine.Mixing.DjMixer();
            var decks = Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new StubDecoder())).ToArray();
            var vm = new MainViewModel(_settings, _saved.Add, _time, mixer, decks);
            Assert.Null(vm.Recording);
            var recording = new Dj1.ViewModels.Recording.MixRecordingViewModel(
                mixer, vm.Decks, (f, n) => new Dj1.Engine.Recording.MixRecorder(f, n, pumpInterval: TimeSpan.Zero), () => folder, _time);
            vm.Recording = recording;
            vm.Recording = recording;   // 同じものは何もしない
            Assert.Same(recording, vm.Recording);
            recording.ToggleCommand.Execute(null);
            Assert.True(vm.IsPerforming);
            vm.RefreshDecks();
            Assert.True(vm.IsPerforming);

            // デッキが鳴って止まっても、録音中なら演奏中のまま
            await decks[0].LoadAsync("a.wav");
            decks[0].Read(new float[96]);
            decks[0].PlayPause();
            decks[0].Read(new float[96]);
            vm.RefreshDecks();
            Assert.True(vm.Decks[0].IsPlaying);
            decks[0].PlayPause();
            decks[0].Read(new float[4800]);
            vm.RefreshDecks();
            Assert.False(vm.Decks[0].IsPlaying);
            Assert.True(vm.IsPerforming);

            // 保存の画面を受け取る先が無くても止まる
            recording.ToggleCommand.Execute(null);
            Assert.False(recording.IsRecording);
            Assert.False(vm.IsPerforming);

            // 始められないときの文はお知らせに出る
            File.WriteAllText(Path.Combine(folder, "ふさぐ"), "x");
            var blocked = new Dj1.ViewModels.Recording.MixRecordingViewModel(
                mixer, vm.Decks, (f, n) => new Dj1.Engine.Recording.MixRecorder(f, n), () => Path.Combine(folder, "ふさぐ", "中"), _time);
            vm.Recording = blocked;
            blocked.ToggleCommand.Execute(null);
            Assert.StartsWith(Dj1.ViewModels.Recording.MixRecordingViewModel.StartFailedText, vm.NoticeText, StringComparison.Ordinal);

            // 外すと前の録音の変化・問題は伝わらない
            vm.Recording = null;
            vm.NoticeText = null;
            recording.ToggleCommand.Execute(null);
            Assert.False(vm.IsPerforming);
            blocked.ToggleCommand.Execute(null);
            Assert.Null(vm.NoticeText);
            recording.StopForExit();
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
