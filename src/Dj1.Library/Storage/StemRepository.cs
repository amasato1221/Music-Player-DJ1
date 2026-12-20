using Dj1.Library.Models;

namespace Dj1.Library.Storage;

/// <summary>
/// パートの組（stems.json、v0.7 の F-22・F-51・F-52）。1 曲に 1 組。曲をライブラリから外したときは組も外す（ファイルは消さない）。
/// </summary>
public sealed class StemRepository
{
    private readonly LibraryStore _store;
    private readonly List<StemSet> _sets;
    private readonly Lock _lock = new();

    /// <summary>作成する（stems.json を読み込む）。</summary>
    /// <param name="store">保存先</param>
    public StemRepository(LibraryStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _sets = store.Load<StemSet>(LibraryStore.StemsFile);
    }

    /// <summary>組が増えた・変わった・消えたとき（曲の ID を渡す）</summary>
    public event EventHandler<string>? Changed;

    /// <summary>すべての組</summary>
    public IReadOnlyList<StemSet> All
    {
        get
        {
            lock (_lock)
            {
                return [.. _sets];
            }
        }
    }

    /// <summary>曲の組（無ければ null）。</summary>
    /// <param name="trackId">曲の ID</param>
    public StemSet? Get(string trackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        lock (_lock)
        {
            return _sets.FirstOrDefault(s => s.TrackId == trackId);
        }
    }

    /// <summary>曲に組があるか。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool Has(string trackId) => Get(trackId) is not null;

    /// <summary>組を入れる（同じ曲の組があれば置き換える）。</summary>
    /// <param name="set">組（曲の ID とパートが 1 つ以上要る）</param>
    public void Set(StemSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentException.ThrowIfNullOrWhiteSpace(set.TrackId);
        if (set.Parts.Count == 0)
        {
            throw new ArgumentException("パートが 1 つもありません。", nameof(set));
        }

        lock (_lock)
        {
            _sets.RemoveAll(s => s.TrackId == set.TrackId);
            _sets.Add(set);
        }

        SaveAndNotify(set.TrackId);
    }

    /// <summary>組を外す（ファイルは消さない）。外したら true。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool Remove(string trackId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        lock (_lock)
        {
            if (_sets.RemoveAll(s => s.TrackId == trackId) == 0)
            {
                return false;
            }
        }

        SaveAndNotify(trackId);
        return true;
    }

    private void SaveAndNotify(string trackId)
    {
        List<StemSet> snapshot;
        lock (_lock)
        {
            snapshot = [.. _sets];
        }

        _store.Save(LibraryStore.StemsFile, snapshot);
        Changed?.Invoke(this, trackId);
    }
}
