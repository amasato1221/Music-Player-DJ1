namespace Dj1.Analysis.Models;

/// <summary>
/// 拍の線（一定テンポ。最初の拍の位置＋BPM。詳細設計書 4.2）。
/// </summary>
public sealed record BeatGrid
{
    /// <summary>作成する。</summary>
    /// <param name="bpm">BPM（0 より大きい）</param>
    /// <param name="firstBeatSeconds">最初の拍の位置（秒、0 以上）</param>
    public BeatGrid(double bpm, double firstBeatSeconds)
    {
        if (!(bpm > 0) || double.IsInfinity(bpm))
        {
            throw new ArgumentOutOfRangeException(nameof(bpm), "BPM は 0 より大きい値にしてください。");
        }

        if (!(firstBeatSeconds >= 0) || double.IsInfinity(firstBeatSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(firstBeatSeconds), "最初の拍の位置は 0 以上にしてください。");
        }

        Bpm = bpm;
        FirstBeatSeconds = firstBeatSeconds;
    }

    /// <summary>BPM</summary>
    public double Bpm { get; }

    /// <summary>最初の拍の位置（秒）</summary>
    public double FirstBeatSeconds { get; }

    /// <summary>1 拍の長さ（秒）</summary>
    public double BeatSeconds => 60.0 / Bpm;

    /// <summary>n 拍目（0 が最初の拍。負の値は最初の拍より前）の位置（秒）。</summary>
    /// <param name="index">拍の番号</param>
    public double TimeOfBeat(long index) => FirstBeatSeconds + index * BeatSeconds;

    /// <summary>指定した位置に一番近い拍の番号。</summary>
    /// <param name="seconds">位置（秒）</param>
    public long NearestBeatIndex(double seconds) => (long)Math.Round((seconds - FirstBeatSeconds) / BeatSeconds, MidpointRounding.AwayFromZero);

    /// <summary>指定した位置に一番近い拍の位置（秒）。</summary>
    /// <param name="seconds">位置（秒）</param>
    public double NearestBeatTime(double seconds) => TimeOfBeat(NearestBeatIndex(seconds));
}
