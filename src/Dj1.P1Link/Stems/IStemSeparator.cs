using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Stems;

/// <summary>パートを作る部品（本物は P1 の共有部品を使う <see cref="P1StemSeparator"/>。テストでは差し替える）。</summary>
public interface IStemSeparator
{
    /// <summary>AI モデルを取得済みか</summary>
    bool IsModelInstalled { get; }

    /// <summary>モデルのファイルの場所</summary>
    string ModelPath { get; }

    /// <summary>モデルを取得する（初回だけ。W-06 の窓から呼ぶ）。</summary>
    /// <param name="progress">進み具合（受け取ったバイト数・全体のバイト数。全体が分からなければ null）</param>
    /// <param name="cancellationToken">中止</param>
    Task DownloadModelAsync(Action<long, long?>? progress, CancellationToken cancellationToken);

    /// <summary>曲を 4 パートに分けて保存する（時間がかかるので裏のスレッドで呼ぶ）。</summary>
    /// <param name="sourcePath">曲</param>
    /// <param name="outputFolder">保存先</param>
    /// <param name="progress">進み具合（0〜1）</param>
    /// <param name="cancellationToken">中止</param>
    IReadOnlyList<(StemKind Kind, string Path)> Separate(string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// P1 の共有部品（MusicSoftware.Audio.Separation）でパートを作る。4 パート・ボーカルは自動判定（ボーカルが無い曲はボーカルを作らない）。
/// </summary>
public sealed class P1StemSeparator : IStemSeparator, IDisposable
{
    private readonly StemSeparationDependencies _deps;
    private readonly StemSeparationService _service;
    private readonly OnnxComputeOptions _compute;

    /// <summary>作成する。</summary>
    /// <param name="deps">P1 の分離の部品の依存先（モデルのフォルダ・読み込み）</param>
    /// <param name="compute">計算のしかた（null なら自動・速さ優先）</param>
    public P1StemSeparator(StemSeparationDependencies deps, OnnxComputeOptions? compute = null)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _service = new StemSeparationService(deps);
        _compute = compute ?? OnnxComputeOptions.Default;
    }

    /// <inheritdoc />
    public bool IsModelInstalled => _deps.FileExists(ModelPath);

    /// <inheritdoc />
    public string ModelPath => _deps.ModelPathFor(StemModelInfo.Four);

    /// <inheritdoc />
    public Task DownloadModelAsync(Action<long, long?>? progress, CancellationToken cancellationToken) =>
        new StemModelDownloader(_deps, StemModelInfo.Four).DownloadAsync(StemModelInfo.Four.DownloadUrl, progress, cancellationToken);

    /// <inheritdoc />
    public IReadOnlyList<(StemKind Kind, string Path)> Separate(string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken) =>
        _service.Separate(sourcePath, outputFolder, progress, cancellationToken, StemVocalMode.Auto, StemLayout.Four, _compute).Files;

    /// <inheritdoc />
    public void Dispose() => _service.Dispose();
}
