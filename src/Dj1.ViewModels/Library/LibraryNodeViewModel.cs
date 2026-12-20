using System.Collections.ObjectModel;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Library;

/// <summary>ライブラリのツリーの項目の種類。</summary>
public enum LibraryNodeKind
{
    /// <summary>全曲</summary>
    AllTracks,

    /// <summary>プレイリストの一番上（「プレイリスト」）</summary>
    PlaylistsRoot,

    /// <summary>プレイリストのフォルダ</summary>
    Folder,

    /// <summary>プレイリスト</summary>
    Playlist,

    /// <summary>履歴の一番上（「履歴」）</summary>
    HistoryRoot,

    /// <summary>履歴の 1 日</summary>
    HistoryDay,

    /// <summary>「P1 から」の曲（v0.7、L-01〜L-03 で取り込んだ曲）</summary>
    P1Tracks,
}

/// <summary>
/// ライブラリの左のツリーの 1 項目（全曲・プレイリスト・フォルダ・履歴）。
/// </summary>
public sealed class LibraryNodeViewModel : ObservableObject
{
    private bool _isExpanded;

    /// <summary>作成する。</summary>
    /// <param name="kind">種類</param>
    /// <param name="name">表示名</param>
    /// <param name="playlistId">プレイリスト・フォルダの ID</param>
    /// <param name="day">履歴の日</param>
    public LibraryNodeViewModel(LibraryNodeKind kind, string name, int? playlistId = null, DateOnly? day = null)
    {
        Kind = kind;
        Name = name;
        PlaylistId = playlistId;
        Day = day;
    }

    /// <summary>種類</summary>
    public LibraryNodeKind Kind { get; }

    /// <summary>表示名</summary>
    public string Name { get; }

    /// <summary>プレイリスト・フォルダの ID（それ以外は null）</summary>
    public int? PlaylistId { get; }

    /// <summary>履歴の日（それ以外は null）</summary>
    public DateOnly? Day { get; }

    /// <summary>下の項目</summary>
    public ObservableCollection<LibraryNodeViewModel> Children { get; } = [];

    /// <summary>開いているか</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>名前を変えたり消したりできるか（プレイリストとフォルダ）</summary>
    public bool IsEditable => Kind is LibraryNodeKind.Playlist or LibraryNodeKind.Folder;

    /// <summary>新しいプレイリスト・フォルダを入れる先になるか（プレイリストの一番上とフォルダ）</summary>
    public bool IsContainer => Kind is LibraryNodeKind.PlaylistsRoot or LibraryNodeKind.Folder;

    /// <summary>読み上げ用の名前</summary>
    public string AccessibleName => Kind switch
    {
        LibraryNodeKind.Folder => $"フォルダ {Name}",
        LibraryNodeKind.Playlist => $"プレイリスト {Name}",
        LibraryNodeKind.HistoryDay => $"履歴 {Name}",
        _ => Name,
    };

    /// <summary>この項目か、下の項目のどれかで条件に合うものを探す。</summary>
    /// <param name="match">条件</param>
    public LibraryNodeViewModel? Find(Func<LibraryNodeViewModel, bool> match)
    {
        if (match(this))
        {
            return this;
        }

        foreach (LibraryNodeViewModel child in Children)
        {
            if (child.Find(match) is LibraryNodeViewModel found)
            {
                return found;
            }
        }

        return null;
    }
}
