using Dj1.Engine.Decks;

namespace Dj1.Engine.Tests.Decks;

/// <summary>パートで鳴らす曲とパート別の音量（F-22、P1連携_テスト仕様書 3.6、T-E01〜E12）。</summary>
public class DeckStemTests
{
    private const int Vocals = 0;
    private const int Drums = 1;
    private const int Bass = 2;
    private const int Other = 3;

    private readonly FakeDecoder _decoder = new();

    /// <summary>ファイル名ごとの一定値の曲（"v0.1" なら 0.1、長さは秒）</summary>
    public DeckStemTests()
    {
        _decoder.Handler = (path, _) =>
        {
            string[] parts = path.Split('_');
            return Tracks.Constant(parts.Length > 1 ? double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 1.0, float.Parse(parts[0][1..], System.Globalization.CultureInfo.InvariantCulture));
        };
    }

    private static IReadOnlyList<IReadOnlyList<string>?> Parts(string? vocals, string? drums, string? bass, params string[] other) =>
        [vocals is null ? null : [vocals], drums is null ? null : [drums], bass is null ? null : [bass], other];

    [Fact]
    public void T_E01_パートを足し合わせ16bitで持つ_無いパートは鳴らない()
    {
        var stems = StemAudio.Build(Parts("v0.1", null, "b0.2", "o0.05", "g0.05"), p => _decoder.Decode(p, default));
        Assert.True(stems.HasPart(Vocals));
        Assert.False(stems.HasPart(Drums));
        Assert.True(stems.HasPart(Other));
        Assert.False(stems.HasPart(-1));
        Assert.False(stems.HasPart(4));
        Assert.Equal(48000, stems.FrameCount);
        float[] unity = [1, 1, 1, 1];
        Assert.Equal(0.4f, stems.Sample(0, 0, unity), 3);
        Assert.Equal(0.1f, stems.Sample(100, 1, [1, 1, 0, 0]), 3);
        Assert.Equal(0.25f, stems.Sample(100, 1, [0.5f, 1, 0.5f, 1]), 3);
    }

    [Fact]
    public void T_E02_足して1を超えた分は端に収め_短いパートの先は無音()
    {
        var stems = StemAudio.Build(Parts("v0.9_2", null, null, "o0.9_1", "g0.9_1", "p-0.1_0.5"), p => _decoder.Decode(p, default));
        Assert.Equal(96000, stems.FrameCount);
        float[] unity = [1, 1, 1, 1];
        Assert.Equal(0.9f + (32767f / 32768f), stems.Sample(0, 0, unity), 3);   // その他は 1.7 を端に収める
        Assert.Equal(0.9f, stems.Sample(60000, 0, unity), 3);               // その他（1 秒）は終わって無音
        Assert.Equal(0f, stems.Sample(60000, 0, [0, 0, 0, 1]), 3);            // その他のファイルはすべて終わった
    }

    [Fact]
    public void T_E03_負の端も収める_パートが1つも無ければ例外_引数の誤り()
    {
        var stems = StemAudio.Build(Parts(null, "d-0.8", null, "o-0.8"), p => _decoder.Decode(p, default));
        Assert.Equal(-0.8f, stems.Sample(0, 0, [1, 1, 1, 0]), 3);
        Assert.Equal(-0.8f, stems.Sample(0, 0, [1, 0, 1, 1]), 3);
        var deep = StemAudio.Build(Parts(null, null, null, "o-0.8", "g-0.8"), p => _decoder.Decode(p, default));
        Assert.Equal(-1f, deep.Sample(0, 0, [1, 1, 1, 1]), 3);

        Assert.Throws<TrackLoadException>(() => StemAudio.Build(Parts(null, null, null), p => _decoder.Decode(p, default)));
        Assert.Throws<ArgumentNullException>(() => StemAudio.Build(null!, p => _decoder.Decode(p, default)));
        Assert.Throws<ArgumentNullException>(() => StemAudio.Build(Parts("v0.1", null, null), null!));
        Assert.Throws<ArgumentException>(() => StemAudio.Build([["v0.1"]], p => _decoder.Decode(p, default)));
    }

    [Fact]
    public void T_E04_パートの曲は元の音を持たず長さと波形はパートから()
    {
        var track = ((ITrackDecoder)_decoder).DecodeStems(Parts("v0.25_2", "d0.25_1", null), default);
        Assert.True(track.HasStems);
        Assert.NotNull(track.Stems);
        Assert.Empty(track.Samples);
        Assert.Equal(96000, track.FrameCount);
        Assert.Equal(2.0, track.DurationSeconds);
        var peaks = track.BuildOverview(2);
        Assert.Equal(0.5f, peaks[0], 3);
        Assert.Equal(0.25f, peaks[1], 3);
        Assert.Throws<ArgumentNullException>(() => TrackAudio.FromStems(null!));

        var plain = Tracks.Constant(1, 0.3f);
        Assert.False(plain.HasStems);
        Assert.Equal(0.3f, plain.Sample(10, 1, [0, 0, 0, 0]));   // パートの無い曲では音量を使わない
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task T_E05_パートの曲を載せて鳴らす(bool keyLock)
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = keyLock };
        Assert.False(deck.HasStems);
        var outcome = await deck.LoadStemsAsync(Parts("v0.1", "d0.1", "b0.1", "o0.1"));
        Assert.Equal(LoadStatus.Loaded, outcome.Status);
        deck.Pump();
        Assert.True(deck.HasStems);
        deck.PlayPause();
        deck.Pump(4800);
        float[] buf = deck.Pump(480);
        Assert.Equal(0.4f, buf[^1], 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task T_E06_ミュートは5ミリ秒かけて音を下げ戻すと上がる(bool keyLock)
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = keyLock };
        await deck.LoadStemsAsync(Parts("v0.2_4", "d0.2_4", null));
        deck.Pump();
        deck.PlayPause();
        deck.Pump(9600);
        deck.SetStemLevel(Vocals, 0);
        Assert.Equal(0f, deck.GetStemLevel(Vocals));
        float[] after = deck.Pump(9600);
        Assert.Equal(0.2f, after[^1], 2);
        deck.SetStemLevel(Vocals, 1);
        float[] back = deck.Pump(9600);
        Assert.Equal(0.4f, back[^1], 2);
        if (!keyLock)
        {
            // 下げ始めの 1 フレーム目はほとんど変わらない（いきなり 0 にしない）
            deck.SetStemLevel(Vocals, 0);
            float[] first = deck.Pump(1);
            Assert.True(first[0] > 0.39f);
        }
    }

    [Theory]
    [InlineData(-0.5f, 0f)]
    [InlineData(0.3f, 0.3f)]
    [InlineData(2f, 1f)]
    [InlineData(float.NaN, 1f)]
    public void T_E07_音量は0から1に収めNaNは1(float level, float expected)
    {
        var deck = new DeckPlayer(1, _decoder);
        Assert.Equal(1f, deck.GetStemLevel(Other));
        deck.SetStemLevel(Other, level);
        Assert.Equal(expected, deck.GetStemLevel(Other));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void T_E08_パートの番号は0から3(int part)
    {
        var deck = new DeckPlayer(1, _decoder);
        Assert.Throws<ArgumentOutOfRangeException>(() => deck.GetStemLevel(part));
        Assert.Throws<ArgumentOutOfRangeException>(() => deck.SetStemLevel(part, 1));
        Assert.Throws<ArgumentNullException>(() => { _ = deck.LoadStemsAsync(null!); });
    }

    [Fact]
    public async Task T_E09_載せる前に決めた音量で最初から鳴る()
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = false };
        deck.SetStemLevel(Bass, 0);
        await deck.LoadStemsAsync(Parts(null, null, "b0.3", "o0.1"));
        deck.Pump();
        deck.PlayPause();
        deck.Pump(480);
        float[] buf = deck.Pump(10);
        Assert.Equal(0.1f, buf[0], 2);
    }

    [Fact]
    public async Task T_E10_再生中はパートの曲も読み込まない_読めなければ失敗()
    {
        var deck = new DeckPlayer(1, _decoder);
        await deck.LoadedAsync("v0.5");
        deck.PlayPause();
        deck.Pump();
        Assert.Equal(LoadStatus.Busy, (await deck.LoadStemsAsync(Parts("v0.1", null, null))).Status);
        deck.PlayPause();
        deck.Pump();
        var failed = await deck.LoadStemsAsync(Parts(null, null, null));
        Assert.Equal(LoadStatus.Failed, failed.Status);
        Assert.Equal("パートが入っていません", failed.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task T_E11_パートの曲でもループのつなぎ目を混ぜる(bool keyLock)
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = keyLock };
        await deck.LoadStemsAsync(Parts("v0.1_3", "d0.1_3", null));
        deck.Pump();
        deck.SetLoop(0.5, 1.0);
        deck.PlayPause();
        for (int i = 0; i < 20; i++)
        {
            deck.Pump(4800);
        }

        Assert.True(deck.IsLooping);
        float[] buf = deck.Pump(480);
        Assert.Equal(0.2f, buf[^1], 2);
        Assert.InRange(deck.PositionSeconds, 0.5, 1.0);
    }

    [Fact]
    public async Task T_E12_ループの終わりが曲の終わりならつなぎ目の続きは無音()
    {
        var deck = new DeckPlayer(1, _decoder) { KeyLock = true };
        await deck.LoadStemsAsync(Parts("v0.1_1", null, null));
        deck.Pump();
        deck.SetLoop(0.5, 1.0);
        deck.PlayPause();
        for (int i = 0; i < 20; i++)
        {
            deck.Pump(4800);
        }

        Assert.True(deck.IsLooping);
    }
}
