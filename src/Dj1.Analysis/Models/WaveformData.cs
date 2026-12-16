namespace Dj1.Analysis.Models;

/// <summary>
/// 解析済みの波形（低・中・高の 3 帯域の山の高さ。1 秒あたり <see cref="PointsPerSecond"/> 点。詳細設計書 4.1）。
/// 値は 0〜255（255 が音割れの手前の最大）。
/// </summary>
public sealed class WaveformData
{
    /// <summary>1 秒あたりの点の数</summary>
    public const int PointsPerSecond = 150;

    /// <summary>作成する（3 帯域は同じ長さにする）。</summary>
    /// <param name="low">低域（〜200Hz）</param>
    /// <param name="mid">中域（200〜2000Hz）</param>
    /// <param name="high">高域（2000Hz〜）</param>
    public WaveformData(byte[] low, byte[] mid, byte[] high)
    {
        ArgumentNullException.ThrowIfNull(low);
        ArgumentNullException.ThrowIfNull(mid);
        ArgumentNullException.ThrowIfNull(high);
        if (low.Length != mid.Length || low.Length != high.Length)
        {
            throw new ArgumentException("3 帯域の点の数をそろえてください。");
        }

        Low = low;
        Mid = mid;
        High = high;
    }

    /// <summary>空の波形</summary>
    public static WaveformData Empty { get; } = new([], [], []);

    /// <summary>低域</summary>
    public IReadOnlyList<byte> Low { get; }

    /// <summary>中域</summary>
    public IReadOnlyList<byte> Mid { get; }

    /// <summary>高域</summary>
    public IReadOnlyList<byte> High { get; }

    /// <summary>点の数</summary>
    public int Count => Low.Count;

    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => (double)Count / PointsPerSecond;
}
