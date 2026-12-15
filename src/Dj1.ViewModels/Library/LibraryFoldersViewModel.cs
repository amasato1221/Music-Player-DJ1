using System.Collections.ObjectModel;
using Dj1.Core.Settings;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Library;

/// <summary>
/// 設定の「ライブラリ」のページ（ライブラリのフォルダの追加・外す）。
/// </summary>
public sealed class LibraryFoldersViewModel : ObservableObject
{
    private readonly Func<Task<string?>> _pickFolder;
    private string? _selectedFolder;

    /// <summary>作成する。</summary>
    /// <param name="folders">今のフォルダ</param>
    /// <param name="pickFolder">フォルダを選ぶ窓を出す処理（やめたら null）</param>
    public LibraryFoldersViewModel(IEnumerable<string> folders, Func<Task<string?>> pickFolder)
    {
        ArgumentNullException.ThrowIfNull(folders);
        _pickFolder = pickFolder ?? throw new ArgumentNullException(nameof(pickFolder));
        Folders = [.. SettingsRules.NormalizeFolders(folders)];
        AddCommand = new RelayCommand(() => _ = AddAsync());
        RemoveCommand = new RelayCommand(() => Folders.Remove(SelectedFolder!), () => SelectedFolder is not null);
    }

    /// <summary>フォルダ</summary>
    public ObservableCollection<string> Folders { get; }

    /// <summary>選んでいるフォルダ</summary>
    public string? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (SetProperty(ref _selectedFolder, value))
            {
                RemoveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>フォルダを加える（同じフォルダは加えない）</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>選んでいるフォルダを外す（曲ファイルは消えない）</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>フォルダを選んで加える。加えたら true。</summary>
    public async Task<bool> AddAsync()
    {
        string? folder = (await _pickFolder())?.Trim();
        if (string.IsNullOrEmpty(folder) || Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        Folders.Add(folder);
        SelectedFolder = folder;
        return true;
    }

    /// <summary>画面で選んだ内容を設定にする。</summary>
    public LibrarySettings BuildResult() => new() { Folders = SettingsRules.NormalizeFolders(Folders) };
}
