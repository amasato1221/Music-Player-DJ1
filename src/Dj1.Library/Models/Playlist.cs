namespace Dj1.Library.Models;

/// <summary>
/// プレイリスト、またはプレイリストを入れるフォルダ（playlists.json の 1 件。詳細設計書 5.1 の PLAYLIST と PLAYLIST_ITEM）。
/// </summary>
public sealed class Playlist
{
    /// <summary>ID（1 から）</summary>
    public int Id { get; set; }

    /// <summary>入っているフォルダの ID（一番上なら null）</summary>
    public int? ParentId { get; set; }

    /// <summary>名前</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>フォルダか（フォルダは曲を持たない）</summary>
    public bool IsFolder { get; set; }

    /// <summary>作った元（dj1 / p1）</summary>
    public string Source { get; set; } = PlaylistSources.Dj1;

    /// <summary>曲の ID（並び順どおり。同じ曲を何度入れてもよい）</summary>
    public List<string> TrackIds { get; set; } = [];
}

/// <summary>プレイリストの作った元の値。</summary>
public static class PlaylistSources
{
    /// <summary>DJ1 で作った</summary>
    public const string Dj1 = "dj1";

    /// <summary>P1 から取り込んだ</summary>
    public const string P1 = "p1";
}
