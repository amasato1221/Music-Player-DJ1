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

    /// <summary>
    /// 解析の結果（BPM・キー）を入れる。解析の部品（Dj1.Analysis）が呼ぶ。
    /// 手直しした項目（BPM と拍の位置・キー）は上書きしない（F-47）。
    /// </summary>
    /// <param name="id">曲の ID</param>
    /// <param name="bpm">BPM（不明なら null）</param>
    /// <param name="key">キー（不明なら null）</param>
    public bool SetAnalysis(string id, double? bpm, string? key) => Modify(id, t =>
    {
        if (!t.BeatGridEdited)
        {
            t.Bpm = bpm;
        }

        if (!t.KeyEdited)
        {
            t.Key = string.IsNullOrWhiteSpace(key) ? null : key;
        }
    });

    /// <summary>手直しできる項目を読む（なければ null）。</summary>
    /// <param name="id">曲の ID</param>
    public TrackInfo? GetInfo(string id)
    {
        lock (_lock)
        {
            LibraryTrack? track = _tracks.Find(t => t.Id == id);
            return track is null ? null : TrackInfo.From(track);
        }
    }

    /// <summary>
    /// 手直しできる項目をまとめて書き換える（曲の情報の画面・元に戻す。F-47）。
    /// - 曲名が空ならファイル名（拡張子なし）にする。文字は前後の空白を除く
    /// - 評価は 0〜5 に収める
    /// - BPM と拍の位置を手直ししたときは、BPM は 30〜300（小数 2 桁に丸める）、最初の拍は 0 以上（null なら 0）でなければならない
    /// - 手直ししていないときは、最初の拍の位置は持たない（解析側の値を使う）
    /// </summary>
    /// <param name="id">曲の ID</param>
    /// <param name="info">新しい値</param>
    /// <returns>書き換えた。曲がなければ false</returns>
    /// <exception cref="ArgumentOutOfRangeException">手直しした BPM・最初の拍が範囲の外</exception>
    public bool SetInfo(string id, TrackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        double? bpm = info.Bpm;
        double? firstBeat = null;
        if (info.BeatGridEdited)
        {
            if (bpm is not double b || !TrackInfo.IsValidBpm(b))
            {
                throw new ArgumentOutOfRangeException(nameof(info), bpm, $"BPM は {TrackInfo.MinBpm}〜{TrackInfo.MaxBpm} にしてください。");
            }

            double first = info.FirstBeatSec ?? 0;
            if (!(first >= 0) || double.IsInfinity(first))
            {
                throw new ArgumentOutOfRangeException(nameof(info), info.FirstBeatSec, "最初の拍の位置は 0 以上にしてください。");
            }

            bpm = Math.Round(b, 2, MidpointRounding.AwayFromZero);
            firstBeat = first;
        }

        return Modify(id, t =>
        {
            t.Title = string.IsNullOrWhiteSpace(info.Title) ? Path.GetFileNameWithoutExtension(t.Path) : info.Title.Trim();
            t.Artist = info.Artist?.Trim() ?? string.Empty;
            t.Album = info.Album?.Trim() ?? string.Empty;
            t.Genre = info.Genre?.Trim() ?? string.Empty;
            t.Rating = Math.Clamp(info.Rating, 0, 5);
            t.Bpm = bpm;
            t.FirstBeatSec = firstBeat;
            t.BeatGridEdited = info.BeatGridEdited;
            t.Key = string.IsNullOrWhiteSpace(info.Key) ? null : info.Key.Trim();
            t.KeyEdited = info.KeyEdited;
        });
    }

    /// <summary>
    /// 曲をライブラリから外す（曲ファイルは消さない）。
    /// ジャケット画像は元に戻せるようにすぐには消さず、<see cref="MusicLibrary.DeleteUnusedArtwork"/>（起動時・終了時）で消す。
    /// </summary>
    /// <param name="id">曲の ID</param>
    public bool Remove(string id)
    {
        lock (_lock)
        {
            if (_tracks.RemoveAll(t => t.Id == id) == 0)
            {
                return false;
            }
        }

        Commit();
        return true;
    }

    /// <summary>
    /// 外した曲を元に戻す（元に戻す F-07 用）。同じ ID か同じ場所の曲が既にあれば何もしない。
    /// </summary>
    /// <param name="track">外した曲（<see cref="Remove"/> の前に写しておいたもの）</param>
    /// <param name="index">戻す位置（範囲外なら最後）</param>
    /// <returns>戻した</returns>
    public bool Restore(LibraryTrack track, int index)
    {
        ArgumentNullException.ThrowIfNull(track);
        lock (_lock)
        {
            if (_tracks.Exists(t => t.Id == track.Id || string.Equals(t.Path, track.Path, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _tracks.Insert(index >= 0 && index <= _tracks.Count ? index : _tracks.Count, track);
        }

        Commit();
        return true;
    }

    /// <summary>曲の並びの中の位置（なければ -1）。</summary>
    /// <param name="id">曲の ID</param>
    public int IndexOf(string id)
    {
        lock (_lock)
        {
            return _tracks.FindIndex(t => t.Id == id);
        }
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
