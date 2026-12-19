using Dj1.Core.Logging;
using Dj1.Library.Models;
using Dj1.Library.Storage;
using MusicSoftware.Core.Logging;

namespace Dj1.Library.Scanning;

/// <summary>フォルダを調べた結果の件数。</summary>
/// <param name="Added">新しく入れた曲</param>
/// <param name="Relocated">場所が変わっていて、探し直して見つけた曲</param>
/// <param name="Restored">見つからなかったが、また見つかった曲</param>
/// <param name="NewlyMissing">今回見つからなくなった曲</param>
/// <param name="MissingFolders">見つからない登録フォルダ</param>
/// <param name="Cancelled">途中で止めたか</param>
public sealed record ScanResult(
    int Added,
    int Relocated,
    int Restored,
    int NewlyMissing,
    IReadOnlyList<string> MissingFolders,
    bool Cancelled);

/// <summary>
/// 登録フォルダを調べて曲を取り込む（詳細設計書 5.2）。起動時と「再読み込み」で呼ぶ（常に見張りはしない、2026-12-15 本人了承）。
/// 消えた曲は消さずに「見つからない」印を付け、場所が変わった曲は曲名＋長さ ±0.5 秒で探し直す。
/// </summary>
public sealed class FolderScanner
{
    private static readonly EnumerationOptions Enumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private readonly TrackRepository _tracks;
    private readonly ITagReader _tags;
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    /// <param name="tracks">曲の一覧</param>
    /// <param name="tags">タグを読む部品</param>
    /// <param name="logger">ログ</param>
    public FolderScanner(TrackRepository tracks, ITagReader tags, IAppLogger logger)
    {
        _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger is TaggedLogger ? logger : new TaggedLogger(logger);
    }

    /// <summary>
    /// 調べる。保存は最後に 1 回だけ行う。止めたときもそこまでの結果は残す。
    /// </summary>
    /// <param name="folders">登録フォルダ</param>
    /// <param name="cancellationToken">止める合図</param>
    public ScanResult Scan(IEnumerable<string> folders, CancellationToken cancellationToken = default) =>
        Scan(folders, [], cancellationToken);

    /// <summary>
    /// 調べる（P1 の書き出し先フォルダ L-02 も含める）。P1 のフォルダで新しく入れた曲は入り口を「P1 から」にする。
    /// 同じフォルダが両方にあれば P1 のフォルダとして扱う。保存は最後に 1 回だけ行う。
    /// </summary>
    /// <param name="folders">登録フォルダ</param>
    /// <param name="p1Folders">P1 の書き出し先として登録したフォルダ</param>
    /// <param name="cancellationToken">止める合図</param>
    public ScanResult Scan(IEnumerable<string> folders, IEnumerable<string> p1Folders, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(p1Folders);
        var targets = new List<(string Folder, string Source)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in p1Folders)
        {
            if (seen.Add(folder))
            {
                targets.Add((folder, TrackSources.P1));
            }
        }

        foreach (string folder in folders)
        {
            if (seen.Add(folder))
            {
                targets.Add((folder, TrackSources.Local));
            }
        }

        int added = 0, relocated = 0, restored = 0;
        var missingFolders = new List<string>();
        bool cancelled = false;
        var markedNow = new HashSet<string>();

        using (_tracks.Defer())
        {
            // 1. いまある曲のファイルを確かめる（先に印を付けておくと、場所が変わった曲を探し直せる）
            foreach (LibraryTrack track in _tracks.All)
            {
                bool exists = File.Exists(track.Path);
                if (!exists && !track.Missing)
                {
                    _tracks.SetMissing(track.Id, true);
                    markedNow.Add(track.Id);
                }
                else if (exists && track.Missing)
                {
                    _tracks.SetMissing(track.Id, false);
                    restored++;
                }
            }

            // 2. 登録フォルダの曲を取り込む
            foreach ((string folder, string source) in targets)
            {
                if (!Directory.Exists(folder))
                {
                    missingFolders.Add(folder);
                    continue;
                }

                foreach (string file in Directory.EnumerateFiles(folder, "*", Enumeration))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        cancelled = true;
                        break;
                    }

                    if (!SupportedAudioFormats.IsSupported(file) || _tracks.FindByPath(file) is not null)
                    {
                        continue;
                    }

                    TrackTags tags = _tags.Read(file) ?? TrackTags.FromFileName(file);
                    LibraryTrack? moved = _tracks.FindRelocated(tags.Title, tags.DurationSec);
                    if (moved is not null)
                    {
                        _tracks.Relocate(moved.Id, file);
                        relocated++;
                        markedNow.Remove(moved.Id);
                    }
                    else
                    {
                        _tracks.Add(file, tags, source);
                        added++;
                    }
                }

                if (cancelled)
                {
                    break;
                }
            }
        }

        // 今回見つからなくなった曲のうち、場所を探し直して見つかった曲は数えない
        int newlyMissing = markedNow.Count;
        _logger.Info($"ライブラリの取り込み: 追加 {added}・場所の変更 {relocated}・復帰 {restored}・見つからない {newlyMissing}・フォルダなし {missingFolders.Count}{(cancelled ? "（途中で中止）" : string.Empty)}");
        return new ScanResult(added, relocated, restored, newlyMissing, missingFolders, cancelled);
    }
}
