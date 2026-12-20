using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Import;

/// <summary>P1 のパート分離の結果 1 つ（取り込む前に確かめる内容）。</summary>
/// <param name="Folder">結果のフォルダ</param>
/// <param name="SongName">曲名（P1 の記録があれば分離した曲のファイル名、なければフォルダ名）</param>
/// <param name="SeparatedAtUtc">分離した日時</param>
/// <param name="Parts">DJ1 の 4 パートに直したもの</param>
/// <param name="SourcePath">分離した元の曲（P1 の記録から。記録が無ければ null）</param>
/// <param name="Track">元の曲がライブラリにあればその曲</param>
public sealed record P1StemCandidate(
    string Folder,
    string SongName,
    DateTime SeparatedAtUtc,
    IReadOnlyList<StemPart> Parts,
    string? SourcePath,
    LibraryTrack? Track)
{
    /// <summary>元の曲が分かっている（ライブラリにある、または記録の曲ファイルがある）</summary>
    public bool HasKnownSource => Track is not null || SourcePath is not null;
}

/// <summary>取り込みの結果の種類。</summary>
public enum StemImportStatus
{
    /// <summary>取り込んだ</summary>
    Imported,

    /// <summary>元の曲が分からない（ライブラリにも無く、ファイルも見つからない）</summary>
    TrackNotFound,

    /// <summary>パートの長さが元の曲と合わない（±0.1 秒を超える）</summary>
    LengthMismatch,

    /// <summary>パートか元の曲の長さを読めない</summary>
    Unreadable,
}

/// <summary>取り込みの結果。</summary>
/// <param name="Status">種類</param>
/// <param name="Track">結び付けた曲（元の曲が分からなければ null）</param>
/// <param name="Set">作ったパートの組（取り込めなければ null）</param>
/// <param name="ProblemFile">長さが合わない・読めないファイル（なければ null）</param>
public sealed record StemImportResult(StemImportStatus Status, LibraryTrack? Track, StemSet? Set, string? ProblemFile);

/// <summary>
/// P1 のパート分離の結果を、元の曲と結び付けてパートの組（created_by=p1）として取り込む（L-03、詳細設計書 6.2）。
/// - 元の曲は P1 の記録（separation.json）から探す。記録が無い結果は本人が曲を選ぶ。
/// - 元の曲がライブラリに無くファイルがあれば、「P1 から」の曲としてライブラリに加える。
/// - パートの長さが元の曲と ±0.1 秒以内で合うものだけ受け付ける。
/// - ファイルは P1 のフォルダのまま使う（写さない）。
/// </summary>
public sealed class P1StemImporter
{
    /// <summary>長さが合うとみなす差（秒）</summary>
    public const double LengthToleranceSec = 0.1;

    private readonly MusicLibrary _library;
    private readonly StemResultCatalog _catalog;
    private readonly Func<string, double?> _readDuration;
    private readonly Func<string, bool> _fileExists;
    private readonly TimeProvider _time;

    /// <summary>作成する。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="catalog">P1 の分離の結果を読む部品</param>
    /// <param name="readDuration">音声ファイルの長さ（秒）を読む。読めなければ null</param>
    /// <param name="fileExists">ファイルがあるか（null なら File.Exists）</param>
    /// <param name="time">時刻（null なら本物の時刻）</param>
    public P1StemImporter(
        MusicLibrary library,
        StemResultCatalog catalog,
        Func<string, double?> readDuration,
        Func<string, bool>? fileExists = null,
        TimeProvider? time = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _readDuration = readDuration ?? throw new ArgumentNullException(nameof(readDuration));
        _fileExists = fileExists ?? File.Exists;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>P1 の保存先の中の結果の一覧（新しい順）。保存先が無ければ空。</summary>
    /// <param name="saveFolder">P1 のパート分離の保存先</param>
    public IReadOnlyList<P1StemCandidate> List(string saveFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveFolder);
        return [.. _catalog.List(saveFolder).Select(ToCandidate)];
    }

    /// <summary>1 つのフォルダを結果として読む（パートのファイルが 1 つも無ければ null）。</summary>
    /// <param name="folder">結果のフォルダ</param>
    public P1StemCandidate? Inspect(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        StemResultEntry? entry = _catalog.Load(folder);
        return entry is null ? null : ToCandidate(entry);
    }

    /// <summary>
    /// 取り込む。trackId を渡せばその曲に結び付け、渡さなければ結果の元の曲に結び付ける。同じ曲に組があれば置き換える。
    /// </summary>
    /// <param name="candidate">結果</param>
    /// <param name="trackId">結び付ける曲（null なら元の曲）</param>
    public StemImportResult Import(P1StemCandidate candidate, string? trackId = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        LibraryTrack? track = ResolveTrack(candidate, trackId);
        if (track is null)
        {
            return new StemImportResult(StemImportStatus.TrackNotFound, null, null, null);
        }

        double? expected = track.DurationSec > 0 ? track.DurationSec : _readDuration(track.Path);
        if (expected is null)
        {
            return new StemImportResult(StemImportStatus.Unreadable, track, null, track.Path);
        }

        foreach (string file in candidate.Parts.SelectMany(p => p.Files))
        {
            double? length = _readDuration(file);
            if (length is null)
            {
                return new StemImportResult(StemImportStatus.Unreadable, track, null, file);
            }

            if (Math.Abs(length.Value - expected.Value) > LengthToleranceSec)
            {
                return new StemImportResult(StemImportStatus.LengthMismatch, track, null, file);
            }
        }

        var set = new StemSet
        {
            TrackId = track.Id,
            Folder = candidate.Folder,
            Parts = [.. candidate.Parts.Select(p => new StemPart { Kind = p.Kind, Files = [.. p.Files] })],
            CreatedBy = StemCreators.P1,
            CreatedAt = _time.GetLocalNow(),
        };
        _library.Stems.Set(set);
        return new StemImportResult(StemImportStatus.Imported, track, set, null);
    }

    private P1StemCandidate ToCandidate(StemResultEntry entry)
    {
        string? source = entry.Record?.SourcePath is { Length: > 0 } recorded ? recorded : null;
        LibraryTrack? track = source is null ? null : _library.Tracks.FindByPath(source);
        string? knownSource = track is not null || (source is not null && _fileExists(source)) ? source : null;
        return new P1StemCandidate(entry.Folder, entry.SongName, entry.SeparatedAtUtc, StemParts.Build(entry.Files), knownSource, track);
    }

    private LibraryTrack? ResolveTrack(P1StemCandidate candidate, string? trackId)
    {
        if (trackId is not null)
        {
            return _library.Tracks.Get(trackId);
        }

        if (candidate.SourcePath is null)
        {
            return null;
        }

        // 一覧を作った後にライブラリへ入った・外れたことがあるので、ここで探し直す
        LibraryTrack? existing = _library.Tracks.FindByPath(candidate.SourcePath);
        if (existing is not null)
        {
            return existing;
        }

        if (!_fileExists(candidate.SourcePath) || !SupportedAudioFormats.IsSupported(candidate.SourcePath))
        {
            return null;
        }

        TrackTags tags = _library.TagReader.Read(candidate.SourcePath) ?? TrackTags.FromFileName(candidate.SourcePath);
        return _library.Tracks.Add(candidate.SourcePath, tags, TrackSources.P1);
    }
}
