namespace Dj1.Engine.Decks;

/// <summary>曲の読み込みの結果の種類。</summary>
public enum LoadStatus
{
    /// <summary>読み込めた</summary>
    Loaded,

    /// <summary>再生中なので読み込まなかった（演奏中の曲が急に止まらないように）</summary>
    Busy,

    /// <summary>読み込めなかった（<see cref="LoadOutcome.Error"/> に理由）</summary>
    Failed,

    /// <summary>次の曲の読み込みが始まったので取りやめた</summary>
    Canceled,
}

/// <summary>曲の読み込みの結果。</summary>
/// <param name="Status">種類</param>
/// <param name="Error">読み込めなかった理由（Failed のときだけ）</param>
public sealed record LoadOutcome(LoadStatus Status, string? Error = null);
