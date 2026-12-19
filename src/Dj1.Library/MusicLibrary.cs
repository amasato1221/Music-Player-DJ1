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
    /// <summary>作成する（ライブラリのフォルダの JSON を読み込む）。</summary>
    /// <param name="folder">ライブラリのフォルダ（Dj1Paths.Library）</param>
    /// <param name="logger">ログ</param>
    /// <param name="tagReader">タグを読む部品（null なら TagLibSharp）</param>
    /// <param name="time">時刻（null なら本物の時刻）</param>
    public MusicLibrary(string folder, IAppLogger logger, ITagReader? tagReader = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        IAppLogger tagged = new TaggedLogger(logger);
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
