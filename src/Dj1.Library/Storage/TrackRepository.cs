using Dj1.Library.Models;
using Dj1.Library.Scanning;

namespace Dj1.Library.Storage;

/// <summary>
/// 曲の一覧（tracks.json）。変更のたびに保存する。まとめて変えるときは <see cref="Defer"/> で保存を最後の 1 回にする。
/// 曲の同一判定は場所（大文字・小文字は区別しない。Windows・Mac の標準のディスクに合わせる）。
/// </summary>
public sealed class TrackRepository
{
    /// <summary>場所が変わった曲を探すときに許す長さの差（秒、詳細設計書 5.1）</summary>
    public const double RelocateToleranceSec = 0.5;

    private readonly LibraryStore _store;
    private readonly TimeProvider _time;
    private readonly List<LibraryTrack> _tracks;
    private readonly Lock _lock = new();
    private int _deferDepth;
    private bool _dirty;

    /// <summary>作成する（tracks.json を読み込む）。</summary>
    /// <param name="store">保存先</param>
    /// <param name="time">時刻（テストで差し替える）</param>
    public TrackRepository(LibraryStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _tracks = store.Load<LibraryTrack>(LibraryStore.TracksFile);
    }

    /// <summary>曲が増えた・減った・変わったとき（どのスレッドからも起きる）</summary>
    public event EventHandler? Changed;

    /// <summary>全曲（その時点の写し）</summary>
    public IReadOnlyList<LibraryTrack> All
    {
        get
        {
            lock (_lock)
            {
                return [.. _tracks];
            }
        }
    }

    /// <summary>ID で探す（なければ null）。</summary>
    /// <param name="id">曲の ID</param>
    public LibraryTrack? Get(string id)
    {
        lock (_lock)
        {
            return _tracks.Find(t => t.Id == id);
        }
    }

    /// <summary>場所で探す（なければ null）。</summary>
    /// <param name="path">曲ファイルの場所</param>
    public LibraryTrack? FindByPath(string path)
    {
        string full = Path.GetFullPath(path);
        lock (_lock)
        {
            return _tracks.Find(t => string.Equals(t.Path, full, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// 見つからない曲の中から、曲名が同じで長さの差が 0.5 秒以内のものを探す（場所が変わった曲の探し直し）。
    /// </summary>
    /// <param name="title">曲名</param>
    /// <param name="durationSec">長さ（秒）</param>
    public LibraryTrack? FindRelocated(string title, double durationSec)
    {
        lock (_lock)
        {
            return _tracks.Find(t => t.Missing
                && string.Equals(t.Title, title, StringComparison.OrdinalIgnoreCase)
                && Math.Abs(t.DurationSec - durationSec) <= RelocateToleranceSec);
        }
    }

    /// <summary>
    /// 曲を加える（同じ場所の曲が既にあればそれを返す）。ジャケットがあれば保存する。
    /// </summary>
    /// <param name="path">曲ファイルの場所</param>
    /// <param name="tags">タグ</param>
    /// <param name="source">入り口（TrackSources）</param>
    public LibraryTrack Add(string path, TrackTags tags, string source)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        LibraryTrack? existing = FindByPath(path);
        if (existing is not null)
        {
            return existing;
        }

        var track = new LibraryTrack
        {
            Id = Guid.NewGuid().ToString("D"),
            Path = Path.GetFullPath(path),
            Title = tags.Title,
            Artist = tags.Artist,
            Album = tags.Album,
            Genre = tags.Genre,
            DurationSec = tags.DurationSec,
            Source = source,
            AddedAt = _time.GetUtcNow(),
        };
        if (tags.Artwork is not null)
        {
            track.ArtworkFile = _store.SaveArtwork(track.Id, tags.Artwork, tags.ArtworkMimeType);
        }

        lock (_lock)
        {
            _tracks.Add(track);
        }

        Commit();
        return track;
    }

    /// <summary>曲の場所を変える（場所が変わった曲を見つけたとき）。見つからない印も外す。</summary>
    /// <param name="id">曲の ID</param>
    /// <param name="newPath">新しい場所</param>
    public bool Relocate(string id, string newPath) => Modify(id, t =>
    {
        t.Path = Path.GetFullPath(newPath);
        t.Missing = false;
    });

    /// <summary>見つからない印を付ける・外す。</summary>
    /// <param name="id">曲の ID</param>
    /// <param name="missing">見つからないか</param>
    public bool SetMissing(string id, bool missing) => Modify(id, t => t.Missing = missing);

    /// <summary>評価を変える（0〜5 に収める）。</summary>
    /// <param name="id">曲の ID</param>
    /// <param name="rating">評価</param>
    public bool SetRating(string id, int rating) => Modify(id, t => t.Rating = Math.Clamp(rating, 0, 5));

    /// <summary>解析の結果（BPM・キー）を入れる。解析の部品（Dj1.Analysis）が呼ぶ。</summary>
    /// <param name="id">曲の ID</param>
    /// <param name="bpm">BPM（不明なら null）</param>
    /// <param name="key">キー（不明なら null）</param>
    public bool SetAnalysis(string id, double? bpm, string? key) => Modify(id, t =>
    {
        t.Bpm = bpm;
        t.Key = string.IsNullOrWhiteSpace(key) ? null : key;
    });

    /// <summary>曲をライブラリから外す（曲ファイルは消さない。ジャケット画像は消す）。</summary>
    /// <param name="id">曲の ID</param>
    public bool Remove(string id)
    {
        LibraryTrack? track;
        lock (_lock)
        {
            track = _tracks.Find(t => t.Id == id);
            if (track is null)
            {
                return false;
            }

            _tracks.Remove(track);
        }

        _store.DeleteArtwork(track.ArtworkFile);
        Commit();
        return true;
    }

    /// <summary>
    /// 保存を後回しにする。戻り値を Dispose したとき、変更があれば 1 回だけ保存する（入れ子にしてよい）。
    /// </summary>
    public IDisposable Defer()
    {
        lock (_lock)
        {
            _deferDepth++;
        }

        return new DeferScope(this);
    }

    private bool Modify(string id, Action<LibraryTrack> change)
    {
        lock (_lock)
        {
            LibraryTrack? track = _tracks.Find(t => t.Id == id);
            if (track is null)
            {
                return false;
            }

            change(track);
        }

        Commit();
        return true;
    }

    private void Commit()
    {
        lock (_lock)
        {
            if (_deferDepth > 0)
            {
                _dirty = true;
                return;
            }
        }

        Flush();
    }

    private void EndDefer()
    {
        bool save;
        lock (_lock)
        {
            _deferDepth--;
            save = _deferDepth == 0 && _dirty;
            if (save)
            {
                _dirty = false;
            }
        }

        if (save)
        {
            Flush();
        }
    }

    private void Flush()
    {
        _store.Save(LibraryStore.TracksFile, All);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class DeferScope(TrackRepository owner) : IDisposable
    {
        private TrackRepository? _owner = owner;

        public void Dispose()
        {
            // 二重に Dispose しても 1 回分だけ戻す
            Interlocked.Exchange(ref _owner, null)?.EndDefer();
        }
    }
}
