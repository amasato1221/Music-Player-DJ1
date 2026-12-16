using System.Text.Json.Nodes;
using Dj1.Analysis.Models;
using Dj1.Analysis.Storage;

namespace Dj1.Analysis.Tests;

/// <summary>解析の結果の保存（テスト仕様書 T-A32〜A41）。</summary>
public sealed class AnalysisStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-analysis-" + Guid.NewGuid().ToString("N"));
    private readonly AnalysisOptions _options = new();

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static AnalysisResult Done(BeatGrid? grid = null, MusicalKey? key = null) =>
        new(AnalysisStatus.Done, 12.5, grid, key, new WaveformData([1, 2], [3, 4], [5, 6]));

    private AnalysisStore Store() => new(_dir);

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void T_A32_フォルダが空なら例外(string folder)
    {
        Assert.Throws<ArgumentException>(() => new AnalysisStore(folder));
        Assert.Throws<ArgumentNullException>(() => new AnalysisStore(null!));
    }

    [Fact]
    public void T_A33_解析できた結果を保存して読み込む()
    {
        var store = Store();
        Assert.Equal(_dir, store.Folder);
        store.Save("t1", Done(new BeatGrid(128, 0.25), new MusicalKey(9, true)), _options);
        Assert.True(File.Exists(store.JsonPath("t1")));
        Assert.True(File.Exists(store.WavePath("t1")));
        Assert.False(File.Exists(store.JsonPath("t1") + ".tmp"));

        var r = store.Load("t1")!;
        Assert.Equal(AnalysisStatus.Done, r.Status);
        Assert.Equal(12.5, r.DurationSeconds);
        Assert.Equal(new BeatGrid(128, 0.25), r.Grid);
        Assert.Equal(new MusicalKey(9, true), r.Key);
        Assert.Equal(new byte[] { 1, 2 }, r.Waveform.Low);
        Assert.Equal(new byte[] { 3, 4 }, r.Waveform.Mid);
        Assert.Equal(new byte[] { 5, 6 }, r.Waveform.High);

        // JSON は人が読める形
        var json = JsonNode.Parse(File.ReadAllText(store.JsonPath("t1")))!;
        Assert.Equal("done", (string?)json["status"]);
        Assert.Equal("Am", (string?)json["key"]);
        Assert.Equal(AnalysisStore.AnalyzerVersion, (int?)json["version"]);
    }

    [Fact]
    public void T_A34_BPMもキーもない結果()
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        var r = store.Load("t1")!;
        Assert.Null(r.Grid);
        Assert.Null(r.Key);
    }

    [Fact]
    public void T_A35_失敗の結果は波形を作らず理由を残す()
    {
        var store = Store();
        store.Save("t1", Done(new BeatGrid(120, 0)), _options);
        store.Save("t1", AnalysisResult.Failed("読めません"), _options);
        Assert.False(File.Exists(store.WavePath("t1")));
        var r = store.Load("t1")!;
        Assert.Equal(AnalysisStatus.Failed, r.Status);
        Assert.Equal("読めません", r.Error);
        Assert.Null(r.Bpm);
        Assert.Equal(0, r.Waveform.Count);

        // 失敗のあとで解析できたら波形を作り直す
        store.Save("t1", Done(), _options);
        Assert.True(File.Exists(store.WavePath("t1")));
    }

    [Fact]
    public void T_A35_理由のない失敗は空の理由になる()
    {
        var store = Store();
        Directory.CreateDirectory(_dir);
        File.WriteAllText(store.JsonPath("t1"), $$"""{"version":{{AnalysisStore.AnalyzerVersion}},"status":"failed"}""");
        Assert.Equal(string.Empty, store.Load("t1")!.Error);
    }

    [Fact]
    public void T_A36_保存していない曲はnull()
    {
        Assert.Null(Store().Load("none"));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("""{"version":999,"status":"done"}""")]
    public void T_A37_壊れた_古い版のJSONはnull(string json)
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        File.WriteAllText(store.JsonPath("t1"), json);
        Assert.Null(store.Load("t1"));
    }

    [Fact]
    public void T_A38_波形ファイルがなければnull()
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        File.Delete(store.WavePath("t1"));
        Assert.Null(store.Load("t1"));
    }

    public static TheoryData<byte[]> BrokenWaves()
    {
        static byte[] Make(Action<BinaryWriter> write)
        {
            using var m = new MemoryStream();
            using (var w = new BinaryWriter(m))
            {
                write(w);
            }

            return m.ToArray();
        }

        return new TheoryData<byte[]>
        {
            // 印が違う
            Make(w => { w.Write("XXXX"u8.ToArray()); w.Write(1); w.Write(150); w.Write(0); }),

            // 版が違う
            Make(w => { w.Write("DJ1W"u8.ToArray()); w.Write(2); w.Write(150); w.Write(0); }),

            // 1 秒の点の数が違う
            Make(w => { w.Write("DJ1W"u8.ToArray()); w.Write(1); w.Write(100); w.Write(0); }),

            // 点の数が負
            Make(w => { w.Write("DJ1W"u8.ToArray()); w.Write(1); w.Write(150); w.Write(-1); }),

            // 点の数と中身の長さが合わない
            Make(w => { w.Write("DJ1W"u8.ToArray()); w.Write(1); w.Write(150); w.Write(2); w.Write(new byte[5]); }),

            // 途中で切れている
            Make(w => { w.Write("DJ1W"u8.ToArray()); w.Write(1); }),
        };
    }

    [Theory]
    [MemberData(nameof(BrokenWaves))]
    public void T_A39_壊れた波形ファイルはnull(byte[] bytes)
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        File.WriteAllBytes(store.WavePath("t1"), bytes);
        Assert.Null(store.Load("t1"));
    }

    [Theory]
    [InlineData(null, 0.5, false)] // BPM なし
    [InlineData(0.0, 0.5, false)] // BPM が 0
    [InlineData(120.0, null, false)] // 最初の拍なし
    [InlineData(120.0, -1.0, false)] // 最初の拍が負
    [InlineData(120.0, 0.5, true)] // 両方正しい
    public void T_A40_JSONの拍の線が正しいときだけ使う(double? bpm, double? first, bool hasGrid)
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        var json = JsonNode.Parse(File.ReadAllText(store.JsonPath("t1")))!.AsObject();
        json["bpm"] = bpm;
        json["firstBeatSec"] = first;
        File.WriteAllText(store.JsonPath("t1"), json.ToJsonString());
        Assert.Equal(hasGrid, store.Load("t1")!.Grid is not null);
    }

    [Theory]
    [InlineData(70, 180, true)]
    [InlineData(80, 180, false)]
    [InlineData(70, 160, false)]
    public void T_A41_BPMの範囲が同じときだけ最新とみなす(int min, int max, bool current)
    {
        var store = Store();
        store.Save("t1", Done(new BeatGrid(128, 0)), _options);
        Assert.Equal(current, store.LoadCurrent("t1", new AnalysisOptions(min, max)) is not null);
        Assert.Null(store.LoadCurrent("none", _options));
        Assert.Throws<ArgumentNullException>(() => store.LoadCurrent("t1", null!));
    }

    [Fact]
    public void T_A41_消す()
    {
        var store = Store();
        store.Save("t1", Done(), _options);
        store.Delete("t1");
        Assert.False(File.Exists(store.JsonPath("t1")));
        Assert.False(File.Exists(store.WavePath("t1")));
        store.Delete("t1");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("a\0b")]
    public void T_A41_ファイル名に使えないIDは例外(string id)
    {
        Assert.Throws<ArgumentException>(() => Store().JsonPath(id));
    }

    [Fact]
    public void T_A41_保存の引数がnullなら例外()
    {
        Assert.Throws<ArgumentNullException>(() => Store().Save("t1", null!, _options));
        Assert.Throws<ArgumentNullException>(() => Store().Save("t1", Done(), null!));
    }
}
