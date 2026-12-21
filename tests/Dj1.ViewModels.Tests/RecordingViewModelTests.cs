using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.Engine.Recording;
using Dj1.P1Link.Locating;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Recording;

namespace Dj1.ViewModels.Tests;

/// <summary>ミックス録音の画面の中身（録音 テスト仕様書 3.6・3.7、T-R71〜R99）。</summary>
public sealed class RecordingViewModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "dj1-recvm-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 21, 15, 4, 5, TimeSpan.FromHours(9)));
    private readonly DjMixer _mixer = new();
    private readonly List<DeckSlotViewModel> _decks = [];
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(120) };

    public RecordingViewModelTests()
    {
        Directory.CreateDirectory(_folder);
        for (int n = 1; n <= 4; n++)
        {
            var deck = new DeckPlayer(n, _decoder);
            _mixer.Channels[n - 1].Source = deck;
            _decks.Add(new DeckSlotViewModel(deck, new DeckSettings(), _time, () => null));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private MixRecordingViewModel Create(Func<string, string, MixRecorder>? create = null, P1Launcher? p1 = null, Func<string>? folder = null) =>
        new(_mixer, _decks, create ?? ((f, n) => new MixRecorder(f, n, pumpInterval: TimeSpan.Zero)), folder ?? (() => _folder), _time)
        {
            P1 = p1,
            Confirm = (_, _) => Task.FromResult(true),
            PickFolder = () => Task.FromResult<string?>(Path.Combine(_folder, "選んだ")),
        };

    /// <summary>マスターを秒数だけ鳴らして（音声スレッドの代わり）、画面を更新する。</summary>
    private void Run(MixRecordingViewModel vm, int seconds)
    {
        var buffer = new float[48000 * 2];
        for (int i = 0; i < seconds; i++)
        {
            _mixer.MasterOutput.Read(buffer);
            foreach (var deck in _decks)
            {
                deck.Refresh();
            }

            vm.Refresh();
        }
    }

    private async Task Play(int deck, string title, string artist = "人")
    {
        var slot = _decks[deck - 1];
        await slot.LoadFileAsync($"/music/{title}.wav", title, artist);
        slot.Deck.Read(new float[960]);
        slot.Refresh();
        slot.PlayPauseCommand.Execute(null);
        slot.Deck.Read(new float[960]);
        slot.Refresh();
    }

    private static P1Launcher Launcher(bool exists, List<(string Exe, IReadOnlyList<string> Args)> started, Exception? error = null) =>
        new(true, "/local", "/home", (exe, args) =>
        {
            if (error is not null)
            {
                throw error;
            }

            started.Add((exe, args));
        }, _ => exists);

    [Fact]
    public void T_R71_引数がnullなら例外()
    {
        Func<string, string, MixRecorder> create = (f, n) => new MixRecorder(f, n);
        Assert.Throws<ArgumentNullException>(() => new MixRecordingViewModel(null!, _decks, create, () => _folder, _time));
        Assert.Throws<ArgumentNullException>(() => new MixRecordingViewModel(_mixer, null!, create, () => _folder, _time));
        Assert.Throws<ArgumentNullException>(() => new MixRecordingViewModel(_mixer, _decks, null!, () => _folder, _time));
        Assert.Throws<ArgumentNullException>(() => new MixRecordingViewModel(_mixer, _decks, create, null!, _time));
        Assert.Throws<ArgumentNullException>(() => new MixRecordingViewModel(_mixer, _decks, create, () => _folder, null!));
    }

    [Fact]
    public void T_R72_始める前の表示_録音していなければ更新も終了の保存も何もしない()
    {
        var vm = Create();
        Assert.False(vm.IsRecording);
        Assert.Equal("0:00:00", vm.ElapsedText);
        Assert.Equal("録音を始める（マスターの音を WAV に保存）", vm.ButtonText);
        vm.Refresh();
        Assert.Null(vm.StopForExit());
        Assert.Null(_mixer.MasterTap);
    }

    [Fact]
    public async Task T_R73_録音して止めると30秒以上鳴った曲が曲目に入り保存の画面を出す()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        RecordingSaveViewModel? save = null;
        vm.Finished += (_, s) => save = s;
        await Play(1, "朝");
        vm.ToggleCommand.Execute(null);
        Assert.True(vm.IsRecording);
        Assert.Equal("録音を止める", vm.ButtonText);
        Assert.Same(_mixer.MasterTap, _mixer.MasterTap);
        Assert.NotNull(_mixer.MasterTap);
        Assert.Contains(nameof(MixRecordingViewModel.IsRecording), changed);
        Run(vm, 31);
        Assert.Equal("0:00:31", vm.ElapsedText);
        await Play(2, "昼", "");
        Run(vm, 10);
        vm.ToggleCommand.Execute(null);
        Assert.False(vm.IsRecording);
        Assert.Null(_mixer.MasterTap);
        Assert.NotNull(save);
        Assert.Equal("DJ1 録音 2026-12-21 15-04", save!.Name);
        Assert.Equal(_folder, save.Folder);
        Assert.Equal([new TracklistRow("00:00", "人 - 朝")], save.Tracklist);
        Assert.Single(Directory.GetFiles(_folder, "録音中 20261221-150405.wav"));
    }

    [Fact]
    public async Task T_R74_チャンネルの音量0やクロスフェーダーで消えた曲は鳴っていない()
    {
        // 判定: 再生中か CUE で鳴らしている × 音量 > 0 × クロスフェーダーの倍率 > 0（4.9 の表）
        var vm = Create();
        _mixer.Channels[0].Volume = 0f;
        _mixer.Channels[1].Side = CrossfaderSide.B;
        _mixer.Crossfader.Position = -1f;
        await Play(1, "音量0");
        await Play(2, "クロス");
        await Play(3, "鳴る");
        await _decks[3].LoadFileAsync("/music/止まっている.wav", "止まっている", "人");
        _decks[3].Deck.Read(new float[960]);
        _decks[3].Refresh();
        RecordingSaveViewModel? save = null;
        vm.Finished += (_, s) => save = s;
        vm.ToggleCommand.Execute(null);
        Run(vm, 31);
        vm.ToggleCommand.Execute(null);
        Assert.Equal(["人 - 鳴る"], save!.Tracklist.Select(r => r.Text));
    }

    [Fact]
    public async Task T_R75_CUEで鳴らしている間も数える()
    {
        var vm = Create();
        var slot = _decks[0];
        await slot.LoadFileAsync("/music/試し.wav", "試し", "人");
        slot.Deck.Read(new float[960]);
        slot.Refresh();
        slot.Deck.CueDown();
        slot.Deck.Read(new float[960]);
        slot.Refresh();
        Assert.True(slot.IsCuePreview);
        RecordingSaveViewModel? save = null;
        vm.Finished += (_, s) => save = s;
        vm.ToggleCommand.Execute(null);
        Run(vm, 31);
        vm.ToggleCommand.Execute(null);
        Assert.Single(save!.Tracklist);
    }

    [Fact]
    public void T_R76_始められなければお知らせだけ出して録音しない()
    {
        string file = Path.Combine(_folder, "ファイル");
        File.WriteAllText(file, "x");
        var vm = Create(folder: () => Path.Combine(file, "中"));
        string? problem = null;
        vm.Problem += (_, text) => problem = text;
        vm.ToggleCommand.Execute(null);
        Assert.False(vm.IsRecording);
        Assert.StartsWith(MixRecordingViewModel.StartFailedText + "（", problem, StringComparison.Ordinal);
        Assert.Null(_mixer.MasterTap);
    }

    [Fact]
    public void T_R77_途中で書けなくなったら止めて知らせ保存の画面を出す()
    {
        var vm = Create((f, n) => new MixRecorder(f, n, MixWavWriter.DefaultMaxDataBytes, 10, TimeSpan.Zero, _ => new LimitedStream(44)));
        string? problem = null;
        RecordingSaveViewModel? save = null;
        vm.Problem += (_, text) => problem = text;
        vm.Finished += (_, s) => save = s;
        vm.ToggleCommand.Execute(null);
        _mixer.MasterOutput.Read(new float[960]);
        ((MixRecorder)_mixer.MasterTap!).Pump();
        vm.Refresh();
        Assert.False(vm.IsRecording);
        Assert.Equal($"{MixRecordingViewModel.StoppedText}（空きがありません）。ここまでの録音は保存できます。", problem);
        Assert.NotNull(save);
        Assert.Contains("途中で書けなくなった", save!.WarningText, StringComparison.Ordinal);
    }

    [Fact]
    public void T_R78_止めるボタンのときにもう書けなくなっていたら保存の画面は1回だけ()
    {
        var vm = Create((f, n) => new MixRecorder(f, n, MixWavWriter.DefaultMaxDataBytes, 10, TimeSpan.Zero, _ => new LimitedStream(44)));
        int finished = 0;
        vm.Finished += (_, _) => finished++;
        vm.ToggleCommand.Execute(null);
        _mixer.MasterOutput.Read(new float[960]);
        ((MixRecorder)_mixer.MasterTap!).Pump();
        vm.ToggleCommand.Execute(null);
        Assert.Equal(1, finished);
        Assert.False(vm.IsRecording);
    }

    [Fact]
    public async Task T_R101_知らせる先が無くても止まる_保存の窓を閉じる先が無くても保存する()
    {
        var vm = Create((f, n) => new MixRecorder(f, n, MixWavWriter.DefaultMaxDataBytes, 10, TimeSpan.Zero, _ => new LimitedStream(44)));
        vm.ToggleCommand.Execute(null);
        _mixer.MasterOutput.Read(new float[960]);
        ((MixRecorder)_mixer.MasterTap!).Pump();
        vm.Refresh();
        Assert.False(vm.IsRecording);
        var save = new RecordingSaveViewModel(Recorded("q.wav"), [], "閉じる先なし", _folder);
        Assert.True(await save.SaveAsync());
        Assert.True(await new RecordingSaveViewModel(Recorded("r.wav"), [], "消す", _folder).DiscardAsync());
    }

    [Fact]
    public void T_R79_終了のときは既定の名前で保存し曲目リストも書く()
    {
        var vm = Create();
        vm.ToggleCommand.Execute(null);
        Run(vm, 1);
        string? saved = vm.StopForExit();
        Assert.Equal(Path.Combine(_folder, "DJ1 録音 2026-12-21 15-04.wav"), saved);
        Assert.True(File.Exists(Path.ChangeExtension(saved, ".cue")));
        Assert.True(File.Exists(Path.ChangeExtension(saved, ".txt")));
        Assert.False(vm.IsRecording);
    }

    [Fact]
    public void T_R80_終了のときに保存できなければnull_仮の名前のファイルは残る()
    {
        string current = _folder;
        var vm = Create(folder: () => current);
        vm.ToggleCommand.Execute(null);
        Run(vm, 1);
        string blocker = Path.Combine(_folder, "ふさぐ");
        File.WriteAllText(blocker, "x");
        current = Path.Combine(blocker, "中");
        Assert.Null(vm.StopForExit());
        Assert.Single(Directory.GetFiles(_folder, "録音中 *.wav"));
    }

    [Fact]
    public void T_R81_経過時間の表示()
    {
        Assert.Equal("0:00:00", MixRecordingViewModel.FormatElapsed(TimeSpan.Zero));
        Assert.Equal("1:02:03", MixRecordingViewModel.FormatElapsed(new TimeSpan(1, 2, 3)));
        Assert.Equal("25:00:00", MixRecordingViewModel.FormatElapsed(TimeSpan.FromHours(25)));
    }

    private RecordingResult Recorded(params string[] names)
    {
        var files = names.Select(n => Path.Combine(_folder, n)).ToList();
        foreach (string file in files)
        {
            File.WriteAllText(file, "wav");
        }

        return new RecordingResult(files, [.. files.Select(_ => TimeSpan.FromMinutes(1))], TimeSpan.FromMinutes(files.Count), 0, null);
    }

    private static TracklistEntry Entry(double seconds, string title, string artist = "人") =>
        new(TimeSpan.FromSeconds(seconds), title, artist, "/m/" + title, 1, TimeSpan.FromSeconds(60));

    [Fact]
    public void T_R82_保存の画面の引数の確認()
    {
        var rec = Recorded("a.wav");
        Assert.Throws<ArgumentNullException>(() => new RecordingSaveViewModel(null!, [], "n", _folder));
        Assert.Throws<ArgumentNullException>(() => new RecordingSaveViewModel(rec, null!, "n", _folder));
        Assert.ThrowsAny<ArgumentException>(() => new RecordingSaveViewModel(rec, [], " ", _folder));
        Assert.ThrowsAny<ArgumentException>(() => new RecordingSaveViewModel(rec, [], "n", ""));
    }

    [Fact]
    public void T_R83_保存の画面の表示()
    {
        var rec = Recorded("a.wav") with { Duration = new TimeSpan(0, 58, 12) };
        var vm = new RecordingSaveViewModel(rec, [Entry(0, "A"), Entry(348, "B", "")], "既定", _folder);
        Assert.Equal("既定", vm.Name);
        Assert.Equal("WAV 48 kHz / 24 bit（58:12・約 1.0 GB）＋ 曲目リスト（.cue と .txt）", vm.FormatText);
        Assert.Null(vm.SplitText);
        Assert.Null(vm.WarningText);
        Assert.True(vm.HasTracklist);
        Assert.Equal([new TracklistRow("00:00", "人 - A"), new TracklistRow("05:48", "B")], vm.Tracklist);
        Assert.False(vm.CanOpenInP1);
        Assert.False(vm.OpenInP1);
        vm.OpenInP1 = true;
        Assert.False(vm.OpenInP1);
        Assert.Equal(P1Launcher.NotFoundText, vm.P1UnavailableText);
        Assert.False(vm.PickFolderCommand.CanExecute(null));
        Assert.False(vm.IsDone);
        Assert.False(vm.IsSaved);
        Assert.Null(vm.ErrorText);
        vm.Name = null!;
        Assert.Equal(string.Empty, vm.Name);
    }

    [Fact]
    public void T_R84_1時間を超える録音と曲目_分かれたファイル_欠けと失敗の説明()
    {
        var rec = Recorded("a.wav", "a (2).wav") with { Duration = new TimeSpan(4, 1, 2), DroppedFrames = 24000, Failure = new IOException("満杯") };
        var vm = new RecordingSaveViewModel(rec, [Entry(3725, "長い")], "n", _folder);
        Assert.Equal("WAV 48 kHz / 24 bit（4:01:02・約 4.2 GB）＋ 曲目リスト（.cue と .txt）", vm.FormatText);
        Assert.Equal("長い録音のため 2 つのファイルに分かれています（「名前 (2).wav」…）", vm.SplitText);
        Assert.Equal("途中で書けなくなったため、そこまでの録音です（満杯）。書き込みが追いつかず、合わせて 0.5 秒の音が欠けています。", vm.WarningText);
        Assert.Equal("1:02:05", vm.Tracklist[0].TimeText);
        var dropped = new RecordingSaveViewModel(rec with { Failure = null }, [], "n", _folder);
        Assert.Equal("書き込みが追いつかず、合わせて 0.5 秒の音が欠けています。", dropped.WarningText);
        Assert.False(dropped.HasTracklist);
    }

    [Fact]
    public void T_R85_大きさの表示()
    {
        Assert.Equal("約 1 MB", RecordingSaveViewModel.FormatSize(TimeSpan.Zero));
        Assert.Equal("約 17 MB", RecordingSaveViewModel.FormatSize(TimeSpan.FromMinutes(1)));
        Assert.Equal("約 1.0 GB", RecordingSaveViewModel.FormatSize(TimeSpan.FromSeconds(3473)));
    }

    [Fact]
    public async Task T_R86_名前と保存先を決めて保存すると曲目リストも書いて閉じる()
    {
        var rec = Recorded("録音中.wav");
        var vm = new RecordingSaveViewModel(rec, [Entry(0, "A")], "既定", _folder)
        {
            PickFolder = () => Task.FromResult<string?>(Path.Combine(_folder, "選んだ")),
        };
        int closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        Assert.True(vm.PickFolderCommand.CanExecute(null));
        await vm.PickFolderAsync();
        Assert.Equal(Path.Combine(_folder, "選んだ"), vm.Folder);
        vm.Name = " 夜/ミックス ";
        vm.SaveCommand.Execute(null);
        Assert.Equal(1, closed);
        Assert.True(vm.IsSaved);
        Assert.True(vm.IsDone);
        string wav = Path.Combine(_folder, "選んだ", "夜_ミックス.wav");
        Assert.Equal([wav], vm.SavedFiles);
        Assert.True(File.Exists(wav));
        Assert.Equal("00:00 人 - A\r\n", File.ReadAllText(Path.ChangeExtension(wav, ".txt")));
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.DiscardCommand.CanExecute(null));
        Assert.False(vm.PickFolderCommand.CanExecute(null));
        Assert.True(await vm.SaveAsync());
        Assert.False(await vm.DiscardAsync());
        vm.CloseWithoutChoice();
        vm.CloseCommand.Execute(null);
        Assert.Equal(3, closed);
    }

    [Fact]
    public async Task T_R87_保存先を選ばなければそのまま_名前が空なら既定の名前()
    {
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "既定", _folder) { PickFolder = () => Task.FromResult<string?>(" ") };
        await vm.PickFolderAsync();
        Assert.Equal(_folder, vm.Folder);
        vm.Name = "  ";
        Assert.True(vm.SaveQuietly());
        Assert.Equal([Path.Combine(_folder, "既定.wav")], vm.SavedFiles);
    }

    [Fact]
    public void T_R88_ファイルの無い録音は曲目リストを書かずに保存済みにする()
    {
        var empty = new RecordingResult([], [], TimeSpan.Zero, 0, null);
        var vm = new RecordingSaveViewModel(empty, [], "既定", _folder);
        Assert.True(vm.SaveQuietly());
        Assert.Empty(vm.SavedFiles);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task T_R89_保存できなければ理由を出して閉じない()
    {
        string blocker = Path.Combine(_folder, "ふさぐ");
        File.WriteAllText(blocker, "x");
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "既定", Path.Combine(blocker, "中"));
        int closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        Assert.False(await vm.SaveAsync());
        Assert.StartsWith("保存できませんでした（", vm.ErrorText, StringComparison.Ordinal);
        Assert.Equal(0, closed);
        Assert.False(vm.IsDone);
    }

    [Theory]
    [InlineData(true, true, true, "close")]          // 開く・見つかる・起動できる
    [InlineData(true, false, false, "close")]        // 開く・見つからない（灰色なので選んでいても開かずに閉じる）
    [InlineData(false, true, false, "close")]        // 開かない
    public async Task T_R90_保存したらP1の録音エフェクトで開く(bool open, bool exists, bool launched, string outcome)
    {
        var started = new List<(string Exe, IReadOnlyList<string> Args)>();
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "夜", _folder) { P1 = Launcher(exists, started) };
        int closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        vm.OpenInP1 = open;
        Assert.Equal(exists, vm.CanOpenInP1);
        Assert.Equal(exists ? null : P1Launcher.NotFoundText, vm.P1UnavailableText);
        Assert.True(await vm.SaveAsync());
        Assert.Equal(launched ? 1 : 0, started.Count);
        if (launched)
        {
            Assert.Equal(["--mode", "recorder", Path.Combine(_folder, "夜.wav")], started[0].Args);
        }

        Assert.Equal(outcome == "close" ? 1 : 0, closed);
        Assert.Null(vm.ErrorText);
    }

    [Fact]
    public async Task T_R91_保存の間にP1が消えたら保存したことと理由を出す()
    {
        var vm = new RecordingSaveViewModel(Recorded("y.wav"), [], "朝", _folder)
        {
            P1 = new P1Launcher(true, "/l", "/h", (_, _) => { }, Flip()),
        };
        vm.OpenInP1 = true;
        Assert.True(await vm.SaveAsync());
        Assert.Equal("保存しました。" + P1Launcher.NotFoundText, vm.ErrorText);
        Assert.True(vm.IsSaved);
    }

    /// <summary>最初の 1 回だけ「ある」と答える。</summary>
    private static Func<string, bool> Flip()
    {
        int calls = 0;
        return _ => ++calls == 1;
    }

    [Theory]
    [InlineData("win32")]
    [InlineData("io")]
    [InlineData("invalid")]
    public async Task T_R92_P1を起動できなければ保存したことと理由を出す(string kind)
    {
        Exception error = kind switch
        {
            "win32" => new System.ComponentModel.Win32Exception(2, "起動失敗"),
            "io" => new IOException("起動失敗"),
            _ => new InvalidOperationException("起動失敗"),
        };
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "夜", _folder) { P1 = Launcher(true, [], error) };
        vm.OpenInP1 = true;
        Assert.True(await vm.SaveAsync());
        Assert.Equal("保存しました。P1 を起動できませんでした（起動失敗）", vm.ErrorText);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task T_R93_破棄は確かめてから消す(bool answer, bool discarded)
    {
        var rec = Recorded("x.wav");
        string? asked = null;
        var vm = new RecordingSaveViewModel(rec, [], "夜", _folder)
        {
            Confirm = (title, message) =>
            {
                asked = title + "|" + message;
                return Task.FromResult(answer);
            },
        };
        int closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        vm.DiscardCommand.Execute(null);
        await Task.Yield();
        Assert.Equal(RecordingSaveViewModel.DiscardTitle + "|" + RecordingSaveViewModel.DiscardMessage, asked);
        Assert.Equal(!discarded, File.Exists(rec.Files[0]));
        Assert.Equal(discarded ? 1 : 0, closed);
        Assert.Equal(discarded, vm.IsDone);
        Assert.False(vm.IsSaved);
        if (discarded)
        {
            Assert.False(vm.SaveQuietly());
            vm.CloseWithoutChoice();
            Assert.Empty(Directory.GetFiles(_folder));
        }
    }

    [Fact]
    public async Task T_R94_確かめる処理が無ければそのまま消す_消せなければ理由()
    {
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "夜", _folder);
        Assert.True(await vm.DiscardAsync());
        Assert.Empty(Directory.GetFiles(_folder));
        foreach (Exception error in new Exception[] { new IOException("使用中"), new UnauthorizedAccessException("使用中") })
        {
            var blocked = new RecordingSaveViewModel(Recorded("z.wav"), [], "夜", _folder) { DiscardFiles = _ => throw error };
            Assert.False(await blocked.DiscardAsync());
            Assert.Equal("消せませんでした（使用中）", blocked.ErrorText);
            Assert.False(blocked.IsDone);
        }
    }

    [Fact]
    public void T_R95_窓を選ばずに閉じたら今の名前で保存する()
    {
        var vm = new RecordingSaveViewModel(Recorded("x.wav"), [], "夜", _folder);
        vm.Name = "閉じた";
        vm.CloseWithoutChoice();
        Assert.True(vm.IsSaved);
        Assert.True(File.Exists(Path.Combine(_folder, "閉じた.wav")));
    }

    [Fact]
    public void T_R96_時刻の表示()
    {
        Assert.Equal("05:48", RecordingSaveViewModel.FormatTime(TimeSpan.FromSeconds(348), hours: false));
        Assert.Equal("0:05:48", RecordingSaveViewModel.FormatTime(TimeSpan.FromSeconds(348), hours: true));
    }

    /// <summary>決まったバイト数より先に書くと IOException（空き容量の不足の代わり）。</summary>
    private sealed class LimitedStream(long limit) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Position + count > limit)
            {
                throw new IOException("空きがありません");
            }

            base.Write(buffer, offset, count);
        }
    }
}
