using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dj1.Analysis.Models;

namespace Dj1.Analysis.Storage;

/// <summary>解析の結果の保存先の約束事（順番待ちから使う。テストでは偽物に差し替える）。</summary>
public interface IAnalysisStore
{
    /// <summary>保存する。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="result">結果</param>
    /// <param name="options">解析したときの条件</param>
    void Save(string trackId, AnalysisResult result, AnalysisOptions options);

    /// <summary>最新の結果を読み込む。なければ null。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="options">今の条件</param>
    AnalysisResult? LoadCurrent(string trackId, AnalysisOptions options);

    /// <summary>曲の結果を消す。</summary>
    /// <param name="trackId">曲の ID</param>
    void Delete(string trackId);
}

/// <summary>
/// 解析の結果を analysis/ フォルダに曲ごとに保存する（詳細設計書 4.1）。
/// - &lt;曲の ID&gt;.json … 状態・BPM・最初の拍・キー・長さ・解析の版・BPM の範囲
/// - &lt;曲の ID&gt;.dj1wave … 波形（3 帯域。失敗のときは作らない）
/// 書き込みは一時ファイルに書いてから置き換える（途中で止まっても壊れた結果を残さない）。
/// </summary>
public sealed class AnalysisStore : IAnalysisStore
{
    /// <summary>解析のやり方の版（やり方を変えたら上げ、古い結果は解析し直す）</summary>
    public const int AnalyzerVersion = 1;

    /// <summary>波形ファイルの先頭の印</summary>
    internal static readonly byte[] WaveMagic = "DJ1W"u8.ToArray();

    /// <summary>波形ファイルの形式の版</summary>
    internal const int WaveFormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>作成する。</summary>
    /// <param name="folder">保存先のフォルダ（なければ保存時に作る）</param>
    public AnalysisStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = folder;
    }

    /// <summary>保存先のフォルダ</summary>
    public string Folder { get; }

    /// <summary>保存する。</summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="result">結果</param>
    /// <param name="options">解析したときの条件</param>
    public void Save(string trackId, AnalysisResult result, AnalysisOptions options)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);
        string json = JsonPath(trackId);
        Directory.CreateDirectory(Folder);
        if (result.Status == AnalysisStatus.Done)
        {
            WriteAtomically(WavePath(trackId), stream => WriteWave(stream, result.Waveform));
        }
        else
        {
            File.Delete(WavePath(trackId));
        }

        var doc = new StoredResult
        {
            Version = AnalyzerVersion,
            Status = result.Status,
            DurationSec = result.DurationSeconds,
            Bpm = result.Grid?.Bpm,
            FirstBeatSec = result.Grid?.FirstBeatSeconds,
            Key = result.Key?.Name,
            BpmMin = options.BpmMin,
            BpmMax = options.BpmMax,
            Error = result.Error,
        };
        WriteAtomically(json, stream => JsonSerializer.Serialize(stream, doc, JsonOptions));
    }

    /// <summary>
    /// 読み込む。保存されていない・壊れている・古い版のときは null（解析し直す）。
    /// </summary>
    /// <param name="trackId">曲の ID</param>
    public AnalysisResult? Load(string trackId) => Read(trackId)?.Result;

    /// <summary>
    /// 最新の結果（同じ解析の版・同じ BPM の範囲で保存したもの。失敗の結果も含む）を読み込む。なければ null（解析し直す）。
    /// </summary>
    /// <param name="trackId">曲の ID</param>
    /// <param name="options">今の条件</param>
    public AnalysisResult? LoadCurrent(string trackId, AnalysisOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var stored = Read(trackId);
        return stored is not null && stored.Value.Doc.BpmMin == options.BpmMin && stored.Value.Doc.BpmMax == options.BpmMax
            ? stored.Value.Result
            : null;
    }

    /// <summary>曲の結果を消す（なければ何もしない）。</summary>
    /// <param name="trackId">曲の ID</param>
    public void Delete(string trackId)
    {
        File.Delete(JsonPath(trackId));
        File.Delete(WavePath(trackId));
    }

    /// <summary>結果の JSON の場所。</summary>
    /// <param name="trackId">曲の ID</param>
    public string JsonPath(string trackId) => Path.Combine(Folder, CheckId(trackId) + ".json");

    /// <summary>波形ファイルの場所。</summary>
    /// <param name="trackId">曲の ID</param>
    public string WavePath(string trackId) => Path.Combine(Folder, CheckId(trackId) + ".dj1wave");

    /// <summary>波形を書く（印・版・1 秒の点の数・点の数・低・中・高）。</summary>
    internal static void WriteWave(Stream stream, WaveformData wave)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(WaveMagic);
        w.Write(WaveFormatVersion);
        w.Write(WaveformData.PointsPerSecond);
        w.Write(wave.Count);
        w.Write([.. wave.Low]);
        w.Write([.. wave.Mid]);
        w.Write([.. wave.High]);
    }

    /// <summary>波形を読む。形が違えば null。</summary>
    internal static WaveformData? ReadWave(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!r.ReadBytes(4).AsSpan().SequenceEqual(WaveMagic)
                || r.ReadInt32() != WaveFormatVersion
                || r.ReadInt32() != WaveformData.PointsPerSecond)
            {
                return null;
            }

            int count = r.ReadInt32();
            if (count < 0 || (long)count * 3 != stream.Length - stream.Position)
            {
                return null;
            }

            return new WaveformData(r.ReadBytes(count), r.ReadBytes(count), r.ReadBytes(count));
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    private (StoredResult Doc, AnalysisResult Result)? Read(string trackId)
    {
        string json = JsonPath(trackId);
        if (!File.Exists(json))
        {
            return null;
        }

        StoredResult? doc;
        try
        {
            using var stream = File.OpenRead(json);
            doc = JsonSerializer.Deserialize<StoredResult>(stream, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        if (doc is null || doc.Version != AnalyzerVersion)
        {
            return null;
        }

        if (doc.Status == AnalysisStatus.Failed)
        {
            return (doc, AnalysisResult.Failed(doc.Error ?? string.Empty));
        }

        WaveformData? wave = null;
        if (File.Exists(WavePath(trackId)))
        {
            using var stream = File.OpenRead(WavePath(trackId));
            wave = ReadWave(stream);
        }

        if (wave is null)
        {
            return null;
        }

        BeatGrid? grid = doc.Bpm is > 0 && doc.FirstBeatSec is >= 0
            ? new BeatGrid(doc.Bpm.Value, doc.FirstBeatSec.Value)
            : null;
        var result = new AnalysisResult(AnalysisStatus.Done, doc.DurationSec, grid, MusicalKey.ParseName(doc.Key), wave);
        return (doc, result);
    }

    private static string CheckId(string trackId)
    {
        // 曲の ID はファイル名に使うので、フォルダの区切りなどを含むものは受け付けない（Windows で使えない \ と : は Mac でも断る）
        if (string.IsNullOrWhiteSpace(trackId)
            || trackId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || trackId.IndexOfAny(['\\', ':']) >= 0)
        {
            throw new ArgumentException("曲の ID をファイル名に使えません。", nameof(trackId));
        }

        return trackId;
    }

    private static void WriteAtomically(string path, Action<Stream> write)
    {
        string temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            write(stream);
        }

        File.Move(temp, path, overwrite: true);
    }

    /// <summary>JSON の中身。</summary>
    internal sealed class StoredResult
    {
        public int Version { get; set; }

        public AnalysisStatus Status { get; set; }

        public double DurationSec { get; set; }

        public double? Bpm { get; set; }

        public double? FirstBeatSec { get; set; }

        public string? Key { get; set; }

        public int BpmMin { get; set; }

        public int BpmMax { get; set; }

        public string? Error { get; set; }
    }
}
