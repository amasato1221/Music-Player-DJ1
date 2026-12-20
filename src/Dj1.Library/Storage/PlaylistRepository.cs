using Dj1.Library.Models;

namespace Dj1.Library.Storage;

/// <summary>
/// プレイリストとフォルダ（playlists.json）。変更のたびに保存する（F-43）。
/// </summary>
public sealed class PlaylistRepository
{
    /// <summary>名前が空のときのプレイリストの名前</summary>
    public const string DefaultPlaylistName = "新しいプレイリスト";

    /// <summary>名前が空のときのフォルダの名前</summary>
    public const string DefaultFolderName = "新しいフォルダ";

    private readonly LibraryStore _store;
    private readonly List<Playlist> _playlists;
    private readonly Lock _lock = new();

    // これまでに使った一番大きい ID（消した ID をこの起動の間は使い回さない。元に戻すで同じ ID を戻すため）
    private int _lastId;

    /// <summary>作成する（playlists.json を読み込む）。</summary>
    /// <param name="store">保存先</param>
    public PlaylistRepository(LibraryStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _playlists = store.Load<Playlist>(LibraryStore.PlaylistsFile);
        _lastId = _playlists.Count == 0 ? 0 : _playlists.Max(p => p.Id);
    }

    /// <summary>プレイリストが変わったとき</summary>
    public event EventHandler? Changed;

    /// <summary>すべて（その時点の写し）</summary>
    public IReadOnlyList<Playlist> All
    {
        get
        {
            lock (_lock)
            {
                return [.. _playlists];
            }
        }
    }

    /// <summary>ID で探す（なければ null）。</summary>
    /// <param name="id">ID</param>
    public Playlist? Get(int id)
    {
        lock (_lock)
        {
            return _playlists.Find(p => p.Id == id);
        }
    }

    /// <summary>フォルダの中身（null なら一番上）。フォルダを先に、それぞれ名前順。</summary>
    /// <param name="parentId">フォルダの ID</param>
    public IReadOnlyList<Playlist> Children(int? parentId)
    {
        lock (_lock)
        {
            return [.. _playlists
                .Where(p => p.ParentId == parentId)
                .OrderByDescending(p => p.IsFolder)
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    /// <summary>プレイリストを作る。</summary>
    /// <param name="name">名前（空なら「新しいプレイリスト」）</param>
    /// <param name="parentId">入れるフォルダ（null なら一番上）</param>
    /// <param name="source">作った元（PlaylistSources）</param>
    public Playlist CreatePlaylist(string? name, int? parentId = null, string source = PlaylistSources.Dj1)
        => Create(name, parentId, isFolder: false, source, DefaultPlaylistName);

    /// <summary>フォルダを作る。</summary>
    /// <param name="name">名前（空なら「新しいフォルダ」）</param>
    /// <param name="parentId">入れるフォルダ（null なら一番上）</param>
    public Playlist CreateFolder(string? name, int? parentId = null)
        => Create(name, parentId, isFolder: true, PlaylistSources.Dj1, DefaultFolderName);

    /// <summary>名前を変える（空の名前は受け付けない）。</summary>
    /// <param name="id">ID</param>
    /// <param name="name">新しい名前</param>
    public bool Rename(int id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return Modify(id, p =>
        {
            p.Name = name.Trim();
            return true;
        });
    }

    /// <summary>消す。フォルダなら中身もまとめて消す（曲ファイル・ライブラリの曲は消さない）。</summary>
    /// <param name="id">ID</param>
    public bool Delete(int id)
    {
        lock (_lock)
        {
            if (_playlists.Find(p => p.Id == id) is null)
            {
                return false;
            }

            var remove = new HashSet<int> { id };
            CollectDescendants(id, remove);
            _playlists.RemoveAll(p => remove.Contains(p.Id));
        }

        Flush();
        return true;
    }

    /// <summary>別のフォルダへ移す。自分自身や自分の中のフォルダへは移せない。</summary>
    /// <param name="id">ID</param>
    /// <param name="newParentId">移す先のフォルダ（null なら一番上）</param>
    public bool Move(int id, int? newParentId)
    {
        lock (_lock)
        {
            Playlist? item = _playlists.Find(p => p.Id == id);
            if (item is null || !IsValidParent(newParentId))
            {
                return false;
            }

            if (newParentId is int target)
            {
                var inside = new HashSet<int> { id };
                CollectDescendants(id, inside);
                if (inside.Contains(target))
                {
                    return false;
                }
            }

            item.ParentId = newParentId;
        }

        Flush();
        return true;
    }

    /// <summary>曲を加える（index が null か範囲外なら最後）。フォルダには加えられない。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="trackIds">曲の ID</param>
    /// <param name="index">入れる位置</param>
    public bool AddTracks(int id, IEnumerable<string> trackIds, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        List<string> ids = [.. trackIds];
        return Modify(id, p =>
        {
            if (p.IsFolder || ids.Count == 0)
            {
                return false;
            }

            int at = index is int i && i >= 0 && i <= p.TrackIds.Count ? i : p.TrackIds.Count;
            p.TrackIds.InsertRange(at, ids);
            return true;
        });
    }

    /// <summary>指定した位置の曲を外す。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="index">位置</param>
    public bool RemoveAt(int id, int index) => Modify(id, p =>
    {
        if (index < 0 || index >= p.TrackIds.Count)
        {
            return false;
        }

        p.TrackIds.RemoveAt(index);
        return true;
    });

    /// <summary>曲の並びを変える（from の曲を to の位置へ）。</summary>
    /// <param name="id">プレイリストの ID</param>
    /// <param name="from">元の位置</param>
    /// <param name="to">新しい位置</param>
    public bool MoveTrack(int id, int from, int to) => Modify(id, p =>
    {
        int count = p.TrackIds.Count;
        if (from < 0 || from >= count || to < 0 || to >= count || from == to)
        {
            return false;
        }

        string track = p.TrackIds[from];
        p.TrackIds.RemoveAt(from);
        p.TrackIds.Insert(to, track);
        return true;
    });

    /// <summary>ライブラリから外した曲を、すべてのプレイリストから外す。外した数を返す。</summary>
    /// <param name="trackId">曲の ID</param>
    public int RemoveTrackEverywhere(string trackId)
    {
        int removed = 0;
        lock (_lock)
        {
            foreach (Playlist p in _playlists)
            {
                removed += p.TrackIds.RemoveAll(t => t == trackId);
            }
        }

        if (removed > 0)
        {
            Flush();
        }

        return removed;
    }

    /// <summary>プレイリスト（フォルダなら中身も）の写し。元に戻す用に消す前に取っておく。なければ空。</summary>
    /// <param name="id">ID</param>
    public IReadOnlyList<Playlist> CopySubtree(int id)
    {
        lock (_lock)
        {
            if (_playlists.Find(p => p.Id == id) is null)
            {
                return [];
            }

            var ids = new HashSet<int> { id };
            CollectDescendants(id, ids);
            return [.. _playlists.Where(p => ids.Contains(p.Id)).Select(p => p.Copy())];
        }
    }

    /// <summary>
    /// 消したプレイリスト・フォルダを元に戻す（元に戻す F-07 用）。同じ ID が既にあるものは戻さない。
    /// </summary>
    /// <param name="items">消す前に <see cref="CopySubtree"/> で取った写し</param>
    /// <returns>戻した数</returns>
    public int Restore(IEnumerable<Playlist> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        int restored = 0;
        lock (_lock)
        {
            foreach (Playlist item in items)
            {
                if (_playlists.Exists(p => p.Id == item.Id))
                {
                    continue;
                }

                _playlists.Add(item.Copy());
                _lastId = Math.Max(_lastId, item.Id);
                restored++;
            }
        }

        if (restored > 0)
        {
            Flush();
        }

        return restored;
    }

    /// <summary>曲が入っているプレイリストと位置（プレイリストの ID の順、位置の小さい順）。</summary>
    /// <param name="trackId">曲の ID</param>
    public IReadOnlyList<(int PlaylistId, int Index)> FindTrack(string trackId)
    {
        lock (_lock)
        {
            var found = new List<(int, int)>();
            foreach (Playlist p in _playlists.OrderBy(p => p.Id))
            {
                for (int i = 0; i < p.TrackIds.Count; i++)
                {
                    if (p.TrackIds[i] == trackId)
                    {
                        found.Add((p.Id, i));
                    }
                }
            }

            return found;
        }
    }

    private Playlist Create(string? name, int? parentId, bool isFolder, string source, string fallback)
    {
        Playlist item;
        lock (_lock)
        {
            if (!IsValidParent(parentId))
            {
                throw new ArgumentException("入れる先はフォルダでなければなりません", nameof(parentId));
            }

            item = new Playlist
            {
                Id = ++_lastId,
                ParentId = parentId,
                Name = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim(),
                IsFolder = isFolder,
                Source = source,
            };
            _playlists.Add(item);
        }

        Flush();
        return item;
    }

    // 呼び出し側で _lock を取っていること
    private bool IsValidParent(int? parentId)
        => parentId is not int id || _playlists.Find(p => p.Id == id) is { IsFolder: true };

    // 呼び出し側で _lock を取っていること
    private void CollectDescendants(int id, HashSet<int> into)
    {
        // 壊れたファイルで親子が輪になっていても止まるように、一度入れたものはたどらない
        foreach (Playlist child in _playlists)
        {
            if (child.ParentId == id && into.Add(child.Id))
            {
                CollectDescendants(child.Id, into);
            }
        }
    }

    private bool Modify(int id, Func<Playlist, bool> change)
    {
        lock (_lock)
        {
            Playlist? item = _playlists.Find(p => p.Id == id);
            if (item is null || !change(item))
            {
                return false;
            }
        }

        Flush();
        return true;
    }

    private void Flush()
    {
        _store.Save(LibraryStore.PlaylistsFile, All);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
