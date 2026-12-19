using MusicSoftware.Audio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Dj1.Engine.Decks;

/// <summary>
/// メモリに展開した曲 1 曲分の音（48kHz・ステレオ・浮動小数、左右交互に並ぶ）。詳細設計書 3.2 の「先読み」。
/// 作った後は中身を変えないので、音声スレッドと画面のスレッドから同時に読んでよい。
/// </summary>
public sealed class TrackAudio
{
    /// <summary>サンプリング周波数（DJ エンジンの内部形式と同じ）</summary>
    public const int SampleRate = 48000;

    /// <summary>チャンネル数</summary>
    public const int Channels = 2;

    /// <summary>読み込める曲の長さの上限（メモリを使い切らないため）</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(30);

    private const int ChunkFrames = 48000;

    /// <summary>パートの音量がすべて 1（パートの無い曲で <see cref="Sample"/> に渡す値）</summary>
    internal static readonly float[] UnityGains = [1f, 1f, 1f, 1f];

    private TrackAudio(float[] samples, StemAudio? stems)
    {
        Samples = samples;
        Stems = stems;
    }

    /// <summary>音（左右交互）。パートで鳴らす曲（<see cref="HasStems"/>）は空</summary>
    public float[] Samples { get; }

    /// <summary>パート（パートで鳴らす曲だけ。F-22）</summary>
    public StemAudio? Stems { get; }

    /// <summary>パートで鳴らす曲か</summary>
    public bool HasStems => Stems is not null;

    /// <summary>フレーム数（左右 1 組で 1 フレーム）</summary>
    public int FrameCount => Stems?.FrameCount ?? (Samples.Length / Channels);

    /// <summary>
    /// パートで鳴らす曲を作る（元の曲の音は持たない。メモリを節約するため）。
    /// </summary>
    /// <param name="stems">パート</param>
    public static TrackAudio FromStems(StemAudio stems)
    {
        ArgumentNullException.ThrowIfNull(stems);
        return new TrackAudio([], stems);
    }

    /// <summary>
    /// 1 フレーム・1 チャンネルの音。パートで鳴らす曲はパートごとの音量を掛けて足す（パートの無い曲では音量は使わない）。
    /// </summary>
    /// <param name="frame">フレーム（0 以上 FrameCount 未満）</param>
    /// <param name="channel">チャンネル（0=左、1=右）</param>
    /// <param name="gains">パートごとの音量（<see cref="StemAudio.PartCount"/> 個）</param>
    public float Sample(int frame, int channel, ReadOnlySpan<float> gains) =>
        Stems is { } stems ? stems.Sample(frame, channel, gains) : Samples[(frame * Channels) + channel];

    /// <summary>長さ（秒）</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>
    /// 左右交互の音から作る（テスト・合成用）。
    /// </summary>
    /// <param name="interleavedStereo">48kHz・ステレオの音（長さは偶数）</param>
    public static TrackAudio FromSamples(float[] interleavedStereo)
    {
        ArgumentNullException.ThrowIfNull(interleavedStereo);
        if (interleavedStereo.Length % Channels != 0)
        {
            throw new ArgumentException("左右の数がそろっていません。", nameof(interleavedStereo));
        }

        return new TrackAudio(interleavedStereo, null);
    }

    /// <summary>
    /// 音を最後まで読んで、48kHz・ステレオに直してメモリに展開する。
    /// モノラルは左右に同じ音、3 チャンネル以上は先頭の 2 つを使う。周波数が違えば P1 の高品質な再サンプリングで直す。
    /// </summary>
    /// <param name="source">元の音（浮動小数）</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <exception cref="TrackLoadException">長すぎる・音が無い</exception>
    public static TrackAudio Decode(ISampleProvider source, CancellationToken cancellationToken) =>
        Decode(source, MaxDuration, cancellationToken);

    /// <summary>長さの上限を指定して展開する（テストで上限を短くするため）。</summary>
    internal static TrackAudio Decode(ISampleProvider source, TimeSpan maxDuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var stereo = ToStereo48k(source);
        long maxSamples = (long)(maxDuration.TotalSeconds * SampleRate) * Channels;
        var chunk = new float[ChunkFrames * Channels];
        var parts = new List<float[]>();
        long total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stereo.Read(chunk);
            if (read <= 0)
            {
                break;
            }

            total += read;
            if (total > maxSamples)
            {
                throw new TrackLoadException($"曲が長すぎます（{maxDuration.TotalMinutes:0} 分まで）");
            }

            parts.Add(chunk[..read]);
        }

        // 左右がそろわない端数は捨てる
        total -= total % Channels;
        if (total == 0)
        {
            throw new TrackLoadException("音が入っていません");
        }

        var samples = new float[total];
        int offset = 0;
        foreach (var part in parts)
        {
            int count = (int)Math.Min(part.Length, total - offset);
            Array.Copy(part, 0, samples, offset, count);
            offset += count;
        }

        return new TrackAudio(samples, null);
    }

    /// <summary>
    /// 全体波形用に、曲を等分した区間ごとの音の大きさ（左右の絶対値の最大、0〜1）を求める。パートで鳴らす曲はすべてのパートを足した音で求める。
    /// </summary>
    /// <param name="bins">区間の数（1 以上）</param>
    public float[] BuildOverview(int bins)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bins);
        var peaks = new float[bins];
        int frames = FrameCount;
        for (int b = 0; b < bins; b++)
        {
            int start = (int)((long)frames * b / bins);
            int end = (int)((long)frames * (b + 1) / bins);
            float peak = 0f;
            for (int f = start; f < end; f++)
            {
                for (int c = 0; c < Channels; c++)
                {
                    peak = Math.Max(peak, Math.Abs(Sample(f, c, UnityGains)));
                }
            }

            peaks[b] = Math.Min(peak, 1f);
        }

        return peaks;
    }

    /// <summary>48kHz・ステレオ・浮動小数に直す。</summary>
    internal static ISampleProvider ToStereo48k(ISampleProvider source)
    {
        var format = source.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.IeeeFloat)
        {
            throw new TrackLoadException("音の形式が浮動小数ではありません");
        }

        ISampleProvider result = format.Channels switch
        {
            1 => new MonoToStereoSampleProvider(source),
            2 => source,
            _ => new FirstTwoChannelsSampleProvider(source),
        };
        if (format.SampleRate != SampleRate)
        {
            result = new HighQualityResampler(result, SampleRate);
        }

        return result;
    }
}
