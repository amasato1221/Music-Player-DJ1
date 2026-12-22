using Dj1.Engine.Recording;

namespace Dj1.Engine.Tests.Recording;

/// <summary>曲目の記録と曲目リスト（録音 テスト仕様書 T-R41〜R58）。</summary>
public class TracklistTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static DeckPlayState D(int deck, string? path, bool audible, string title = "曲", string artist = "人") =>
        new(deck, path, title, artist, audible);

    [Fact]
    public void T_R41_30秒以上鳴った曲だけ_初めて鳴った時刻で並ぶ()
    {
        var b = new TracklistBuilder();
        b.Update(S(0), [D(1, "a", true, "A"), D(2, "b", false, "B")]);
        b.Update(S(10), [D(1, "a", true, "A"), D(2, "b", true, "B")]);
        b.Update(S(39), [D(1, "a", false, "A"), D(2, "b", true, "B")]);
        var entries = b.Entries();
        Assert.Equal(["A"], entries.Select(e => e.Title));
        Assert.Equal(S(0), entries[0].Start);
        Assert.Equal(S(39), entries[0].AudibleTime);
        Assert.Equal(1, entries[0].Deck);
        Assert.Equal("a", entries[0].TrackPath);
        b.Update(S(40), [D(1, "a", false, "A"), D(2, "b", true, "B")]);
        Assert.Equal(["A", "B"], b.Entries().Select(e => e.Title));
        Assert.Equal(S(30), b.Entries()[1].AudibleTime);
        Assert.Equal(S(10), b.Entries()[1].Start);
    }

    [Fact]
    public void T_R42_曲が替わったら別の行_同じ曲の載せ直しも別の行()
    {
        var b = new TracklistBuilder();
        b.Update(S(0), [D(1, "a", true, "A1")]);
        b.Update(S(30), [D(1, null, false)]);
        b.Update(S(40), [D(1, "a", true, "A2")]);
        b.Update(S(80), [D(1, "c", false, "C")]);
        var entries = b.Entries();
        Assert.Equal(["A1", "A2"], entries.Select(e => e.Title));
        Assert.Equal([S(0), S(40)], entries.Select(e => e.Start));
    }

    [Fact]
    public void T_R43_一度も鳴らない曲は入らない()
    {
        var b = new TracklistBuilder();
        b.Update(S(0), [D(1, "a", false)]);
        b.Update(S(100), [D(1, "a", false)]);
        Assert.Empty(b.Entries());
    }

    [Fact]
    public void T_R44_時刻が戻ったら足さない_同じ時刻はデッキの順()
    {
        var b = new TracklistBuilder();
        b.Update(S(10), [D(2, "b", true, "B"), D(1, "a", true, "A")]);
        b.Update(S(5), [D(2, "b", true, "B"), D(1, "a", true, "A")]);
        Assert.Empty(b.Entries());
        b.Update(S(40), [D(2, "b", true, "B"), D(1, "a", true, "A")]);
        Assert.Equal(["A", "B"], b.Entries().Select(e => e.Title));
        Assert.Throws<ArgumentNullException>(() => b.Update(S(0), null!));
    }

    [Fact]
    public void T_R45_渡されなかった間は数えない()
    {
        var b = new TracklistBuilder();
        b.Update(S(0), [D(1, "a", true)]);
        b.Update(S(60), []);
        Assert.Empty(b.Entries());
        b.Update(S(89), [D(1, "a", true)]);
        Assert.Empty(b.Entries());
        b.Update(S(90), [D(1, "a", true)]);
        Assert.Equal(S(30), b.Entries()[0].AudibleTime);
    }

    private static RecordingResult Rec(params double[] durations) =>
        new([.. durations.Select((_, i) => MixWavWriter.FilePath("f", "mix", i + 1))], [.. durations.Select(S)], S(durations.Sum()), 0, null);

    [Fact]
    public void T_R46_CUEシート_アーティストなし_引用符と改行の置き換え()
    {
        var entries = new List<TracklistEntry>
        {
            new(S(0), "Neon \"Harbor\"", "Kaito", "p1", 1, S(60)),
            new(S(65.5), "行\r\n替え", "", "p2", 2, S(60)),
        };
        string cue = MixTracklistWriter.BuildCue(Rec(3600), "夜の\"ミックス\"", entries);
        Assert.Equal(
            "PERFORMER \"DJ1\"\r\nTITLE \"夜の'ミックス'\"\r\nFILE \"mix.wav\" WAVE\r\n" +
            "  TRACK 01 AUDIO\r\n    TITLE \"Neon 'Harbor'\"\r\n    PERFORMER \"Kaito\"\r\n    INDEX 01 00:00:00\r\n" +
            "  TRACK 02 AUDIO\r\n    TITLE \"行  替え\"\r\n    INDEX 01 01:05:37\r\n",
            cue);
    }

    [Fact]
    public void T_R47_分かれたファイルではそのファイルの中の時刻()
    {
        var entries = new List<TracklistEntry>
        {
            new(S(10), "A", "x", "p", 1, S(60)),
            new(S(130), "B", "x", "p", 1, S(60)),
            new(S(400), "C", "x", "p", 1, S(60)),
        };
        string cue = MixTracklistWriter.BuildCue(Rec(100, 100, 100), "t", entries);
        Assert.Contains("FILE \"mix.wav\" WAVE\r\n  TRACK 01", cue, StringComparison.Ordinal);
        Assert.Contains("FILE \"mix (2).wav\" WAVE\r\n  TRACK 02 AUDIO\r\n    TITLE \"B\"\r\n    PERFORMER \"x\"\r\n    INDEX 01 00:30:00", cue, StringComparison.Ordinal);
        Assert.Contains("FILE \"mix (3).wav\" WAVE\r\n  TRACK 03 AUDIO\r\n    TITLE \"C\"\r\n    PERFORMER \"x\"\r\n    INDEX 01 03:20:00", cue, StringComparison.Ordinal);
    }

    [Fact]
    public void T_R48_ファイルの位置の求め方()
    {
        Assert.Equal((0, S(5)), MixTracklistWriter.Locate([S(10), S(10)], S(5)));
        Assert.Equal((1, S(0)), MixTracklistWriter.Locate([S(10), S(10)], S(10)));
        Assert.Equal((1, S(15)), MixTracklistWriter.Locate([S(10), S(10)], S(25)));
        Assert.Equal((0, S(3)), MixTracklistWriter.Locate([], S(3)));
    }

    [Fact]
    public void T_R49_CUEの時刻()
    {
        Assert.Equal("00:00:00", MixTracklistWriter.CueTime(S(-1)));
        Assert.Equal("00:01:74", MixTracklistWriter.CueTime(S(1.999)));
        Assert.Equal("125:00:00", MixTracklistWriter.CueTime(S(7500)));
    }

    [Fact]
    public void T_R50_文字の曲目_1時間未満は分秒()
    {
        var entries = new List<TracklistEntry>
        {
            new(S(0), "A", "X", "p", 1, S(60)),
            new(S(348), "B", "", "p", 1, S(60)),
        };
        Assert.Equal("00:00 X - A\r\n05:48 B\r\n", MixTracklistWriter.BuildText(entries));
    }

    [Fact]
    public void T_R51_文字の曲目_1時間を超えたら全行を時分秒()
    {
        var entries = new List<TracklistEntry>
        {
            new(S(5), "A", "X", "p", 1, S(60)),
            new(S(3725), "B\nC", "Y", "p", 1, S(60)),
        };
        Assert.Equal("0:00:05 X - A\r\n1:02:05 Y - B C\r\n", MixTracklistWriter.BuildText(entries));
    }

    [Fact]
    public void T_R52_2つのファイルをBOM付きUTF8で書く()
    {
        using var temp = new TempFolder();
        var rec = new RecordingResult([Path.Combine(temp.Path, "夜.wav")], [S(60)], S(60), 0, null);
        var (cue, text) = MixTracklistWriter.Write(rec, "夜", [new(S(0), "曲", "人", "p", 1, S(40))]);
        Assert.Equal(Path.Combine(temp.Path, "夜.cue"), cue);
        Assert.Equal(Path.Combine(temp.Path, "夜.txt"), text);
        byte[] bytes = File.ReadAllBytes(text);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("00:00 人 - 曲\r\n", File.ReadAllText(text));
        Assert.Contains("FILE \"夜.wav\" WAVE", File.ReadAllText(cue), StringComparison.Ordinal);
    }

    [Fact]
    public void T_R53_曲目の書き出しの引数の確認()
    {
        var empty = new RecordingResult([], [], S(0), 0, null);
        Assert.Throws<ArgumentNullException>(() => MixTracklistWriter.Write(null!, "t", []));
        Assert.Throws<ArgumentNullException>(() => MixTracklistWriter.Write(empty, "t", null!));
        Assert.Throws<ArgumentException>(() => MixTracklistWriter.Write(empty, "t", []));
        Assert.Throws<ArgumentNullException>(() => MixTracklistWriter.BuildCue(null!, "t", []));
        Assert.Throws<ArgumentNullException>(() => MixTracklistWriter.BuildCue(empty, "t", null!));
        Assert.Throws<ArgumentNullException>(() => MixTracklistWriter.BuildText(null!));
        Assert.Equal(string.Empty, MixTracklistWriter.BuildText([]));
    }

    [Fact]
    public void T_R54_曲が無いCUEは見出しだけ()
    {
        Assert.Equal("PERFORMER \"DJ1\"\r\nTITLE \"t\"\r\n", MixTracklistWriter.BuildCue(Rec(10), "t", []));
    }
}
