using Dj1.Library.Models;

namespace Dj1.Library.Editing;

/// <summary>
/// 拍の線（BPM と最初の拍の位置）の手直しの計算（F-47、曲の情報の画面が使う）。
/// 最初の拍の位置は、曲の頭（0 秒）から 1 拍の長さまでの間にそろえる（それより前の拍は曲の外になるため）。
/// </summary>
public static class BeatGridEditing
{
    /// <summary>ずらす量（小）: 1 ミリ秒</summary>
    public const double FineStepSeconds = 0.001;

    /// <summary>ずらす量（大）: 10 ミリ秒</summary>
    public const double CoarseStepSeconds = 0.010;

    /// <summary>
    /// 最初の拍を 0 秒〜1 拍の長さ未満にそろえる（拍の線そのものは変わらない）。
    /// </summary>
    /// <param name="firstBeatSec">最初の拍の位置（秒。負でも 1 拍より後でもよい）</param>
    /// <param name="bpm">BPM（30〜300）</param>
    /// <exception cref="ArgumentOutOfRangeException">BPM が範囲の外、位置が数でない</exception>
    public static double Normalize(double firstBeatSec, double bpm)
    {
        CheckBpm(bpm);
        if (!double.IsFinite(firstBeatSec))
        {
            throw new ArgumentOutOfRangeException(nameof(firstBeatSec), firstBeatSec, "位置が数ではありません。");
        }

        double beat = 60.0 / bpm;
        double r = firstBeatSec % beat;
        if (r < 0)
        {
            r += beat;
        }

        // 割り算の誤差で 1 拍ちょうどになったときは 0 にする
        return r >= beat - 1e-9 ? 0 : Math.Round(r, 6, MidpointRounding.AwayFromZero);
    }

    /// <summary>拍の線を前後にずらす（正の値で後ろへ）。</summary>
    /// <param name="firstBeatSec">今の最初の拍の位置（秒）</param>
    /// <param name="bpm">BPM</param>
    /// <param name="deltaSec">ずらす量（秒）</param>
    public static double Shift(double firstBeatSec, double bpm, double deltaSec) => Normalize(firstBeatSec + deltaSec, bpm);

    /// <summary>指定した位置（今の再生位置など）が拍になるように拍の線を合わせる。</summary>
    /// <param name="positionSec">拍にしたい位置（秒、0 以上）</param>
    /// <param name="bpm">BPM</param>
    /// <exception cref="ArgumentOutOfRangeException">位置が負</exception>
    public static double AlignTo(double positionSec, double bpm)
    {
        if (!(positionSec >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(positionSec), positionSec, "位置は 0 以上にしてください。");
        }

        return Normalize(positionSec, bpm);
    }

    /// <summary>BPM を倍にする（範囲を超えるなら null）。</summary>
    /// <param name="bpm">BPM</param>
    public static double? Double(double bpm) => InRange(bpm * 2);

    /// <summary>BPM を半分にする（範囲を下回るなら null）。</summary>
    /// <param name="bpm">BPM</param>
    public static double? Half(double bpm) => InRange(bpm / 2);

    private static double? InRange(double bpm)
    {
        double rounded = Math.Round(bpm, 2, MidpointRounding.AwayFromZero);
        return TrackInfo.IsValidBpm(rounded) ? rounded : null;
    }

    private static void CheckBpm(double bpm)
    {
        if (!TrackInfo.IsValidBpm(bpm))
        {
            throw new ArgumentOutOfRangeException(nameof(bpm), bpm, $"BPM は {TrackInfo.MinBpm}〜{TrackInfo.MaxBpm} にしてください。");
        }
    }
}
