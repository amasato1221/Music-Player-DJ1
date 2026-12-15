using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Dj1.Core.Update;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Update;
using Velopack;
using Velopack.Sources;

namespace Dj1.App.Update;

/// <summary>
/// Velopack と GitHub Releases（DJ1 のリポジトリ）を使った更新の仕組み（P1 の VelopackUpdateClient と同じ形）。
/// 探し先（チャネル）は <see cref="Dj1UpdateFeeds"/> で決め、流れは P1 の UpdateCoordinator が受け持つ。
/// </summary>
[ExcludeFromCodeCoverage(Justification = "本物の Velopack と GitHub を使う。探し先の決まりは Dj1UpdateFeeds、流れは UpdateCoordinator のテストで確かめる")]
public sealed class VelopackUpdateClient : IUpdateClient
{
    private readonly IAppLogger _logger;
    private readonly Func<UpdateChannel> _channel;
    private UpdateManager _manager;
    private UpdateFeed _feed;
    private UpdateInfo? _info;

    /// <summary>作成する。</summary>
    /// <param name="logger">ログ</param>
    /// <param name="channel">更新を受け取る系統を返す処理（設定で変えられるので、確認のたびに読む）</param>
    public VelopackUpdateClient(IAppLogger logger, Func<UpdateChannel> channel)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _channel = channel ?? throw new ArgumentNullException(nameof(channel));
        _feed = CurrentFeed();
        _manager = CreateManager(_feed);
    }

    /// <inheritdoc />
    public bool IsInstalled => _manager.IsInstalled;

    /// <inheritdoc />
    public string? CurrentVersion => _manager.CurrentVersion?.ToString();

    /// <inheritdoc />
    public async Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 設定で系統が変わっていたら、探し先を変えて作り直す
        UpdateFeed feed = CurrentFeed();
        if (feed != _feed)
        {
            _feed = feed;
            _manager = CreateManager(feed);
            _info = null;
        }

        _logger.Info($"更新の確認：チャネル {feed.VelopackChannel}（プレリリース{(feed.IncludePrerelease ? "を含む" : "を含まない")}）");
        _info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (_info is null)
        {
            _logger.Info($"更新の確認：最新版です（{CurrentVersion}）");
            return null;
        }

        VelopackAsset target = _info.TargetFullRelease;
        _logger.Info($"更新の確認：新しいバージョン {target.Version} があります");
        return new UpdateCheckResult(target.Version.ToString(), target.NotesMarkdown);
    }

    /// <inheritdoc />
    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("先に更新を確認してください。");
        return _manager.DownloadUpdatesAsync(info, progress, cancellationToken);
    }

    /// <inheritdoc />
    public void ApplyAndRestart()
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("ダウンロード済みの更新がありません。");
        _logger.Info($"更新を適用して再起動します（{info.TargetFullRelease.Version}）");
        _manager.ApplyUpdatesAndRestart(info.TargetFullRelease);
    }

    /// <inheritdoc />
    public void ApplyOnExit(bool restart)
    {
        UpdateInfo info = _info ?? throw new InvalidOperationException("ダウンロード済みの更新がありません。");
        _logger.Info(restart
            ? $"終了後に更新を適用して再起動します（{info.TargetFullRelease.Version}）"
            : $"終了後に更新を適用します（{info.TargetFullRelease.Version}）");
        _manager.WaitExitThenApplyUpdates(info.TargetFullRelease, silent: true, restart: restart);
    }

    private UpdateFeed CurrentFeed() => Dj1UpdateFeeds.GetFeed(_channel(), OsInfo.Current, RuntimeInformation.ProcessArchitecture);

    /// <summary>
    /// 探し先に合わせて UpdateManager を作る。チャネルは常に明示する（開発者版から安定版に戻したとき、インストール時のチャネルのままにならないように）。
    /// 版の巻き戻しはしない（開発者版から安定版に戻した場合は、次の安定版が出たときにそちらへ移る）。
    /// </summary>
    private static UpdateManager CreateManager(UpdateFeed feed) => new(
        new GithubSource(Dj1UpdateFeeds.RepositoryUrl, null, feed.IncludePrerelease),
        new UpdateOptions { ExplicitChannel = feed.VelopackChannel, AllowVersionDowngrade = false });
}
