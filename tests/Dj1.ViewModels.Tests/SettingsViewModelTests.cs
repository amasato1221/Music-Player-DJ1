using Dj1.Core.Settings;
using Dj1.Engine.Mixing;
using Dj1.Engine.Output;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;

namespace Dj1.ViewModels.Tests;

/// <summary>設定画面の中身（テスト仕様書 T-V15〜V28）。</summary>
public class SettingsViewModelTests
{
    private static readonly AudioDeviceInfo[] Devices =
    [
        new("spk", "スピーカー", true),
        new("usb", "USB オーディオ", false),
    ];

    private readonly List<(AudioSettings Settings, OutputTarget Target)> _tests = [];

    private SettingsViewModel Create(AudioSettings? current = null, bool exclusive = true) =>
        new(current ?? new AudioSettings(), Devices, exclusive, (s, t) => _tests.Add((s, t)));

    [Fact]
    public void 選択肢の先頭は既定の装置となし()
    {
        var vm = Create();
        Assert.Equal([SettingsViewModel.DefaultDeviceName, "スピーカー", "USB オーディオ"], vm.MasterChoices.Select(c => c.Name));
        Assert.Equal([SettingsViewModel.NoneDeviceName, "スピーカー", "USB オーディオ"], vm.CueChoices.Select(c => c.Name));
        Assert.Null(vm.SelectedMaster.Id);
        Assert.Null(vm.SelectedCue.Id);
        Assert.Equal("USB オーディオ", vm.CueChoices[2].ToString());
        Assert.Equal([5, 10, 20, 50], vm.BufferChoices);
    }

    [Fact]
    public void 今の設定を選んだ状態で開く()
    {
        var vm = Create(new AudioSettings { MasterDeviceId = "spk", CueDeviceId = "usb", BufferMs = 20, OutputMode = AudioOutputMode.Exclusive });
        Assert.Equal("spk", vm.SelectedMaster.Id);
        Assert.Equal("usb", vm.SelectedCue.Id);
        Assert.Equal(20, vm.SelectedBufferMs);
        Assert.Equal(AudioOutputMode.Exclusive, vm.SelectedMode.Value);
    }

    [Fact]
    public void 一覧にない装置と選択肢にないバッファは先頭と10msにする()
    {
        var vm = Create(new AudioSettings { MasterDeviceId = "gone", CueDeviceId = "gone", BufferMs = 7 });
        Assert.Null(vm.SelectedMaster.Id);
        Assert.Null(vm.SelectedCue.Id);
        Assert.Equal(10, vm.SelectedBufferMs);
    }

    [Theory]
    [InlineData(true, 2, true)]
    [InlineData(false, 1, false)]
    public void 排他モードはWindowsでだけ選べる(bool exclusive, int count, bool canChoose)
    {
        var vm = Create(new AudioSettings { OutputMode = AudioOutputMode.Exclusive }, exclusive);
        Assert.Equal(count, vm.ModeChoices.Count);
        Assert.Equal(canChoose, vm.CanChooseMode);
        Assert.DoesNotContain(vm.ModeChoices, c => c.Value == AudioOutputMode.Asio);
        Assert.Equal(exclusive ? AudioOutputMode.Exclusive : AudioOutputMode.Shared, vm.SelectedMode.Value);
    }

    [Fact]
    public void マスターと同じ装置を選ぶと注意を出して保存できない()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SelectedCue = vm.CueChoices[1];
        Assert.Equal(CueRoutingPolicy.SameAsMasterReason, vm.CueWarning);
        Assert.True(vm.HasCueWarning);
        Assert.False(vm.CanSave);
        Assert.False(vm.CanTestCue);
        Assert.False(vm.TestCueCommand.CanExecute(null));
        Assert.Contains(nameof(SettingsViewModel.CanSave), changed);

        // マスターを別の装置にすると注意が消える
        vm.SelectedMaster = vm.MasterChoices[2];
        Assert.Null(vm.CueWarning);
        Assert.True(vm.CanSave);
        Assert.True(vm.CanTestCue);
    }

    [Fact]
    public void 同じ値を選び直しても何も変わらない()
    {
        var vm = Create();
        int count = 0;
        vm.PropertyChanged += (_, _) => count++;
        vm.SelectedMaster = vm.MasterChoices[0];
        vm.SelectedCue = vm.CueChoices[0];
        Assert.Equal(0, count);
    }

    [Fact]
    public void nullを選ぶと先頭に戻す()
    {
        var vm = Create(new AudioSettings { MasterDeviceId = "usb", CueDeviceId = "spk", OutputMode = AudioOutputMode.Exclusive });
        vm.SelectedMaster = null!;
        vm.SelectedCue = null!;
        vm.SelectedMode = null!;
        Assert.Null(vm.SelectedMaster.Id);
        Assert.Null(vm.SelectedCue.Id);
        Assert.Equal(AudioOutputMode.Shared, vm.SelectedMode.Value);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("usb", true)]
    public void ヘッドホンのテストは装置を選んだときだけ(string? cue, bool can)
    {
        var vm = Create(new AudioSettings { CueDeviceId = cue });
        Assert.Equal(can, vm.CanTestCue);
        Assert.Equal(can, vm.TestCueCommand.CanExecute(null));
    }

    [Fact]
    public void テスト音は画面で選んでいる設定で鳴らす()
    {
        var vm = Create();
        vm.SelectedCue = vm.CueChoices[2];
        vm.SelectedBufferMs = 20;
        vm.TestMasterCommand.Execute(null);
        vm.TestCueCommand.Execute(null);
        Assert.Equal([OutputTarget.Master, OutputTarget.Cue], _tests.Select(t => t.Target));
        Assert.All(_tests, t => Assert.Equal("usb", t.Settings.CueDeviceId));
        Assert.All(_tests, t => Assert.Equal(20, t.Settings.BufferMs));
    }

    [Fact]
    public void 選んだ内容を設定にする()
    {
        var vm = Create();
        vm.SelectedMaster = vm.MasterChoices[1];
        vm.SelectedCue = vm.CueChoices[2];
        vm.SelectedBufferMs = 5;
        vm.SelectedMode = vm.ModeChoices[1];
        var r = vm.BuildResult();
        Assert.Equal("spk", r.MasterDeviceId);
        Assert.Equal("usb", r.CueDeviceId);
        Assert.Equal(5, r.BufferMs);
        Assert.Equal(AudioOutputMode.Exclusive, r.OutputMode);
    }

    [Fact]
    public void ページは音声出力だけ使えるほかは準備中()
    {
        var vm = Create();
        Assert.Equal(6, vm.Pages.Count);
        Assert.Equal("音声出力", vm.Pages[0].DisplayName);
        Assert.Equal("デッキ（準備中）", vm.Pages[1].DisplayName);
        Assert.Equal(["音声出力", "更新"], vm.Pages.Where(p => p.IsAvailable).Select(p => p.DisplayName));
    }

    [Theory]
    [InlineData(0, true, false, false, 0)]
    [InlineData(1, false, false, true, 1)]
    [InlineData(5, false, true, false, 5)]
    [InlineData(-1, true, false, false, 0)]
    [InlineData(6, true, false, false, 0)]
    public void ページを選ぶと中身が切り替わる(int index, bool audio, bool update, bool preparing, int expected)
    {
        var vm = Create();
        vm.SelectedPageIndex = 1;   // 一度ほかのページにしてから選ぶ
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SelectedPageIndex = index;
        Assert.Equal(expected, vm.SelectedPageIndex);
        Assert.Equal(audio, vm.IsAudioPage);
        Assert.Equal(update, vm.IsUpdatePage);
        Assert.Equal(preparing, vm.IsPreparingPage);
        Assert.Equal(expected != 1, changed.Contains(nameof(SettingsViewModel.IsUpdatePage)));
    }

    [Fact]
    public void 全体の設定がなければ初期値で開き版は不明()
    {
        var vm = Create();
        Assert.Equal(UpdateChannel.Stable, vm.SelectedChannel.Value);
        Assert.True(vm.AutoCheckUpdates);
        Assert.False(vm.SendCrashReports);
        Assert.Equal("今の版: 不明", vm.VersionText);
        Assert.Equal(2, vm.ChannelChoices.Count);
    }

    [Fact]
    public void 全体の設定を選んだ状態で開き選んだ内容を返す()
    {
        var general = new GeneralSettings { UpdateChannel = UpdateChannel.Developer, AutoCheckUpdates = false, SendCrashReports = true, AcceptedNoticeVersion = 1 };
        var vm = new SettingsViewModel(new AudioSettings(), Devices, false, (_, _) => { }, general, "0.1.0-beta.1");
        Assert.Equal(UpdateChannel.Developer, vm.SelectedChannel.Value);
        Assert.False(vm.AutoCheckUpdates);
        Assert.True(vm.SendCrashReports);
        Assert.Equal("今の版: 0.1.0-beta.1", vm.VersionText);

        vm.SelectedChannel = null!;   // 選択が外れたら安定版
        vm.AutoCheckUpdates = true;
        vm.SendCrashReports = false;
        var result = vm.BuildGeneral();
        Assert.Equal(UpdateChannel.Stable, result.UpdateChannel);
        Assert.True(result.AutoCheckUpdates);
        Assert.False(result.SendCrashReports);
        Assert.Equal(1, result.AcceptedNoticeVersion);
        Assert.NotSame(general, result);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(null!, Devices, false, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(new AudioSettings(), null!, false, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => new SettingsViewModel(new AudioSettings(), Devices, false, null!));
    }
}
