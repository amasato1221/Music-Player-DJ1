namespace Dj1.Analysis.Models;

/// <summary>解析の結果の状態。</summary>
public enum AnalysisStatus
{
    /// <summary>解析できた（BPM・キーは音によっては null のこともある）</summary>
    Done,

    /// <summary>解析に失敗した（BPM・キーは「—」。右クリックで再解析）</summary>
    Failed,
}

/// <summary>
/// 1 曲の解析の結果。
/// </summary>
/// <param name="Status">状態</param>
/// <param name="DurationSeconds">曲の長さ（秒）</param>
/// <param name="Grid">拍の線（拍が見つからなければ null）</param>
/// <param name="Key">キー（音がなければ null）</param>
/// <param name="Waveform">波形</param>
/// <param name="Error">失敗の理由（失敗のときだけ）</param>
public sealed record AnalysisResult(
    AnalysisStatus Status,
    double DurationSeconds,
    BeatGrid? Grid,
    MusicalKey? Key,
    WaveformData Waveform,
    string? Error = null)
{
    /// <summary>失敗の結果を作る。</summary>
    /// <param name="error">理由</param>
    public static AnalysisResult Failed(string error) => new(AnalysisStatus.Failed, 0, null, null, WaveformData.Empty, error);

    /// <summary>BPM（拍の線がなければ null）</summary>
    public double? Bpm => Grid?.Bpm;
}

/// <summary>
/// 解析の条件（設定の "analysis" 節から作る）。
/// </summary>
/// <param name="BpmMin">BPM の範囲の下限</param>
/// <param name="BpmMax">BPM の範囲の上限</param>
public sealed record AnalysisOptions(int BpmMin = 70, int BpmMax = 180);
