using Dj1.Core.Settings;
using Dj1.ViewModels.Library;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.ViewModels.Tests;

/// <summary>設定画面のページの切替と「ライブラリ」のページ。</summary>
public class SettingsLibraryPageTests
{
    private string? _picked;

    private LibraryFoldersViewModel Folders(params string[] folders) => new(folders, () => Task.FromResult(_picked));

    private static SettingsViewModel Settings(LibraryFoldersViewModel? folders) =>
        new(new AudioSettings(), Array.Empty<AudioDeviceInfo>(), false, (_, _) => { }) { LibraryFolders = folders };

    [Fact]
    public void ライブラリのページはフォルダの中身を入れたときだけ使える()
    {
        Assert.Equal("ライブラリ（準備中）", Settings(null).Pages[4].DisplayName);
        Assert.Equal("ライブラリ", Settings(Folders()).Pages[4].DisplayName);
    }

    // 判定: ライブラリのページを選んでいる && そのページが使える
    [Theory]
    [InlineData(0, true, true, false, false)]    // 音声出力
    [InlineData(4, true, false, true, false)]    // ライブラリ（使える）
    [InlineData(4, false, false, false, true)]   // ライブラリ（準備中）
    [InlineData(1, true, false, false, true)]    // デッキ（準備中）
    public void ページを選ぶと出す中身が変わる(int page, bool hasLibrary, bool audio, bool library, bool preparing)
    {
        var vm = Settings(hasLibrary ? Folders() : null);
        Assert.Same(vm.Pages[0], vm.SelectedPage);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectedPage = vm.Pages[page];

        Assert.Equal((audio, library, preparing), (vm.IsAudioPage, vm.IsLibraryPage, vm.IsPreparingPage));
        if (page != 0)
        {
            Assert.Contains(nameof(vm.IsLibraryPage), changed);
        }
    }

    [Fact]
    public void ページにnullを選ぶと音声出力()
    {
        var vm = Settings(Folders());
        vm.SelectedPage = vm.Pages[4];
        vm.SelectedPage = vm.Pages[4];   // 同じページなら何もしない
        vm.SelectedPage = null!;
        Assert.True(vm.IsAudioPage);
    }

    [Fact]
    public void 今のフォルダは空欄と重複を除いて並べる()
    {
        var vm = Folders("/a", " ", "/A", "/b");
        Assert.Equal(["/a", "/b"], vm.Folders);
    }

    // 判定: 選んだフォルダが空でない && まだ入っていない
    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("/A", false)]
    [InlineData(" /c ", true)]
    public async Task フォルダを加える(string? picked, bool added)
    {
        var vm = Folders("/a");
        _picked = picked;

        Assert.Equal(added, await vm.AddAsync());
        Assert.Equal(added ? ["/a", "/c"] : ["/a"], vm.Folders);
        Assert.Equal(added ? "/c" : null, vm.SelectedFolder);
    }

    [Fact]
    public void 選んだフォルダを外し_ボタンでも加えられる()
    {
        var vm = Folders("/a", "/b");
        Assert.False(vm.RemoveCommand.CanExecute(null));
        vm.SelectedFolder = "/a";
        vm.SelectedFolder = "/a";
        Assert.True(vm.RemoveCommand.CanExecute(null));
        vm.RemoveCommand.Execute(null);
        Assert.Equal(["/b"], vm.BuildResult().Folders);

        _picked = "/z";
        vm.AddCommand.Execute(null);
        Assert.Equal(["/b", "/z"], vm.Folders);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new LibraryFoldersViewModel(null!, () => Task.FromResult<string?>(null)));
        Assert.Throws<ArgumentNullException>(() => new LibraryFoldersViewModel([], null!));
    }
}
