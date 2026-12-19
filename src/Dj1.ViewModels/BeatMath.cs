using Dj1.Analysis.Models;
using Dj1.Engine.Decks;

namespace Dj1.ViewModels;

/// <summary>
/// SYNC とループの計算（詳細設計書 3.2）。画面を持たない計算だけを集める。
/// </summary>
public static class BeatMath
{
    /// <summary>拍の位置のずれをなくすまでにかける時間（秒）</summary>
    public const double PhaseCatchUpSeconds = 0.5;

    /// <summary>これより小さい拍のずれ（拍）は寄せない</summary>
    public const double PhaseDeadZoneBeats = 0.002;

    /// <summary>ループの拍の数の最小（1/4 拍）</summary>
    public const double MinLoopBeats = 0.25;

    /// <summary>ループの拍の数の最大（32 拍）</summary>
    public const double MaxLoopBeats = 32;

    /// <summary>
    /// マスターの BPM に合わせるテンポ（%）を求める。半分・倍の BPM の曲どうしは、変える量が一番少ない合わせ方を選ぶ
    /// （70 BPM の曲は 140 BPM のマスターに 0% で合う）。
    /// </summary>
    /// <param name="trackBpm">合わせる側の曲の BPM（テンポ 0% のとき）</param>
    /// <param name="masterBpm">マスターの今の BPM（テンポを反映したもの）</param>
    public static double MatchTempoPercent(double trackBpm, double masterBpm)
    {
        double best = double.NaN;
        foreach (double factor in (ReadOnlySpan<double>)[1, 0.5, 2])
        {
            double percent = ((masterBpm * factor / trackBpm) - 1) * 100;
            if (!(Math.Abs(percent) >= Math.Abs(best)))
            {
                best = percent;
            }
        }

        return best;
    }

    /// <summary>
    /// テンポ（%）が入る一番狭いテンポの幅（±%）。どの幅にも入らなければ一番広い幅
    /// （<see cref="MatchTempoPercent"/> の結果は半分・倍を選ぶので ±34% を超えない）。
    /// </summary>
    /// <param name="percent">テンポ（%）</param>
    public static int RangeFor(double percent) =>
        DeckPlayer.TempoRanges.FirstOrDefault(r => Math.Abs(percent) <= r, DeckPlayer.TempoRanges[^1]);

    /// <summary>位置（秒）が最初の拍から何拍目にあたるか（小数あり）。</summary>
    /// <param name="grid">拍の線</param>
    /// <param name="seconds">位置（秒）</param>
    public static double BeatsAt(BeatGrid grid, double seconds)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return (seconds - grid.FirstBeatSeconds) / grid.BeatSeconds;
    }

    /// <summary>
    /// 拍のずれ（拍、-0.5 以上 0.5 未満）。正ならマスターより遅れている（速めて寄せる）。
    /// </summary>
    /// <param name="masterBeats">マスターの位置（合わせる側の拍に直したもの）</param>
    /// <param name="beats">合わせる側の位置（拍）</param>
    public static double PhaseError(double masterBeats, double beats)
    {
        double e = (masterBeats - beats) % 1;
        if (e >= 0.5)
        {
            e -= 1;
        }
        else if (e < -0.5)
        {
            e += 1;
        }

        return e;
    }

    /// <summary>
    /// 拍のずれを <see cref="PhaseCatchUpSeconds"/> でなくすための速さの揺らし（%）。ずれがごく小さければ 0。
    /// </summary>
    /// <param name="errorBeats">拍のずれ（拍）</param>
    /// <param name="beatSeconds">合わせる側の 1 拍の長さ（曲の上の秒）</param>
    public static double CorrectionPercent(double errorBeats, double beatSeconds) =>
        Math.Abs(errorBeats) < PhaseDeadZoneBeats ? 0 : errorBeats * beatSeconds / PhaseCatchUpSeconds * 100;

    /// <summary>
    /// 自動ループの始め（秒）。今の位置より前で一番近い区切り（ループが 1 拍以上なら拍、1 拍未満ならその長さ）に揃える。
    /// </summary>
    /// <param name="grid">拍の線</param>
    /// <param name="seconds">今の位置（秒）</param>
    /// <param name="beats">ループの拍の数</param>
    public static double LoopStart(BeatGrid grid, double seconds, double beats)
    {
        ArgumentNullException.ThrowIfNull(grid);
        double step = Math.Min(beats, 1) * grid.BeatSeconds;

        // 計算の誤差で拍の線のちょうど上が前の区切りにならないよう、ごく少しだけ足してから切り捨てる
        double n = Math.Floor(((seconds - grid.FirstBeatSeconds) / step) + 1e-9);
        return Math.Max(0, grid.FirstBeatSeconds + (n * step));
    }

    /// <summary>
    /// キーの相性が良いか（F-21）。五度圏の番号が同じ（同じキー・平行調）か、同じ長調・短調どうしで番号が ±1（12 と 1 は隣）。
    /// </summary>
    /// <param name="a">キー</param>
    /// <param name="b">キー</param>
    public static bool KeysCompatible(MusicalKey a, MusicalKey b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        int diff = Math.Abs(a.CircleNumber - b.CircleNumber);
        return diff == 0 || (a.IsMinor == b.IsMinor && diff is 1 or 11);
    }

    /// <summary>ループの拍の数の表示（1/4・1/2・1・2…）。</summary>
    /// <param name="beats">拍の数</param>
    public static string FormatBeats(double beats) => beats switch
    {
        0.25 => "1/4",
        0.5 => "1/2",
        _ => beats.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
    };
}
