using Dj1.Analysis.Models;
using MusicSoftware.Audio.Analysis;
using MusicSoftware.Audio.Dsp;

namespace Dj1.Analysis.Detection;

/// <summary>
/// BPM と拍の線を求める（詳細設計書 4.2）。
/// 1. P1 の TempoDetector で BPM の候補を出す。
/// 2. 範囲（初期値 70〜180）に入るよう倍・半分に直す。
/// 3. 低域（〜150Hz）の立ち上がりの強さを、候補の前後の BPM の 1 拍の長さで折りたたみ、
///    一番 1 か所に集まる BPM と位置（最初の強拍）を探す。
/// 4. 低域の裏拍にも表と同じくらいの強さがあれば（キックが倍の速さで鳴っている）、範囲に入るなら倍にする。
/// </summary>
public static class BeatGridDetector
{
    /// <summary>低域の上限（Hz）</summary>
    public const double LowBandHz = 150;

    /// <summary>BPM の候補から前後に探す割合</summary>
    internal const double SearchRatio = 0.03;

    /// <summary>粗く探す BPM の刻み</summary>
    internal const double CoarseStep = 0.05;

    /// <summary>細かく探す BPM の刻み</summary>
    internal const double FineStep = 0.005;

    /// <summary>位置を探す刻み（点）</summary>
    internal const double PhaseResolution = 0.25;

    /// <summary>低域の音の大きさ（RMS）が全帯域のこの割合未満なら、低域がない曲とみなす</summary>
    internal const double LowBandMinRatio = 0.2;

    /// <summary>裏拍の強さが表のこの割合以上なら倍の BPM にする</summary>
    internal const double DoubleRatio = 0.6;

    /// <summary>最初の拍が 1 拍の終わりからこの秒数以内なら、曲の頭（0 秒）の拍とみなす</summary>
    internal const double WrapSeconds = 0.05;

    /// <summary>
    /// BPM と拍の線を求める。拍が見つからない（無音・短すぎる）ときは null。
    /// </summary>
    /// <param name="mono">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="options">BPM の範囲</param>
    public static BeatGrid? Detect(ReadOnlySpan<float> mono, int sampleRate, AnalysisOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        OnsetEnvelope envelope = OnsetEnvelope.Compute(mono, sampleRate);
        TempoEstimate estimate = TempoDetector.Detect(envelope);
        if (estimate.Confidence <= 0)
        {
            // TempoDetector は拍が見つからないとき信頼度 0 を返す
            return null;
        }

        // 拍の位置は低域（キック・ベース）の立ち上がりで合わせる。低域がほとんどない曲（音の大きさが全帯域の 1/5 未満）は全帯域で合わせる
        float[] low = LowPass(mono, sampleRate);
        IReadOnlyList<float> values = Rms(low) >= Rms(mono) * LowBandMinRatio
            ? OnsetEnvelope.Compute(low, sampleRate).Values
            : envelope.Values;
        double spv = envelope.SecondsPerValue;
        double folded = FoldIntoRange(estimate.Bpm, options.BpmMin, options.BpmMax);
        (double bpm, double phase) = Refine(values, spv, folded, options.BpmMin, options.BpmMax);
        if (bpm * 2 <= options.BpmMax && OffbeatRatio(values, 60.0 / bpm / spv, phase) >= DoubleRatio)
        {
            (bpm, phase) = Refine(values, spv, bpm * 2, options.BpmMin, options.BpmMax);
        }

        return new BeatGrid(Math.Round(bpm, 2), FirstBeatSeconds(phase * spv, 60.0 / bpm));
    }

    /// <summary>
    /// BPM を倍・半分にして範囲に入れる。倍・半分では入らないときは範囲の端に寄せる。
    /// </summary>
    /// <param name="bpm">BPM（0 より大きい値）</param>
    /// <param name="min">下限</param>
    /// <param name="max">上限</param>
    public static double FoldIntoRange(double bpm, double min, double max)
    {
        if (!(bpm > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(bpm));
        }

        while (bpm < min && bpm * 2 <= max)
        {
            bpm *= 2;
        }

        while (bpm > max && bpm / 2 >= min)
        {
            bpm /= 2;
        }

        return Math.Clamp(bpm, min, max);
    }

    /// <summary>
    /// 最初の拍の位置（秒）。1 拍の終わり近く（<see cref="WrapSeconds"/> 以内）は、1 拍前の曲の頭の拍とみなして 0 にする。
    /// </summary>
    /// <param name="phaseSeconds">折りたたみで見つけた位置（0 以上 1 拍未満）</param>
    /// <param name="beatSeconds">1 拍の長さ</param>
    internal static double FirstBeatSeconds(double phaseSeconds, double beatSeconds) =>
        phaseSeconds > beatSeconds - WrapSeconds ? 0 : phaseSeconds;

    /// <summary>
    /// BPM の候補の前後（±<see cref="SearchRatio"/>、範囲の中）で、一番集まる BPM と位置（点の単位）を探す。粗く探してから細かく探す。
    /// </summary>
    /// <param name="values">立ち上がりの強さ</param>
    /// <param name="secondsPerValue">1 点の長さ（秒）</param>
    /// <param name="bpm">BPM の候補</param>
    /// <param name="min">BPM の下限</param>
    /// <param name="max">BPM の上限</param>
    internal static (double Bpm, double Phase) Refine(IReadOnlyList<float> values, double secondsPerValue, double bpm, double min, double max)
    {
        double from = Math.Max(min, bpm * (1 - SearchRatio));
        double to = Math.Min(max, bpm * (1 + SearchRatio));
        (double best, _) = Scan(values, secondsPerValue, from, to, CoarseStep);
        (best, double phase) = Scan(values, secondsPerValue, Math.Max(from, best - CoarseStep), Math.Min(to, best + CoarseStep), FineStep);
        return (best, phase);
    }

    /// <summary>from〜to を step ごとに試し、一番集まる BPM と位置を返す（同じ強さなら遅い方）。</summary>
    internal static (double Bpm, double Phase) Scan(IReadOnlyList<float> values, double secondsPerValue, double from, double to, double step)
    {
        double bestBpm = from;
        double bestPhase = 0;
        double bestScore = double.NegativeInfinity;
        int steps = Math.Max(0, (int)Math.Round((to - from) / step));
        for (int i = 0; i <= steps; i++)
        {
            double b = from + i * step;
            (double phase, double score, _) = Fold(values, 60.0 / b / secondsPerValue);
            if (score > bestScore)
            {
                bestScore = score;
                bestBpm = b;
                bestPhase = phase;
            }
        }

        return (bestBpm, bestPhase);
    }

    /// <summary>
    /// 立ち上がりの強さを 1 拍の長さ（period 点）で折りたたみ、一番強い位置（点の単位）・その強さ・箱ごとの合計を返す。
    /// 位置は <see cref="PhaseResolution"/> 点ごとの箱に、隣の箱と按分して入れる。
    /// </summary>
    internal static (double Phase, double Score, double[] Sums) Fold(IReadOnlyList<float> values, double period)
    {
        int bins = Math.Max(1, (int)Math.Ceiling(period / PhaseResolution));
        var sums = new double[bins];
        for (int i = 0; i < values.Count; i++)
        {
            double position = PositiveModulo(i, period) / PhaseResolution;
            int a = (int)position;
            double w = position - a;
            sums[a % bins] += values[i] * (1 - w);
            sums[(a + 1) % bins] += values[i] * w;
        }

        int best = 0;
        for (int j = 1; j < bins; j++)
        {
            if (sums[j] > sums[best])
            {
                best = j;
            }
        }

        return (best * PhaseResolution, sums[best], sums);
    }

    /// <summary>裏拍（位置＋半拍）の強さが表（位置）の強さの何割か。表が 0 なら 0。</summary>
    /// <param name="values">立ち上がりの強さ</param>
    /// <param name="period">1 拍の長さ（点）</param>
    /// <param name="phase">表の位置（点）</param>
    internal static double OffbeatRatio(IReadOnlyList<float> values, double period, double phase)
    {
        (_, _, double[] sums) = Fold(values, period);
        int on = (int)Math.Round(phase / PhaseResolution) % sums.Length;
        int off = (int)Math.Round(PositiveModulo(phase + period / 2, period) / PhaseResolution) % sums.Length;

        // 裏の箱は位置の端数で隣にずれることがあるため、両隣の大きい方も見る
        double offValue = Math.Max(sums[off], Math.Max(sums[(off + 1) % sums.Length], sums[(off + sums.Length - 1) % sums.Length]));
        return sums[on] > 0 ? offValue / sums[on] : 0;
    }

    /// <summary>0 以上 m 未満に直した余り。</summary>
    internal static double PositiveModulo(double x, double m) => ((x % m) + m) % m;

    /// <summary>音の大きさ（二乗平均の平方根）。</summary>
    internal static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x)
        {
            sum += (double)v * v;
        }

        return Math.Sqrt(sum / x.Length);
    }

    private static float[] LowPass(ReadOnlySpan<float> mono, int sampleRate)
    {
        // 2 段重ねて急にする（ドラムのキック・ベースだけ残す）
        var a = new BiQuadFilter(BiQuadType.LowPass, sampleRate, LowBandHz, 0.707);
        var b = new BiQuadFilter(BiQuadType.LowPass, sampleRate, LowBandHz, 0.707);
        var result = new float[mono.Length];
        for (int i = 0; i < mono.Length; i++)
        {
            result[i] = b.Transform(a.Transform(mono[i]));
        }

        return result;
    }
}
