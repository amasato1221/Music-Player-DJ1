using Dj1.Core.Help;

namespace Dj1.ViewModels.Tests;

/// <summary>ヘルプと利用上の注意の中身（テスト仕様書 T-V40〜V44）。</summary>
public class HelpAndNoticeViewModelTests
{
    [Fact]
    public async Task ヘルプは版とログの場所と注意を出し今すぐ確認すると状態を読み直す()
    {
        string status = "まだ";
        int checks = 0;
        var vm = new HelpViewModel("0.1.0", "/logs", () => status, () =>
        {
            checks++;
            status = "最新版です";
            return Task.CompletedTask;
        });
        Assert.Equal("DJ1 版 0.1.0", vm.VersionText);
        Assert.Equal("ログの場所: /logs", vm.LogFolderText);
        Assert.Equal("利用上の注意", vm.NoticeTitle);
        Assert.Same(Dj1Notices.All, vm.Notices);
        Assert.Equal("まだ", vm.UpdateStatus);

        await vm.CheckForUpdateAsync();
        Assert.Equal(1, checks);
        Assert.Equal("最新版です", vm.UpdateStatus);

        status = "ボタンから";
        vm.CheckForUpdateCommand.Execute(null);   // 偽物はすぐ終わるので、続きもその場で動く
        Assert.Equal(2, checks);
        Assert.Equal("最新版です", vm.UpdateStatus);   // 確認の処理が状態を書き換えた後に読み直す
    }

    [Fact]
    public void 状態を読み直すと変わったときだけ知らせる()
    {
        string status = "a";
        var vm = new HelpViewModel("1", "l", () => status, () => Task.CompletedTask);
        int changed = 0;
        vm.PropertyChanged += (_, _) => changed++;
        vm.RefreshUpdateStatus();
        status = "b";
        vm.RefreshUpdateStatus();
        Assert.Equal(1, changed);
        Assert.Equal("b", vm.UpdateStatus);
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        Func<string> read = () => string.Empty;
        Func<Task> check = () => Task.CompletedTask;
        Assert.Throws<ArgumentNullException>(() => new HelpViewModel(null!, "l", read, check));
        Assert.Throws<ArgumentNullException>(() => new HelpViewModel("1", null!, read, check));
        Assert.Throws<ArgumentNullException>(() => new HelpViewModel("1", "l", null!, check));
        Assert.Throws<ArgumentNullException>(() => new HelpViewModel("1", "l", read, null!));
    }

    [Fact]
    public void 利用上の注意の中身()
    {
        var vm = new UsageNoticeViewModel();
        Assert.Equal("利用上の注意", vm.Title);
        Assert.Contains("同意すると使い始められます", vm.Lead);
        Assert.Same(Dj1Notices.All, vm.Notices);
    }
}
