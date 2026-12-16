using Dj1.Analysis.Models;
using MusicSoftware.Audio.Abstractions;

namespace Dj1.Analysis.Detection;

/// <summary>曲を解析する部品の約束事（順番待ちから使う。テストでは偽物に差し替える）。</summary>
public interface ITrackAnalyzer
{
    /// <summary>1 曲を解析する。読めないときは例外。</summary>
    /// <param name="path">曲ファイル</param>
    /// <param name="options">条件</param>
    /// <param name="cancellationToken">中止</param>
    AnalysisResult Analyze(string path, AnalysisOptions options, CancellationToken cancellationToken);
}

/// <summary>
/// 1 曲を読み込み、波形・BPM と拍の線・キーを求める（詳細設計書 4.1）。
/// 読み込みは P1 の読み込み部品（<see cref="IAudioDecoder"/>）を外から渡す（OS ごとに違うため）。
/// </summary>
public sealed class TrackAnalyzer : ITrackAnalyzer
{
    /// <summary>解析に使うサンプリング周波数の目安（これより高い曲は整数分の 1 に間引く）</summary>
    public const int TargetSampleRate = 22050;

    private const int BlockFrames = 16384;

    private readonly Func<string, IAudioDecoder> _open;

    /// <summary>作成する。</summary>
    /// <param name="open">曲ファイルを開く処理</param>
    public TrackAnalyzer(Func<string, IAudioDecoder> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
    }

    /// <inheritdoc />
    public AnalysisResult Analyze(string path, AnalysisOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        using IAudioDecoder decoder = _open(path);
        int channels = decoder.WaveFormat.Channels;
        int factor = DecimationFactor(decoder.WaveFormat.SampleRate);
        int rate = decoder.WaveFormat.SampleRate / factor;
        var waveform = new WaveformBuilder(rate);
        var mono = new List<float>();
        var buffer = new float[BlockFrames * channels];
        var block = new List<float>(BlockFrames);
        double sum = 0;
        int summed = 0;
        int read;
        while ((read = decoder.Read(buffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            block.Clear();
            int frames = read / channels;
            for (int f = 0; f < frames; f++)
            {
                // 全チャンネルを平均してモノラルにし、factor 個ずつ平均して間引く
                double frame = 0;
                for (int c = 0; c < channels; c++)
                {
                    frame += buffer[f * channels + c];
                }

                sum += frame / channels;
                if (++summed == factor)
                {
                    block.Add((float)(sum / factor));
                    sum = 0;
                    summed = 0;
                }
            }

            waveform.Add(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(block));
            mono.AddRange(block);
        }

        cancellationToken.ThrowIfCancellationRequested();
        float[] samples = [.. mono];
        BeatGrid? grid = BeatGridDetector.Detect(samples, rate, options);
        cancellationToken.ThrowIfCancellationRequested();
        MusicalKey? key = KeyDetector.Detect(samples, rate);
        return new AnalysisResult(AnalysisStatus.Done, (double)samples.Length / rate, grid, key, waveform.Build());
    }

    /// <summary>間引く割合（1 以上。目安の周波数の何倍か、の切り捨て）。</summary>
    /// <param name="sampleRate">曲のサンプリング周波数</param>
    internal static int DecimationFactor(int sampleRate) => Math.Max(1, sampleRate / TargetSampleRate);
}
