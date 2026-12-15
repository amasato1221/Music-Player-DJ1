using Dj1.Analysis.Models;
using MusicSoftware.Audio.Dsp;

namespace Dj1.Analysis.Detection;

/// <summary>
/// キーを求める（詳細設計書 4.3）。P1 の FFT で音名ごとの強さ（クロマ）を曲全体で足し合わせ、
/// 長調・短調 24 種の音名の重要度（Krumhansl–Kessler）との相関が一番高いキーにする（P1 のコード判定と同じ考え方）。
/// </summary>
public static class KeyDetector
{
    /// <summary>1 回の FFT の長さ（サンプル）</summary>
    public const int FrameSize = 8192;

    /// <summary>音名を数える一番低い周波数（Hz）</summary>
    public const double MinHz = 55;

    /// <summary>音名を数える一番高い周波数（Hz）</summary>
    public const double MaxHz = 5000;

    /// <summary>長調の音名の重要度</summary>
    internal static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];

    /// <summary>短調の音名の重要度</summary>
    internal static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    /// <summary>キーを求める。音がない（短すぎる・無音）ときは null。</summary>
    /// <param name="mono">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public static MusicalKey? Detect(ReadOnlySpan<float> mono, int sampleRate)
    {
        if (sampleRate < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        return Estimate(ComputeChroma(mono, sampleRate));
    }

    /// <summary>曲全体の音名ごとの強さ（12 個、0=C）。</summary>
    /// <param name="mono">モノラルの音</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    internal static double[] ComputeChroma(ReadOnlySpan<float> mono, int sampleRate)
    {
        var chroma = new double[12];
        var pitchClass = new int[FrameSize / 2];
        for (int k = 1; k < FrameSize / 2; k++)
        {
            double hz = (double)k * sampleRate / FrameSize;
            pitchClass[k] = hz < MinHz || hz > MaxHz
                ? -1
                : (((int)Math.Round(69 + 12 * Math.Log2(hz / 440.0)) % 12) + 12) % 12;
        }

        var window = new float[FrameSize];
        for (int i = 0; i < FrameSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / FrameSize));
        }

        var real = new float[FrameSize];
        var imaginary = new float[FrameSize];
        for (int start = 0; start + FrameSize <= mono.Length; start += FrameSize)
        {
            for (int i = 0; i < FrameSize; i++)
            {
                real[i] = mono[start + i] * window[i];
                imaginary[i] = 0f;
            }

            Fft.Transform(real, imaginary);
            for (int k = 1; k < FrameSize / 2; k++)
            {
                if (pitchClass[k] >= 0)
                {
                    chroma[pitchClass[k]] += Math.Sqrt((double)real[k] * real[k] + (double)imaginary[k] * imaginary[k]);
                }
            }
        }

        return chroma;
    }

    /// <summary>クロマからキーを決める。全部同じ値（無音など）なら null。</summary>
    /// <param name="chroma">音名ごとの強さ（12 個）</param>
    internal static MusicalKey? Estimate(IReadOnlyList<double> chroma)
    {
        MusicalKey? best = null;
        double bestScore = double.NegativeInfinity;
        for (int mode = 0; mode < 2; mode++)
        {
            double[] profile = mode == 0 ? MajorProfile : MinorProfile;
            for (int tonic = 0; tonic < 12; tonic++)
            {
                double score = Correlation(chroma, profile, tonic);

                // 平らなクロマでは相関が NaN になり、NaN は比べると常に偽なので選ばれない
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new MusicalKey(tonic, mode == 1);
                }
            }
        }

        return best;
    }

    /// <summary>主音を tonic にずらした重要度とクロマの相関（ピアソン）。</summary>
    internal static double Correlation(IReadOnlyList<double> chroma, double[] profile, int tonic)
    {
        double meanC = chroma.Average();
        double meanP = profile.Average();
        double sumCP = 0, sumCC = 0, sumPP = 0;
        for (int i = 0; i < 12; i++)
        {
            double c = chroma[(i + tonic) % 12] - meanC;
            double p = profile[i] - meanP;
            sumCP += c * p;
            sumCC += c * c;
            sumPP += p * p;
        }

        return sumCP / Math.Sqrt(sumCC * sumPP);
    }
}
