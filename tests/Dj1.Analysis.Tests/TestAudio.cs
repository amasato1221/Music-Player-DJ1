using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Logging;
using NAudio.Wave;

namespace Dj1.Analysis.Tests;

/// <summary>テスト用の合成した音（一定テンポのクリック・決まったキーの和音）。</summary>
internal static class TestAudio
{
    /// <summary>
    /// 一定テンポのキック（低い音）と、裏拍のハイハット（高い雑音）を作る。
    /// </summary>
    public static float[] Beats(double bpm, double firstBeat, double seconds, int rate, bool hiHat = true, bool kick = true)
    {
        var s = new float[(int)(seconds * rate)];
        var random = new Random(1);
        double beat = 60.0 / bpm;
        for (double t = firstBeat; t < seconds; t += beat)
        {
            int start = (int)Math.Round(t * rate);
            for (int i = 0; i < rate / 8 && start + i < s.Length; i++)
            {
                double tt = (double)i / rate;
                if (kick)
                {
                    // 60Hz から下がるキック
                    s[start + i] += (float)(0.8 * Math.Exp(-tt * 25) * Math.Sin(2 * Math.PI * (60 - 20 * tt) * tt));
                }
            }

            int off = (int)Math.Round((t + beat / 2) * rate);
            for (int i = 0; i < rate / 40 && off + i < s.Length; i++)
            {
                if (hiHat)
                {
                    s[off + i] += (float)(0.3 * Math.Exp(-(double)i / rate * 200) * (random.NextDouble() * 2 - 1));
                }
            }
        }

        return s;
    }

    /// <summary>和音の進行（1 和音 1 秒）を作る。notes は MIDI のノート番号。</summary>
    public static float[] Chords(int rate, double seconds, params int[][] chords)
    {
        var s = new float[(int)(seconds * rate)];
        int per = rate;
        for (int i = 0; i < s.Length; i++)
        {
            int[] chord = chords[i / per % chords.Length];
            double t = (double)i / rate;
            double v = 0;
            foreach (int n in chord)
            {
                double hz = 440 * Math.Pow(2, (n - 69) / 12.0);
                v += Math.Sin(2 * Math.PI * hz * t) + 0.3 * Math.Sin(4 * Math.PI * hz * t);
            }

            s[i] = (float)(0.15 * v);
        }

        return s;
    }

    /// <summary>モノラルを指定したチャンネル数に複製する。</summary>
    public static float[] Interleave(float[] mono, int channels)
    {
        var r = new float[mono.Length * channels];
        for (int i = 0; i < mono.Length; i++)
        {
            for (int c = 0; c < channels; c++)
            {
                r[i * channels + c] = mono[i];
            }
        }

        return r;
    }
}

/// <summary>決まった音を返す偽物の読み込み部品。</summary>
internal sealed class FakeDecoder(float[] interleaved, int rate, int channels) : IAudioDecoder
{
    private int _position;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);

    public TimeSpan CurrentTime { get; set; }

    public TimeSpan TotalTime => TimeSpan.FromSeconds((double)interleaved.Length / channels / rate);

    public bool Disposed { get; private set; }

    /// <summary>この回数だけ読んだら例外（0 以下は出さない）</summary>
    public int ThrowAfterReads { get; set; }

    private int _reads;

    public int Read(Span<float> buffer)
    {
        if (ThrowAfterReads > 0 && ++_reads > ThrowAfterReads)
        {
            throw new IOException("読み込みに失敗");
        }

        // 半端な長さでも返せるよう、最大で 1000 サンプルずつ返す（ブロックの区切りを試す）
        int n = Math.Min(Math.Min(buffer.Length, 1000 * channels), interleaved.Length - _position);
        interleaved.AsSpan(_position, n).CopyTo(buffer);
        _position += n;
        return n;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>記録するだけのログ。</summary>
internal sealed class FakeLogger : IAppLogger
{
    public List<string> Lines { get; } = [];

    public void Info(string message) => Lines.Add("I " + message);

    public void Warn(string message, Exception? ex = null) => Lines.Add("W " + message);

    public void Error(string message, Exception? ex = null) => Lines.Add("E " + message);
}
