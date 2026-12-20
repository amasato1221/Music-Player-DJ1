using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Dj1.App.Views;
using Dj1.ViewModels.Library;

namespace Dj1.App.Dialogs;

/// <summary>
/// ライブラリの小さな窓の本物（Avalonia のファイル選択・名前の入力・確認）。
/// </summary>
[ExcludeFromCodeCoverage(Justification = "OS のファイル選択の窓を使う。名前の入力・確認の窓は画面のテストで確かめる")]
public sealed class LibraryDialogs : ILibraryDialogs, Dj1.ViewModels.P1.IP1ImportDialogs
{
    private static readonly FilePickerFileType PlaylistType = new("プレイリスト（M3U8・M3U）") { Patterns = ["*.m3u8", "*.m3u"] };
    private static readonly FilePickerFileType M3u8Type = new("プレイリスト（M3U8）") { Patterns = ["*.m3u8"] };

    private readonly Window _owner;

    /// <summary>作成する。</summary>
    /// <param name="owner">親の画面</param>
    public LibraryDialogs(Window owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    /// <inheritdoc />
    public async Task<string?> PickPlaylistToOpenAsync()
    {
        IReadOnlyList<IStorageFile> files = await _owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "プレイリストを読み込む",
            AllowMultiple = false,
            FileTypeFilter = [PlaylistType],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickPlaylistToSaveAsync(string suggestedName)
    {
        IStorageFile? file = await _owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "プレイリストを書き出す",
            SuggestedFileName = suggestedName,
            DefaultExtension = "m3u8",
            FileTypeChoices = [M3u8Type],
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>ライブラリのフォルダを選ぶ。やめたら null。</summary>
    public async Task<string?> PickFolderAsync()
    {
        IReadOnlyList<IStorageFolder> folders = await _owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "ライブラリのフォルダを選ぶ",
            AllowMultiple = false,
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public Task<string?> PickPlaylistAsync() => PickPlaylistToOpenAsync();

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync(string title)
    {
        IReadOnlyList<IStorageFolder> folders = await _owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public Task<string?> AskNameAsync(string title, string initial) => NameInputWindow.ShowAsync(_owner, title, initial);

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string message) => ConfirmWindow.ShowAsync(_owner, message);

    /// <inheritdoc />
    public Task<bool> EditTrackInfoAsync(TrackInfoViewModel info) => TrackInfoWindow.ShowAsync(_owner, info);
}
