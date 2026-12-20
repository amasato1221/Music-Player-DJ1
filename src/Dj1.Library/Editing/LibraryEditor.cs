using Dj1.Library.Models;
using MusicSoftware.Core.Editing;

namespace Dj1.Library.Editing;

/// <summary>
/// ライブラリの編集を、元に戻せる形で行う入り口（F-07・F-47、詳細設計書 5.4）。
/// 履歴は P1 の <see cref="UndoHistory"/> を使い、100 回まで・アプリを閉じると消える。
/// 対象: 曲の情報の手直し・評価・手直しを消す・プレイリストの作成/名前変更/削除/移動/曲の追加/外す/並べ替え・ライブラリから外す・キュー点の削除。
/// 対象外: 演奏の操作・フォルダの取り込み・プレイリストの読み込み（これらは履歴に積まない）。
/// 画面のスレッドから呼ぶ。
/// </summary>
public sealed class LibraryEditor
{
    /// <summary>覚えておく操作の数</summary>
    public const int HistoryLimit = 100;

    /// <summary>操作の名前: 曲の情報の変更</summary>
    public const string EditTrackName = "曲の情報の変更";

    /// <summary>操作の名前: 評価の変更</summary>
    public const string RatingName = "評価の変更";

    /// <summary>操作の名前: 手直しを消す</summary>
    public const string ResetEditsName = "手直しを消す";

    /// <summary>操作の名前: プレイリストの作成</summary>
    public const string CreatePlaylistName = "プレイリストの作成";

    /// <summary>操作の名前: フォルダの作成</summary>
    public const string CreateFolderName = "フォルダの作成";

    /// <summary>操作の名前: 名前の変更</summary>
    public const string RenameName = "名前の変更";

    /// <summary>操作の名前: プレイリストの削除</summary>
    public const string DeletePlaylistName = "プレイリストの削除";

    /// <summary>操作の名前: フォルダへの移動</summary>
    public const string MovePlaylistName = "フォルダへの移動";

    /// <summary>操作の名前: プレイリストへの追加</summary>
    public const string AddToPlaylistName = "プレイリストへの追加";

    /// <summary>操作の名前: プレイリストから外す</summary>
    public const string RemoveFromPlaylistName = "プレイリストから外す";

    /// <summary>操作の名前: 曲の並べ替え</summary>
    public const string MoveInPlaylistName = "曲の並べ替え";

    /// <summary>操作の名前: ライブラリから外す</summary>
    public const string RemoveTracksName = "ライブラリから外す";

    /// <summary>操作の名前: キュー点の削除</summary>
    public const string DeleteCueName = "キュー点の削除";

    private readonly MusicLibrary _library;

    /// <summary>作成する。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="time">時刻（テストで差し替える）</param>
    public LibraryEditor(MusicLibrary library, TimeProvider? time = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));

        // 同じ種類の操作を時間でまとめることはしない（1 操作 = 1 回の元に戻す）
        History = new UndoHistory(HistoryLimit, time) { MergeWindow = TimeSpan.Zero };
    }

    /// <summary>履歴</summary>
    public UndoHistory History { get; }

    /// <summary>元に戻せるか</summary>
    public bool CanUndo => History.CanUndo;

    /// <summary>やり直せるか</summary>
    public bool CanRedo => History.CanRedo;

    /// <summary>次に元に戻す操作の名前（なければ null）</summary>
    public string? UndoName => History.UndoName;

    /// <summary>次にやり直す操作の名前（なければ null）</summary>
    public string? RedoName => History.RedoName;

    /// <summary>元に戻す（戻すものがなければ false）。</summary>
    public bool Undo() => History.Undo();

    /// <summary>やり直す（やり直すものがなければ false）。</summary>
    public bool Redo() => History.Redo();

    /// <summary>曲の情報を手直しする（変わらなければ履歴に積まない）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="info">新しい値</param>
    /// <returns>変えた。曲がない・何も変わらないなら false</returns>
    /// <exception cref="ArgumentOutOfRangeException">手直しした BPM・最初の拍が範囲の外</exception>
    public bool EditTrack(string trackId, TrackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return ChangeInfo(EditTrackName, trackId, _ => info);
    }

    /// <summary>評価を変える（0〜5 に収める。変わらなければ履歴に積まない）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="rating">評価</param>
    public bool SetRating(string trackId, int rating)
        => ChangeInfo(RatingName, trackId, before => before with { Rating = rating });

    /// <summary>
    /// BPM・拍の位置・キーの手直しを消す（右クリックの「解析し直す」の前に呼ぶ）。値はそのままで、次の解析の結果で上書きされるようになる。
    /// </summary>
    /// <param name="trackId">曲の ID</param>
    /// <returns>消した。曲がない・手直ししていないなら false</returns>
    public bool ResetEdits(string trackId)
        => ChangeInfo(ResetEditsName, trackId, before => before with { FirstBeatSec = null, BeatGridEdited = false, KeyEdited = false });

    /// <summary>プレイリストを作る。</summary>
    /// <param name="name">名前（空なら「新しいプレイリスト」）</param>
    /// <param name="parentId">入れるフォルダ（null なら一番上）</param>
    public Playlist CreatePlaylist(string? name, int? parentId = null)
        => Create(CreatePlaylistName, () => _library.Playlists.CreatePlaylist(name, parentId));

    /// <summary>フォルダを作る。</summary>
    /// <param name="name">名前（空なら「新しいフォルダ」）</param>
    /// <param name="parentId">入れるフォルダ（null なら一番上）</param>
    public Playlist CreateFolder(string? name, int? parentId = null)
        => Create(CreateFolderName, () => _library.Playlists.CreateFolder(name, parentId));

    /// <summary>プレイリスト・フォルダの名前を変える（空の名前・同じ名前は何もしない）。</summary>
    /// <param name="id">ID</param>
    /// <param name="name">新しい名前</param>
    public bool RenamePlaylist(int id, string? name)
    {
        string? before = _library.Playlists.Get(id)?.Name;
        if (before is null || string.IsNullOrWhiteSpace(name) || before == name.Trim() || !_library.Playlists.Rename(id, name))
        {
            return false;
        }

        string after = _library.Playlists.Get(id)!.Name;
        Record(RenameName, () => _library.Playlists.Rename(id, after), () => _library.Playlists.Rename(id, before));
        return true;
    }

    /// <summary>プレイリストを消す（フォルダなら中身も）。</summary>
    /// <param name="id">ID</param>
    public bool DeletePlaylist(int id)
    {
        IReadOnlyList<Playlist> removed = _library.Playlists.CopySubtree(id);
        if (!_library.Playlists.Delete(id))
        {
            return false;
        }

        Record(DeletePlaylistName, () => _library.Playlists.Delete(id), () => _library.Playlists.Restore(removed));
        return true;
    }

    /// <summary>プレイリスト・フォルダを別のフォルダへ移す（同じ所なら何もしない）。</summary>
    /// <param name="id">ID</param>
    /// <param name="newParentId">移す先のフォルダ（null なら一番上）</param>
    public bool MovePlaylist(int id, int? newParentId)
    {
        Playlist? item = _library.Playlists.Get(id);
        if (item is null || item.ParentId == newParentId)
        {
            return false;
        }

        int? before = item.ParentId;
        if (!_library.Playlists.Move(id, newParentId))
        {
            return false;
        }

        Record(MovePlaylistName, () => _library.Playlists.Move(id, newParentId), () => _library.Playlists.Move(id, before));
        return true;
    }

    /// <summary>プレイリストに曲を加える（index が null か範囲外なら最後）。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="trackIds">曲の ID</param>
    /// <param name="index">入れる位置</param>
    public bool AddToPlaylist(int id, IEnumerable<string> trackIds, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        List<string> ids = [.. trackIds];
        Playlist? item = _library.Playlists.Get(id);
        if (item is null)
        {
            return false;
        }

        int count = item.TrackIds.Count;
        int at = index is int i && i >= 0 && i <= count ? i : count;
        if (!_library.Playlists.AddTracks(id, ids, at))
        {
            return false;
        }

        Record(
            AddToPlaylistName,
            () => _library.Playlists.AddTracks(id, ids, at),
            () =>
            {
                for (int n = 0; n < ids.Count; n++)
                {
                    _library.Playlists.RemoveAt(id, at);
                }
            });
        return true;
    }

    /// <summary>プレイリストの指定した位置の曲を外す。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="index">位置</param>
    public bool RemoveFromPlaylist(int id, int index)
    {
        Playlist? item = _library.Playlists.Get(id);
        if (item is null || index < 0 || index >= item.TrackIds.Count)
        {
            return false;
        }

        string trackId = item.TrackIds[index];
        _library.Playlists.RemoveAt(id, index);
        Record(RemoveFromPlaylistName, () => _library.Playlists.RemoveAt(id, index), () => _library.Playlists.AddTracks(id, [trackId], index));
        return true;
    }

    /// <summary>プレイリストの曲の並びを変える（from の曲を to の位置へ）。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="from">元の位置</param>
    /// <param name="to">新しい位置</param>
    public bool MoveInPlaylist(int id, int from, int to)
    {
        if (!_library.Playlists.MoveTrack(id, from, to))
        {
            return false;
        }

        Record(MoveInPlaylistName, () => _library.Playlists.MoveTrack(id, from, to), () => _library.Playlists.MoveTrack(id, to, from));
        return true;
    }

    /// <summary>
    /// 曲をライブラリから外す（すべてのプレイリストからも外す。曲ファイルは消さない）。複数でも 1 回の元に戻すで戻る。
    /// </summary>
    /// <param name="trackIds">曲の ID</param>
    /// <returns>外した数</returns>
    public int RemoveTracks(IEnumerable<string> trackIds)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        int removed = 0;
        using (History.BeginGroup(RemoveTracksName))
        using (_library.Tracks.Defer())
        {
            foreach (string id in trackIds.Distinct().ToList())
            {
                if (RemoveTrack(id))
                {
                    removed++;
                }
            }
        }

        return removed;
    }

    /// <summary>キュー点を消す。</summary>
    /// <param name="cueId">キュー点の ID</param>
    /// <returns>消したキュー点（なければ null）</returns>
    public CuePoint? DeleteCue(int cueId)
    {
        CuePoint? deleted = _library.Cues.Delete(cueId);
        if (deleted is null)
        {
            return null;
        }

        CuePoint saved = CopyCue(deleted);
        Record(DeleteCueName, () => _library.Cues.Delete(saved.Id), () => _library.Cues.Restore(CopyCue(saved)));
        return deleted;
    }

    private static CuePoint CopyCue(CuePoint cue) => new()
    {
        Id = cue.Id,
        TrackId = cue.TrackId,
        Kind = cue.Kind,
        Slot = cue.Slot,
        PositionSeconds = cue.PositionSeconds,
        Color = cue.Color,
    };

    private bool RemoveTrack(string trackId)
    {
        LibraryTrack? track = _library.Tracks.Get(trackId);
        if (track is null)
        {
            return false;
        }

        LibraryTrack saved = track.Copy();
        int index = _library.Tracks.IndexOf(trackId);
        IReadOnlyList<(int PlaylistId, int Index)> places = _library.Playlists.FindTrack(trackId);
        StemSet? stems = _library.Stems.Get(trackId);   // パートの組（v0.7）も一緒に外れるので覚えておく
        _library.RemoveTrack(trackId);
        Record(
            RemoveTracksName,
            () => _library.RemoveTrack(trackId),
            () =>
            {
                _library.Tracks.Restore(saved.Copy(), index);

                // 位置の小さい順に入れ直すと、元の位置に戻る
                foreach ((int playlistId, int at) in places)
                {
                    _library.Playlists.AddTracks(playlistId, [trackId], at);
                }

                if (stems is not null)
                {
                    _library.Stems.Set(stems);
                }
            });
        return true;
    }

    private bool ChangeInfo(string name, string trackId, Func<TrackInfo, TrackInfo> change)
    {
        TrackInfo? before = _library.Tracks.GetInfo(trackId);
        if (before is null)
        {
            return false;
        }

        _library.Tracks.SetInfo(trackId, change(before));
        TrackInfo after = _library.Tracks.GetInfo(trackId)!;
        if (after == before)
        {
            return false;
        }

        Record(name, () => _library.Tracks.SetInfo(trackId, after), () => _library.Tracks.SetInfo(trackId, before));
        return true;
    }

    private Playlist Create(string name, Func<Playlist> create)
    {
        Playlist created = create();
        IReadOnlyList<Playlist> saved = [created.Copy()];
        Record(name, () => _library.Playlists.Restore(saved), () => _library.Playlists.Delete(created.Id));
        return created;
    }

    private void Record(string name, Action redo, Action undo) => History.Record(new DelegateEditCommand(name, redo, undo));
}
