using Dj1.Library.Models;

namespace Dj1.Library.Storage;

/// <summary>
/// キュー点（cues.json、F-19 のホットキュー・メモリーキュー）。デッキの画面が曲を載せたときに読み、置いた・消したときに書く。
/// </summary>
public sealed class CueRepository
{
    /// <summary>ホットキューの数</summary>
    public const int HotCueCount = 8;

    /// <summary>メモリーキューで同じ位置とみなす差（秒）</summary>
    public const double SameMemorySeconds = 0.01;

    private readonly LibraryStore _store;
    private readonly List<CuePoint> _cues;
    private readonly Lock _lock = new();

    // これまでに使った一番大きい ID（消した ID をこの起動の間は使い回さない。元に戻すで同じ ID を戻すため）
    private int _lastId;

    /// <summary>作成する（cues.json を読み込む）。</summary>
    /// <param name="store">保存先</param>
    public CueRepository(LibraryStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _cues = store.Load<CuePoint>(LibraryStore.CuesFile);
        _lastId = _cues.Count == 0 ? 0 : _cues.Max(c => c.Id);
    }

    /// <summary>キュー点が増えた・変わった・消えたとき（曲の ID を渡す）</summary>
    public event EventHandler<string>? Changed;

    /// <summary>曲のキュー点（ホットキューを番号順、続けてメモリーキューを位置の順）。</summary>
    /// <param name="trackId">曲の ID</param>
    public IReadOnlyList<CuePoint> Cues(string trackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        lock (_lock)
        {
            return [.. _cues.Where(c => c.TrackId == trackId).OrderBy(c => c.Kind).ThenBy(c => c.Slot).ThenBy(c => c.PositionSeconds)];
        }
    }

    /// <summary>ホットキューを置く（同じ番号があれば位置を置き換える）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="slot">番号（1〜8）</param>
    /// <param name="seconds">位置（秒、0 以上）</param>
    public CuePoint SetHotCue(string trackId, int slot, double seconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        ArgumentOutOfRangeException.ThrowIfLessThan(slot, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, HotCueCount);
        CheckPosition(seconds);
        CuePoint cue;
        lock (_lock)
        {
            cue = _cues.FirstOrDefault(c => c.TrackId == trackId && c.Kind == CueKind.Hot && c.Slot == slot)
                ?? Add(new CuePoint { TrackId = trackId, Kind = CueKind.Hot, Slot = slot, Color = slot - 1 });
            cue.PositionSeconds = seconds;
        }

        SaveAndNotify(trackId);
        return cue;
    }

    /// <summary>メモリーキューを置く（ほぼ同じ位置に既にあればそれを返し、増やさない）。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="seconds">位置（秒、0 以上）</param>
    public CuePoint AddMemoryCue(string trackId, double seconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        CheckPosition(seconds);
        lock (_lock)
        {
            var same = _cues.FirstOrDefault(c => c.TrackId == trackId && c.Kind == CueKind.Memory && Math.Abs(c.PositionSeconds - seconds) < SameMemorySeconds);
            if (same is not null)
            {
                return same;
            }

            var cue = Add(new CuePoint { TrackId = trackId, Kind = CueKind.Memory, PositionSeconds = seconds });
            SaveAndNotify(trackId);
            return cue;
        }
    }

    /// <summary>キュー点を消す。</summary>
    /// <param name="id">ID</param>
    /// <returns>消した（元に戻すときに <see cref="Restore"/> へ渡す）。無ければ null</returns>
    public CuePoint? Delete(int id)
    {
        CuePoint? cue;
        lock (_lock)
        {
            cue = _cues.FirstOrDefault(c => c.Id == id);
            if (cue is null)
            {
                return null;
            }

            _cues.Remove(cue);
        }

        SaveAndNotify(cue.TrackId);
        return cue;
    }

    /// <summary>消したキュー点を元に戻す（元に戻す F-07 用。同じ ID・同じホットキューの番号があれば置き換える）。</summary>
    /// <param name="cue">消したキュー点</param>
    public void Restore(CuePoint cue)
    {
        ArgumentNullException.ThrowIfNull(cue);
        lock (_lock)
        {
            _cues.RemoveAll(c => c.Id == cue.Id || (cue.Kind == CueKind.Hot && c.TrackId == cue.TrackId && c.Kind == CueKind.Hot && c.Slot == cue.Slot));
            _cues.Add(cue);
            _lastId = Math.Max(_lastId, cue.Id);
        }

        SaveAndNotify(cue.TrackId);
    }

    private static void CheckPosition(double seconds)
    {
        if (!(seconds >= 0) || double.IsInfinity(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "位置は 0 以上にしてください。");
        }
    }

    private CuePoint Add(CuePoint cue)
    {
        cue.Id = ++_lastId;
        _cues.Add(cue);
        return cue;
    }

    private void SaveAndNotify(string trackId)
    {
        List<CuePoint> snapshot;
        lock (_lock)
        {
            snapshot = [.. _cues];
        }

        _store.Save(LibraryStore.CuesFile, snapshot);
        Changed?.Invoke(this, trackId);
    }
}
