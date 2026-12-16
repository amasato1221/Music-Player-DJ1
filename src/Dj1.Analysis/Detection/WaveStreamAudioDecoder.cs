using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace Dj1.Analysis.Detection;

/// <summary>
/// OS の読み込み部品（P1 の <c>IAudioFileReaders.OpenForPlayback</c>）が返す <see cref="WaveStream"/> を、解析の読み込み（<see cref="IAudioDecoder"/>）として使う。
/// </summary>
public sealed class WaveStreamAudioDecoder : IAudioDecoder
{
    private readonly WaveStream _stream;
    private readonly ISampleProvider _samples;

    /// <summary>作成する（stream は Dispose で閉じる）。</summary>
    /// <param name="stream">開いた曲</param>
    public WaveStreamAudioDecoder(WaveStream stream)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _samples = stream.ToSampleProvider();
    }

    /// <inheritdoc />
    public WaveFormat WaveFormat => _samples.WaveFormat;

    /// <inheritdoc />
    public TimeSpan CurrentTime
    {
        get => _stream.CurrentTime;
        set => _stream.CurrentTime = value;
    }

    /// <inheritdoc />
    public TimeSpan TotalTime => _stream.TotalTime;

    /// <inheritdoc />
    public int Read(Span<float> buffer) => _samples.Read(buffer);

    /// <inheritdoc />
    public void Dispose() => _stream.Dispose();
}
