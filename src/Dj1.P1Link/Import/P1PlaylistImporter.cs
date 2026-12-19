using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Playlists;

namespace Dj1.P1Link.Import;

/// <summary>
/// P1 のプレイヤーのプレイリスト（.m3u8 / .m3u）を取り込む（L-01）。曲は「P1 から」の曲として加え（既にあればそれを使う）、
/// プレイリストは「P1 から」（source=p1）で作る。読み方はライブラリの M3U の読み込みと同じ（詳細設計書 5.3）。
/// </summary>
public sealed class P1PlaylistImporter
{
    private readonly MusicLibrary _library;

    /// <summary>作成する。</summary>
    /// <param name="library">ライブラリ</param>
    public P1PlaylistImporter(MusicLibrary library)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
    }

    /// <summary>取り込む（見つからない曲は件数だけ数える）。</summary>
    /// <param name="path">プレイリストのファイル</param>
    public PlaylistImportResult Import(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return _library.PlaylistFiles.Import(path, TrackSources.P1, PlaylistSources.P1);
    }
}
