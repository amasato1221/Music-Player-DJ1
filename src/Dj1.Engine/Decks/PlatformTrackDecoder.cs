using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace Dj1.Engine.Decks;

/// <summary>
/// P1 の OS ごとの読み込み（<see cref="IAudioFileReaders"/>。Windows は Media Foundation、Mac は AVFoundation）で曲を開いて展開する。
/// P1 のプレイヤーの WaveStreamDecoder と同じ働きを DJ1 側に持つ（プレイヤーのプロジェクトは参照しない）。
/// </summary>
public sealed class PlatformTrackDecoder : ITrackDecoder
{
    private readonly IAudioFileReaders _readers;

    /// <summary>作成する。</summary>
    /// <param name="readers">OS ごとの読み込み</param>
    public PlatformTrackDecoder(IAudioFileReaders readers)
    {
        _readers = readers ?? throw new ArgumentNullException(nameof(readers));
    }

    /// <inheritdoc />
    public TrackAudio Decode(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            throw new TrackLoadException("ファイルが見つかりません");
        }

        WaveStream stream;
        try
        {
            stream = _readers.OpenForPlayback(path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new TrackLoadException("この形式は読み込めません", ex);
        }

        using (stream)
        {
            try
            {
                return TrackAudio.Decode(stream.ToSampleProvider(), cancellationToken);
            }
            catch (Exception ex) when (ex is not (TrackLoadException or OperationCanceledException))
            {
                throw new TrackLoadException("ファイルが壊れているか、読み込めない形式です", ex);
            }
        }
    }
}
