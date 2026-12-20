using System.Net;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Separation;
using NAudio.Wave;

namespace Dj1.P1Link.Tests;

/// <summary>決めた動きをするパートを作る部品。</summary>
public sealed class FakeSeparator : IStemSeparator
{
    public bool IsModelInstalled { get; set; } = true;

    public string ModelPath => "model.onnx";

    public int Downloads { get; private set; }

    /// <summary>分ける処理（null なら drums・vocals を作ったことにする）</summary>
    public Func<string, string, Action<double>?, CancellationToken, IReadOnlyList<(StemKind Kind, string Path)>>? Behavior { get; set; }

    public List<string> Calls { get; } = [];

    public Task DownloadModelAsync(Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        Downloads++;
        return Task.CompletedTask;
    }

    public IReadOnlyList<(StemKind Kind, string Path)> Separate(string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken)
    {
        lock (Calls)
        {
            Calls.Add(sourcePath);
        }

        if (Behavior is not null)
        {
            return Behavior(sourcePath, outputFolder, progress, cancellationToken);
        }

        progress?.Invoke(0.5);
        return [(StemKind.Drums, Path.Combine(outputFolder, "drums.wav")), (StemKind.Vocals, Path.Combine(outputFolder, "vocals.wav"))];
    }
}

/// <summary>パートの数だけ、倍率を掛けた音を返す AI モデル（P1 のテストと同じ考え方）。</summary>
public sealed class GainStemModel : IStemModel
{
    public int SegmentLength => 64;

    public int StemCount => 4;

    public void Run(ReadOnlySpan<float> mix, Span<float> stems)
    {
        int length = 2 * SegmentLength;
        for (int s = 0; s < StemCount; s++)
        {
            for (int i = 0; i < length; i++)
            {
                stems[(s * length) + i] = mix[i] * (s + 1) * 0.1f;
            }
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>WAV ファイルを読む（P1 の IAudioDecoder の形）。</summary>
public sealed class WavDecoder : IAudioDecoder
{
    private readonly WaveFileReader _reader;
    private readonly ISampleProvider _samples;

    public WavDecoder(string path)
    {
        _reader = new WaveFileReader(path);
        _samples = _reader.ToSampleProvider();
    }

    public WaveFormat WaveFormat => _samples.WaveFormat;

    public TimeSpan CurrentTime
    {
        get => _reader.CurrentTime;
        set => _reader.CurrentTime = value;
    }

    public TimeSpan TotalTime => _reader.TotalTime;

    public int Read(Span<float> buffer) => _samples.Read(buffer);

    public void Dispose() => _reader.Dispose();
}

/// <summary>決めた状態を返す通信。</summary>
public sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(status));
}

/// <summary>テスト用の P1 の分離の依存先。</summary>
public static class P1Deps
{
    public static StemSeparationDependencies Create(string modelFolder, Func<string, IAudioDecoder>? open = null) => new()
    {
        OpenDecoder = open ?? (p => new WavDecoder(p)),
        ModelFolder = modelFolder,
        DefaultSaveFolder = modelFolder,
        OpenModel = (_, _, _) => new GainStemModel(),
        CreateHttpClient = () => new HttpClient(new StatusHandler(HttpStatusCode.NotFound)),
    };
}
