namespace Dj1.Library.Models;

/// <summary>キュー点の種類</summary>
public enum CueKind
{
    /// <summary>ホットキュー（1〜8 の番号付き。押すとその位置から再生）</summary>
    Hot,

    /// <summary>メモリーキュー（番号なし。前後のキュー点へ移る目印）</summary>
    Memory,
}

/// <summary>
/// 曲のキュー点の 1 件（cues.json。詳細設計書 5.1 の CUE_POINT）。ループのキュー点は後の版。
/// </summary>
public sealed class CuePoint
{
    /// <summary>ID（1 から）</summary>
    public int Id { get; set; }

    /// <summary>曲の ID</summary>
    public string TrackId { get; set; } = string.Empty;

    /// <summary>種類</summary>
    public CueKind Kind { get; set; }

    /// <summary>ホットキューの番号（1〜8。メモリーキューは 0）</summary>
    public int Slot { get; set; }

    /// <summary>位置（秒）</summary>
    public double PositionSeconds { get; set; }

    /// <summary>色の番号（0〜7。ホットキューは番号ごとの色）</summary>
    public int Color { get; set; }
}
