namespace Dj1.Library.Models;

/// <summary>
/// 再生の履歴の 1 件（history.json。詳細設計書 5.1 の HISTORY）。
/// </summary>
public sealed class HistoryEntry
{
    /// <summary>ID（1 から）</summary>
    public int Id { get; set; }

    /// <summary>曲の ID</summary>
    public string TrackId { get; set; } = string.Empty;

    /// <summary>再生した日時</summary>
    public DateTimeOffset PlayedAt { get; set; }

    /// <summary>デッキの番号（1〜4）</summary>
    public int Deck { get; set; }
}
