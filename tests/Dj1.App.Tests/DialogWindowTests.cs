using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Help;
using Dj1.Core.Settings;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Update;
using MusicSoftware.Shared.Avalonia.Services;

namespace Dj1.App.Tests;

/// <summary>利用上の注意・ヘルプ・設定の「更新」ページ・更新の帯・本物の画面の窓口（テスト仕様書 T-A40〜A56）。</summary>
public class DialogWindowTests
{
    private readonly Dj1Settings _settings = new();

    private (MainWindow Window, MainViewModel Vm) Open(double width = 1600, double height = 900)
    {
        var vm = new MainViewModel(_settings, _ => { }, new FixedTime(DateTimeOffset.UnixEpoch));
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Flush();
        return (window, vm);
    }

    private static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    private static void Click(Button b)
    {
        var w = (Window)TopLevel.GetTopLevel(b)!;
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Ui.Flush();
    }

    /// <summary>表示中の画面の中から、文字が一致するボタンを探す。</summary>
    private static Button FindButton(Window w, string content) =>
        w.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, content));

    private static void SaveShot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var file = File.Create(Path.Combine(dir, name));
            frame!.Save(file, new PngBitmapEncoderOptions());
        }
    }

    [Theory]
    [InlineData("AgreeButton", true)]
    [InlineData("DeclineButton", false)]
    public void 利用上の注意は同意するとしないで結果を返す(string button, bool expected) => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var task = UsageNoticeWindow.ShowAsync(owner, new UsageNoticeViewModel());
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<UsageNoticeWindow>().Single();
        Assert.Equal("利用上の注意", dialog.Title);
        Assert.Equal(Dj1Notices.All.Count, Find<ItemsControl>(dialog, "NoticeList").ItemCount);
        SaveShot(dialog, "usage-notice.png");
        Click(Find<Button>(dialog, button));
        Assert.Equal(expected, await task);
        owner.Close();
    });

    [Fact]
    public void 利用上の注意を閉じるボタンで閉じると同意しない扱い() => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var task = UsageNoticeWindow.ShowAsync(owner, new UsageNoticeViewModel());
        Ui.Flush();
        owner.OwnedWindows.OfType<UsageNoticeWindow>().Single().Close();
        Assert.False(await task);
        owner.Close();
    });

    [Fact]
    public void ヘルプは版と注意を出し今すぐ確認と閉じるが使える() => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        int checks = 0;
        var vm = new HelpViewModel("0.1.0", "/logs", () => checks == 0 ? "まだ" : "最新版です", () =>
        {
            checks++;
            return Task.CompletedTask;
        });
        var task = HelpWindow.ShowAsync(owner, vm);
        Ui.Flush();
        var dialog = owner.OwnedWindows.OfType<HelpWindow>().Single();
        Assert.Equal("DJ1 版 0.1.0", Find<TextBlock>(dialog, "VersionText").Text);
        Assert.Equal(Dj1Notices.All.Count, Find<ItemsControl>(dialog, "NoticeList").ItemCount);
        Click(Find<Button>(dialog, "CheckUpdateButton"));
        Assert.Equal(1, checks);
        Assert.Equal("最新版です", Find<TextBlock>(dialog, "UpdateStatusText").Text);
        SaveShot(dialog, "help.png");
        Click(Find<Button>(dialog, "CloseButton"));
        await task;
        Assert.False(dialog.IsVisible);
        owner.Close();
    });

    [Fact]
    public void 設定画面はページの一覧で中身が切り替わる() => Ui.Run(() =>
    {
        var general = new GeneralSettings { UpdateChannel = UpdateChannel.Developer, SendCrashReports = true };
        var vm = new SettingsViewModel(new AudioSettings(), [new AudioDeviceInfo("spk", "スピーカー", true)], false, (_, _) => { }, general, "0.1.0");
        var w = new SettingsWindow { DataContext = vm };
        w.Show();
        Ui.Flush();
        Assert.True(Find<StackPanel>(w, "AudioPage").IsVisible);
        Assert.False(Find<StackPanel>(w, "UpdatePage").IsVisible);

        Find<ListBox>(w, "PageList").SelectedIndex = SettingsViewModel.UpdatePageIndex;
        Ui.Flush();
        Assert.False(Find<StackPanel>(w, "AudioPage").IsVisible);
        Assert.True(Find<StackPanel>(w, "UpdatePage").IsVisible);
        Assert.Equal("今の版: 0.1.0", Find<TextBlock>(w, "VersionText").Text);
        Assert.Equal(1, Find<ComboBox>(w, "ChannelCombo").SelectedIndex);
        Assert.True(Find<CheckBox>(w, "SendReportsBox").IsChecked);
        Find<CheckBox>(w, "AutoCheckBox").IsChecked = false;
        Ui.Flush();
        Assert.False(vm.AutoCheckUpdates);
        SaveShot(w, "settings-update.png");

        Find<ListBox>(w, "PageList").SelectedIndex = 1;
        Ui.Flush();
        Assert.True(Find<TextBlock>(w, "PreparingPage").IsVisible);
        Assert.False(Find<StackPanel>(w, "UpdatePage").IsVisible);
        w.Close();
    });

    [Fact]
    public void 更新の帯とお知らせを出し押すと知らせる() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        Assert.False(Find<DockPanel>(w, "UpdateBanner").IsVisible);
        Assert.False(Find<DockPanel>(w, "NoticeBanner").IsVisible);

        vm.SetUpdateStatus(UpdateState.Downloading, "ダウンロード中… 50%");
        Ui.Flush();
        Assert.True(Find<DockPanel>(w, "UpdateBanner").IsVisible);
        Assert.False(Find<Button>(w, "RestartToUpdateButton").IsVisible);

        int restart = 0;
        vm.RestartToUpdateRequested += (_, _) => restart++;
        vm.SetUpdateStatus(UpdateState.ReadyToApply, "バージョン 0.2.0 の準備ができました（終了時にも自動で更新されます）");
        vm.NoticeText = "前回は正常に終了しなかったため、そのときの状況を作成者に送りました";
        Ui.Flush();
        Assert.True(Find<Button>(w, "RestartToUpdateButton").IsVisible);
        Assert.True(Find<DockPanel>(w, "NoticeBanner").IsVisible);
        SaveShot(w, "main-update-banner.png");
        Click(Find<Button>(w, "RestartToUpdateButton"));
        Assert.Equal(1, restart);

        vm.IsPerforming = true;
        Ui.Flush();
        Assert.False(Find<Button>(w, "RestartToUpdateButton").IsEffectivelyEnabled);

        Click(Find<Button>(w, "DismissNoticeButton"));
        Assert.False(Find<DockPanel>(w, "NoticeBanner").IsVisible);
        w.Close();
    });

    [Fact]
    public void ヘルプボタンとF1でヘルプを開き題名は版で変わる() => Ui.Run(() =>
    {
        var (w, vm) = Open();
        int help = 0;
        vm.HelpRequested += (_, _) => help++;
        Click(Find<Button>(w, "HelpButton"));
        w.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Ui.Flush();
        Assert.Equal(2, help);
        Assert.Equal("DJ1", w.Title);
        vm.SetAppVersion("0.1.0-beta.1");
        Ui.Flush();
        Assert.Equal("DJ1（開発者版）", w.Title);
        w.Close();
    });

    [Theory]
    [InlineData(DeckCount.Four, ScreenLayout.Standard)]
    [InlineData(DeckCount.Two, ScreenLayout.Library)]
    public void 帯とお知らせが出ても最小の大きさではみ出さない(DeckCount decks, ScreenLayout layout) => Ui.Run(() =>
    {
        _settings.Deck.Count = decks;
        _settings.Display.Layout = layout;
        var (w, vm) = Open(1280, 720);
        vm.SetOutputStatus("スピーカー（Realtek High Definition Audio）", "USB オーディオ（2- Audio Interface）");
        vm.SetUpdateStatus(UpdateState.ReadyToApply, "バージョン 0.2.0 の準備ができました（終了時にも自動で更新されます）");
        vm.NoticeText = "前回は正常に終了しなかったため、そのときの状況を作成者に送りました";
        Ui.Flush();
        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), w)!.Value;
            var left = c.TranslatePoint(new Point(0, 0), w)!.Value;
            Assert.True(p.X <= 1280.5, $"{c.GetType().Name} {c.Name} が右にはみ出しています（{p.X}）");
            Assert.True(left.X >= -0.5, $"{c.GetType().Name} {c.Name} が左にはみ出しています（{left.X}）");
            Assert.True(p.Y <= 720.5, $"{c.GetType().Name} {c.Name} が下にはみ出しています（{p.Y}）");
        }

        w.Close();
    });

    [Fact]
    public void 本物の画面の窓口はそれぞれの画面を出す() => Ui.RunAsync(async () =>
    {
        var (owner, _) = Open();
        var dialogs = new AvaloniaAppDialogs(owner);

        var settings = dialogs.ShowSettingsAsync(new SettingsViewModel(new AudioSettings(), [], false, (_, _) => { }));
        Ui.Flush();
        Click(Find<Button>(owner.OwnedWindows.OfType<SettingsWindow>().Single(), "SaveButton"));
        Assert.True(await settings);

        var notice = dialogs.ShowUsageNoticeAsync(new UsageNoticeViewModel());
        Ui.Flush();
        Click(Find<Button>(owner.OwnedWindows.OfType<UsageNoticeWindow>().Single(), "AgreeButton"));
        Assert.True(await notice);

        var ask = dialogs.AskAsync("題", "聞く");
        Ui.Flush();
        var askWindow = owner.OwnedWindows.OfType<MessageWindow>().Single();
        Assert.Equal(MessageKind.Question, askWindow.Kind);
        Click(FindButton(askWindow, "はい"));
        Assert.True(await ask);

        var inform = dialogs.InformAsync("題", "知らせる");
        Ui.Flush();
        var informWindow = owner.OwnedWindows.OfType<MessageWindow>().Single();
        Assert.Equal(MessageKind.Information, informWindow.Kind);
        Click(FindButton(informWindow, "OK"));
        await inform;

        var help = dialogs.ShowHelpAsync(new HelpViewModel("0.1.0", "/logs", () => string.Empty, () => Task.CompletedTask));
        Ui.Flush();
        Click(Find<Button>(owner.OwnedWindows.OfType<HelpWindow>().Single(), "CloseButton"));
        await help;

        Assert.Throws<ArgumentNullException>(() => new AvaloniaAppDialogs(null!));
        owner.Close();
    });
}
