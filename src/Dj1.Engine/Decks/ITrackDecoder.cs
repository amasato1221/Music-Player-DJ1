namespace Dj1.Engine.Decks;

/// <summary>音楽ファイルを読んでメモリに展開する部品（本物は OS ごとの読み込み、テストでは偽物に差し替える）。</summary>
public interface ITrackDecoder
{
    /// <summary>
    /// ファイルを読んで展開する（裏の作業から呼ぶ。時間がかかる）。
    /// </summary>
    /// <param name="path">ファイル</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <exception cref="TrackLoadException">読めなかった</exception>
    TrackAudio Decode(string path, CancellationToken cancellationToken);

    /// <summary>
    /// パートのファイルを読んで、パートで鳴らす曲として展開する（F-22。裏の作業から呼ぶ）。
    /// 既定では 1 ファイルずつ <see cref="Decode"/> で読み、16bit のパートにする。
    /// </summary>
    /// <param name="parts">パートごとのファイル（ボーカル・ドラム・ベース・その他の 4 個。無いパートは null か空）</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <exception cref="TrackLoadException">読めなかった</exception>
    TrackAudio DecodeStems(IReadOnlyList<IReadOnlyList<string>?> parts, CancellationToken cancellationToken) =>
        TrackAudio.FromStems(StemAudio.Build(parts, path => Decode(path, cancellationToken)));
}
