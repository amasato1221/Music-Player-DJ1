using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;

namespace Dj1.Library.Playlists;

/// <summary>プレイリストのファイルを読み込んだ結果。</summary>
/// <param name="Playlist">作ったプレイリスト</param>
/// <param name="Added">ライブラリに新しく入れた曲</param>
/// <param name="Existing">ライブラリに既にあった曲</param>
/// <param name="Missing">ファイルが見つからず入れなかった曲</param>
public sealed record PlaylistImportResult(Playlist Playlist, int Added, int Existing, int Missing);

/// <summary>
/// M3U / M3U8 をプレイリストとして読み込む・書き出す。P1 連携（L-01・L-05）もこれを使う。
/// </summary>
public sealed class PlaylistFiles
{
    private readonly TrackRepository _tracks;
    private readonly PlaylistRepository _playlists;
    private readonly ITagReader _tags;

    /// <summary>作成する。</summary>
    /// <param name="tracks">曲の一覧</param>
    /// <param name="playlists">プレイリスト</param>
    /// <param name="tags">タグを読む部品</param>
    public PlaylistFiles(TrackRepository tracks, PlaylistRepository playlists, ITagReader tags)
    {
        _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        _playlists = playlists ?? throw new ArgumentNullException(nameof(playlists));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
    }

    /// <summary>
    /// 読み込む。ライブラリにない曲は加え（既にあればそれを使う）、プレイリストを作る。見つからない曲は件数だけ数える。
    /// 対応していない形式の曲も「見つからない」に数える。
    /// </summary>
    /// <param name="path">プレイリストの場所</param>
    /// <param name="trackSource">新しく入れる曲の入り口（TrackSources）</param>
    /// <param name="playlistSource">プレイリストの作った元（PlaylistSources）</param>
    /// <param name="parentId">入れるフォルダ</param>
    public PlaylistImportResult Import(
        string path,
        string trackSource = TrackSources.Local,
        string playlistSource = PlaylistSources.Dj1,
        int? parentId = null)
    {
        IReadOnlyList<M3uEntry> entries = M3uReader.ReadFile(path);
        int added = 0, existing = 0, missing = 0;
        var ids = new List<string>();
        using (_tracks.Defer())
        {
            foreach (M3uEntry entry in entries)
            {
                if (!File.Exists(entry.Path) || !SupportedAudioFormats.IsSupported(entry.Path))
                {
                    missing++;
                    continue;
                }

                LibraryTrack? track = _tracks.FindByPath(entry.Path);
                if (track is null)
                {
                    track = _tracks.Add(entry.Path, _tags.Read(entry.Path) ?? TrackTags.FromFileName(entry.Path), trackSource);
                    added++;
                }
                else
                {
                    existing++;
                }

                ids.Add(track.Id);
            }
        }

        Playlist playlist = _playlists.CreatePlaylist(Path.GetFileNameWithoutExtension(path), parentId, playlistSource);
        _playlists.AddTracks(playlist.Id, ids);
        return new PlaylistImportResult(_playlists.Get(playlist.Id)!, added, existing, missing);   // いま作ったので必ずある
    }

    /// <summary>書き出す（M3U8、絶対パス）。ライブラリから外された曲は飛ばす。書いた曲数を返す。</summary>
    /// <param name="playlistId">プレイリストの ID</param>
    /// <param name="path">保存先</param>
    public int Export(int playlistId, string path)
    {
        Playlist playlist = _playlists.Get(playlistId) ?? throw new ArgumentException("プレイリストがありません", nameof(playlistId));
        var entries = new List<M3uEntry>();
        foreach (string id in playlist.TrackIds)
        {
            if (_tracks.Get(id) is LibraryTrack t)
            {
                string title = t.Artist.Length > 0 ? $"{t.Artist} - {t.Title}" : t.Title;
                entries.Add(new M3uEntry(t.Path, title, (int)Math.Round(t.DurationSec)));
            }
        }

        M3uWriter.WriteFile(path, entries);
        return entries.Count;
    }
}
