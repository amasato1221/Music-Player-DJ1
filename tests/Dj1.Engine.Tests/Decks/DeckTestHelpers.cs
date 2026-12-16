using Dj1.Engine.Decks;
using NAudio.Wave;

namespace Dj1.Engine.Tests.Decks;

/// <summary>決まった音を出す偽物の音源（形式と長さを指定できる）。</summary>
internal sealed class FakeProvider : ISampleProvider
{
    private readonly Func<long, float> _sample;
    private readonly long _total;
    private long _pos;

    /// <summary>作成する。</summary>
    /// <param name="format">形式</param>
    /// <param name="totalSamples">全体のサンプル数（チャンネル込み）</param>
    /// <param name="sample">n 番目のサンプルの値</param>
    public FakeProvider(WaveFormat format, long totalSamples, Func<long, float>? sample = null)
    {
        WaveFormat = format;
        _total = totalSamples;
        _sample = sample ?? (n => 0.5f);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int n = (int)Math.Min(buffer.Length, _total - _pos);
        for (int i = 0; i < n; i++)
        {
            buffer[i] = _sample(_pos++);
        }

        return n;
    }
}

/// <summary>偽物の曲の読み込み（返す曲・投げる例外・止めておく合図を指定できる）。</summary>
internal sealed class FakeDecoder : ITrackDecoder
{
    public Func<string, CancellationToken, TrackAudio> Handler { get; set; } = (_, _) => Tracks.Constant(1.0, 0.5f);

    public TrackAudio Decode(string path, CancellationToken cancellationToken) => Handler(path, cancellationToken);
}

/// <summary>テスト用の曲を作る。</summary>
internal static class Tracks
{
    /// <summary>同じ値が続く曲</summary>
    public static TrackAudio Constant(double seconds, float value)
    {
        var s = new float[(int)(seconds * TrackAudio.SampleRate) * 2];
        Array.Fill(s, value);
        return TrackAudio.FromSamples(s);
    }

    /// <summary>フレーム番号 ÷ 1,000,000 が値になる曲（直線なので補間の結果が計算で分かる）</summary>
    public static TrackAudio Ramp(double seconds)
    {
        int frames = (int)(seconds * TrackAudio.SampleRate);
        var s = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            s[2 * i] = s[(2 * i) + 1] = i / 1_000_000f;
        }

        return TrackAudio.FromSamples(s);
    }

    /// <summary>440Hz の正弦波の曲</summary>
    public static TrackAudio Sine(double seconds)
    {
        int frames = (int)(seconds * TrackAudio.SampleRate);
        var s = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            s[2 * i] = s[(2 * i) + 1] = 0.5f * MathF.Sin(2 * MathF.PI * 440 * i / TrackAudio.SampleRate);
        }

        return TrackAudio.FromSamples(s);
    }
}

/// <summary>デッキを動かす手助け。</summary>
internal static class DeckExtensions
{
    /// <summary>音声スレッドの代わりに読み出す（命令が反映される）。</summary>
    public static float[] Pump(this DeckPlayer deck, int frames = 480)
    {
        var buf = new float[frames * 2];
        Assert.Equal(buf.Length, deck.Read(buf));
        return buf;
    }

    /// <summary>曲を読み込んで載せる（停止中になる）。</summary>
    public static async Task<DeckPlayer> LoadedAsync(this DeckPlayer deck, string path = "a.wav")
    {
        var outcome = await deck.LoadAsync(path);
        Assert.Equal(LoadStatus.Loaded, outcome.Status);
        deck.Pump();
        Assert.Equal(DeckState.Paused, deck.State);
        return deck;
    }
}
