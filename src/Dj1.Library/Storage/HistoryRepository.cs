using Dj1.Library.Models;

namespace Dj1.Library.Storage;

/// <summary>
/// 再生の履歴（history.json、F-46）。デッキで曲を流し始めたときにデッキ側が <see cref="Record"/> を呼ぶ。
/// 日付は利用者の地域の時刻で分ける。
/// </summary>
public sealed class HistoryRepository
{
    private readonly LibraryStore _store;
    private readonly TimeProvider _time;
    private readonly List<HistoryEntry> _entries;
    private readonly Lock _lock = new();

    /// <summary>作成する（history.json を読み込む）。</summary>
    /// <param name="store">保存先</param>
    /// <param name="time">時刻（テストで差し替える）</param>
    public HistoryRepository(LibraryStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _entries = store.Load<HistoryEntry>(LibraryStore.HistoryFile);
    }

    /// <summary>履歴が増えたとき</summary>
    public event EventHandler? Changed;

    /// <summary>再生したことを記録する。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="deck">デッキの番号（1〜4）</param>
    public HistoryEntry Record(string trackId, int deck)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        ArgumentOutOfRangeException.ThrowIfLessThan(deck, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(deck, 4);
        HistoryEntry entry;
        List<HistoryEntry> snapshot;
        lock (_lock)
        {
            entry = new HistoryEntry
            {
                Id = _entries.Count == 0 ? 1 : _entries.Max(e => e.Id) + 1,
                TrackId = trackId,
                PlayedAt = _time.GetUtcNow(),
                Deck = deck,
            };
            _entries.Add(entry);
            snapshot = [.. _entries];
        }

        _store.Save(LibraryStore.HistoryFile, snapshot);
        Changed?.Invoke(this, EventArgs.Empty);
        return entry;
    }

    /// <summary>履歴のある日（新しい日が先）。</summary>
    public IReadOnlyList<DateOnly> Days()
    {
        lock (_lock)
        {
            return [.. _entries.Select(e => LocalDay(e.PlayedAt)).Distinct().OrderDescending()];
        }
    }

    /// <summary>その日の履歴（再生した順）。</summary>
    /// <param name="day">日付（利用者の地域の時刻）</param>
    public IReadOnlyList<HistoryEntry> ForDay(DateOnly day)
    {
        lock (_lock)
        {
            return [.. _entries.Where(e => LocalDay(e.PlayedAt) == day).OrderBy(e => e.PlayedAt)];
        }
    }

    /// <summary>今日（利用者の地域の時刻）。</summary>
    public DateOnly Today => LocalDay(_time.GetUtcNow());

    private DateOnly LocalDay(DateTimeOffset at)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone).DateTime);
}
