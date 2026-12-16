using Dj1.Engine.Decks;
using MusicSoftware.Audio.Platform;
using NAudio.Wave;

namespace Dj1.Engine.Tests.Decks;

/// <summary>OS の読み込みで曲を開く部品（デッキ_テスト仕様書 3.2）。</summary>
public sealed class PlatformTrackDecoderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-decoder-" + Guid.NewGuid().ToString("N"));

    public PlatformTrackDecoderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void 引数がなければ例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformTrackDecoder(null!));
        var d = new PlatformTrackDecoder(BasicAudioFileReaders.Instance);
        Assert.ThrowsAny<ArgumentException>(() => d.Decode(string.Empty, CancellationToken.None));
    }

    [Fact]
    public void ファイルが無ければ理由を返す()
    {
        var d = new PlatformTrackDecoder(BasicAudioFileReaders.Instance);
        var ex = Assert.Throws<TrackLoadException>(() => d.Decode(Path.Combine(_dir, "none.wav"), CancellationToken.None));
        Assert.Equal("ファイルが見つかりません", ex.Message);
    }

    [Fact]
    public void WAVを読んで48kHzステレオに展開する()
    {
        string path = WriteWav(44100, 1, 44100);
        var t = new PlatformTrackDecoder(BasicAudioFileReaders.Instance).Decode(path, CancellationToken.None);
        Assert.InRange(t.DurationSeconds, 0.98, 1.02);
    }

    [Fact]
    public void 開けない形式は理由を返す()
    {
        string path = Path.Combine(_dir, "a.xyz");
        File.WriteAllText(path, "x");
        var ex = Assert.Throws<TrackLoadException>(() => new PlatformTrackDecoder(new FakeReaders(_ => throw new InvalidDataException("bad"))).Decode(path, CancellationToken.None));
        Assert.Equal("この形式は読み込めません", ex.Message);
        Assert.IsType<InvalidDataException>(ex.InnerException);
    }

    [Fact]
    public void 開くときの取り消しはそのまま伝える()
    {
        string path = Path.Combine(_dir, "a.xyz");
        File.WriteAllText(path, "x");
        Assert.Throws<OperationCanceledException>(() => new PlatformTrackDecoder(new FakeReaders(_ => throw new OperationCanceledException())).Decode(path, CancellationToken.None));
    }

    [Fact]
    public void 途中で読めなくなったら壊れていると返す()
    {
        string path = Path.Combine(_dir, "a.xyz");
        File.WriteAllText(path, "x");
        var ex = Assert.Throws<TrackLoadException>(() => new PlatformTrackDecoder(new FakeReaders(_ => new BrokenStream())).Decode(path, CancellationToken.None));
        Assert.Equal("ファイルが壊れているか、読み込めない形式です", ex.Message);
    }

    [Fact]
    public void 展開の理由と取り消しはそのまま伝える()
    {
        // 音が入っていない WAV
        string empty = WriteWav(48000, 2, 0);
        var d = new PlatformTrackDecoder(BasicAudioFileReaders.Instance);
        Assert.Equal("音が入っていません", Assert.Throws<TrackLoadException>(() => d.Decode(empty, CancellationToken.None)).Message);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => d.Decode(WriteWav(48000, 2, 100), cts.Token));
    }

    private string WriteWav(int rate, int channels, int frames)
    {
        string path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".wav");
        using var w = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, channels));
        var data = new float[frames * channels];
        Array.Fill(data, 0.25f);
        w.WriteSamples(data, 0, data.Length);
        return path;
    }

    private sealed class FakeReaders(Func<string, WaveStream> open) : IAudioFileReaders
    {
        public string DialogFilter => string.Empty;

        public WaveStream OpenForEditing(string path) => open(path);

        public WaveStream OpenForPlayback(string path) => open(path);
    }

    /// <summary>読むと例外を出す壊れたファイル</summary>
    private sealed class BrokenStream : WaveStream
    {
        public override WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public override long Length => 100;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("broken");
    }
}
