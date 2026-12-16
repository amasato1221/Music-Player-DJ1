using Dj1.Analysis.Models;
using MusicSoftware.Audio.Dsp;

namespace Dj1.Analysis.Detection;

/// <summary>
/// 曲を少しずつ受け取り、低・中・高の 3 帯域の波形（1 秒あたり 150 点）を作る（詳細設計書 4.1）。
/// </summary>
public sealed class WaveformBuilder
{
    /// <summary>低域と中域の境目（Hz）</summary>
    public const double LowMidHz = 200;

    /// <summary>中域と高域の境目（Hz）</summary>
    public const double MidHighHz = 2000;

    private const double Q = 0.707;

    private readonly BiQuadFilter _low;
    private readonly BiQuadFilter _midHigh;
    private readonly BiQuadFilter _midLow;
    private readonly BiQuadFilter _high;
    private readonly double _samplesPerPoint;
    private readonly List<byte> _lowPoints = [];
    private readonly List<byte> _midPoints = [];
    private readonly List<byte> _highPoints = [];
    private long _frames;
    private float _peakLow;
    private float _peakMid;
    private float _peakHigh;
    private bool _pending;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数（Hz、帯域の境目の 2 倍より大きい値）</param>
    public WaveformBuilder(int sampleRate)
    {
        if (sampleRate <= MidHighHz * 2)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "サンプリング周波数が低すぎます。");
        }

        SampleRate = sampleRate;
        _samplesPerPoint = (double)sampleRate / WaveformData.PointsPerSecond;
        _low = new BiQuadFilter(BiQuadType.LowPass, sampleRate, LowMidHz, Q);
        _midHigh = new BiQuadFilter(BiQuadType.HighPass, sampleRate, LowMidHz, Q);
        _midLow = new BiQuadFilter(BiQuadType.LowPass, sampleRate, MidHighHz, Q);
        _high = new BiQuadFilter(BiQuadType.HighPass, sampleRate, MidHighHz, Q);
    }

    /// <summary>サンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>1 チャンネル（モノラル）の音を足す。</summary>
    /// <param name="mono">音</param>
    public void Add(ReadOnlySpan<float> mono)
    {
        foreach (float x in mono)
        {
            float low = _low.Transform(x);
            float mid = _midLow.Transform(_midHigh.Transform(x));
            float high = _high.Transform(x);
            _peakLow = Math.Max(_peakLow, Math.Abs(low));
            _peakMid = Math.Max(_peakMid, Math.Abs(mid));
            _peakHigh = Math.Max(_peakHigh, Math.Abs(high));
            _pending = true;
            _frames++;

            // 点の区切り（1/150 秒ごと）に来たら 1 点として確定する
            if (_frames >= (long)Math.Round((_lowPoints.Count + 1) * _samplesPerPoint))
            {
                Flush();
            }
        }
    }

    /// <summary>波形を作る（端数の音も 1 点にする）。</summary>
    public WaveformData Build()
    {
        if (_pending)
        {
            Flush();
        }

        return new WaveformData([.. _lowPoints], [.. _midPoints], [.. _highPoints]);
    }

    /// <summary>山の高さ（0〜1 を超えたら 1）を 0〜255 にする。</summary>
    internal static byte ToByte(float peak) => (byte)Math.Round(Math.Clamp(peak, 0f, 1f) * 255f);

    private void Flush()
    {
        _lowPoints.Add(ToByte(_peakLow));
        _midPoints.Add(ToByte(_peakMid));
        _highPoints.Add(ToByte(_peakHigh));
        _peakLow = _peakMid = _peakHigh = 0f;
        _pending = false;
    }
}
