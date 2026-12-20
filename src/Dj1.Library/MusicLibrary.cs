using System.Diagnostics.CodeAnalysis;
using Dj1.Core.Logging;
using Dj1.Library.Playlists;
using Dj1.Library.Scanning;
using Dj1.Library.Storage;
using MusicSoftware.Core.Logging;

namespace Dj1.Library;

/// <summary>
/// ライブラリ全体の入り口（曲・プレイリスト・履歴・キュー点・取り込み・M3U）。画面の中身（LibraryViewModel）や P1 連携はこれを使う。
/// </summary>
public sealed class MusicLibrary
{
    private readonly IAppLogger _logger;

    /// <summary>作成する（ライブラリのフォルダの JSON を読み込む）。</summary>
    /// <param name="folder">ライブラリのフォルダ（Dj1Paths.Library）</param>
    /// <param name="logger">ログ</param>
    /// <param name="tagReader">タグを読む部品（null なら TagLibSharp）</param>
    /// <param name="time">時刻（null なら本物の時刻）</param>
    public MusicLibrary(string folder, IAppLogger logger, ITagReader? tagReader = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        IAppLogger tagged = new TaggedLogger(logger);
        _logger = tagged;
        TimeProvider clock = time ?? TimeProvider.System;
        Store = new LibraryStore(folder, tagged);
        Tracks = new TrackRepository(Store, clock);
        Playlists = new PlaylistRepository(Store);
        History = new HistoryRepository(Store, clock);
        Cues = new CueRepository(Store);
        Stems = new StemRepository(Store);
        TagReader = tagReader ?? new TagLibTagReader(tagged);
        Scanner = new FolderScanner(Tracks, TagReader, tagged);
        PlaylistFiles = new PlaylistFiles(Tracks, Playlists, TagReader);

        // 前回外した曲（元に戻すためにすぐには消さない）のジャケット画像を片付ける
        DeleteUnusedArtwork();
    }

    /// <summary>JSON の保存先</summary>
    public LibraryStore Store { get; }

    /// <summary>曲</summary>
    public TrackRepository Tracks { get; }

    /// <summary>プレイリスト</summary>
    public PlaylistRepository Playlists { get; }

    /// <summary>履歴</summary>
    public HistoryRepository History { get; }

    /// <summary>キュー点</summary>
    public CueRepository Cues { get; }

    /// <summary>パートの組（v0.7）</summary>
    public StemRepository Stems { get; }

    /// <summary>タグを読む部品</summary>
    public ITagReader TagReader { get; }

    /// <summary>フォルダの取り込み</summary>
    public FolderScanner Scanner { get; }

    /// <summary>M3U の読み込み・書き出し</summary>
    public PlaylistFiles PlaylistFiles { get; }

    /// <summary>
    /// どの曲も使っていないジャケット画像を消す（起動時と終了時に呼ぶ）。消した数を返す。
    /// 外した曲の画像は元に戻せるように、この起動の間は残しておく。
    /// </summary>
    public int DeleteUnusedArtwork()
    {
        var used = new HashSet<string>(
            Tracks.All.Select(t => t.ArtworkFile).OfType<string>(),
            StringComparer.OrdinalIgnoreCase);
        int deleted = 0;
        foreach (string name in ArtworkFileNames())
        {
            if (!used.Contains(name))
            {
                Store.DeleteArtwork(name);
                deleted++;
            }
        }

        return deleted;
    }

    /// <summary>ジャケット画像のフォルダにあるファイル名（フォルダがない・読めないときは空）。</summary>
    [ExcludeFromCodeCoverage(Justification = "読めないのは OS の権限などで失敗したときだけ。起動・終了を止めないよう空として扱う")]
    private string[] ArtworkFileNames()
    {
        try
        {
            return Directory.Exists(Store.ArtworkFolder)
                ? [.. Directory.EnumerateFiles(Store.ArtworkFolder).Select(Path.GetFileName).OfType<string>()]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("ジャケット画像のフォルダを読めないので、使っていない画像の片付けを飛ばします", ex);
            return [];
        }
    }

    /// <summary>曲をライブラリから外し、すべてのプレイリストとパートの組からも外す（曲ファイル・パートのファイルは消さない）。</summary>
    /// <param name="trackId">曲の ID</param>
    public bool RemoveTrack(string trackId)
    {
        if (!Tracks.Remove(trackId))
        {
            return false;
        }

        Playlists.RemoveTrackEverywhere(trackId);
        Stems.Remove(trackId);
        return true;
    }
}
