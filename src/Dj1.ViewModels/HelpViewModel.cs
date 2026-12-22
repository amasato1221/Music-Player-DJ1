using Dj1.Core.Help;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels;

/// <summary>
/// ヘルプ（W-09 バージョン情報と、W-07 利用上の注意の読み返し）の中身。
/// </summary>
public sealed class HelpViewModel : ObservableObject
{
    private readonly Func<string> _readUpdateStatus;
    private readonly Func<Task> _checkForUpdate;
    private string _updateStatus;

    /// <summary>作成する。</summary>
    /// <param name="appVersion">アプリの版数</param>
    /// <param name="logFolder">ログの場所（不具合を知らせるときに使う）</param>
    /// <param name="readUpdateStatus">今の更新の状態の文を読む処理</param>
    /// <param name="checkForUpdate">更新を今すぐ確認する処理</param>
    public HelpViewModel(string appVersion, string logFolder, Func<string> readUpdateStatus, Func<Task> checkForUpdate)
    {
        ArgumentNullException.ThrowIfNull(appVersion);
        ArgumentNullException.ThrowIfNull(logFolder);
        _checkForUpdate = checkForUpdate ?? throw new ArgumentNullException(nameof(checkForUpdate));
        _readUpdateStatus = readUpdateStatus ?? throw new ArgumentNullException(nameof(readUpdateStatus));
        VersionText = $"DJ1 版 {appVersion}";
        LogFolderText = $"ログの場所: {logFolder}";
        _updateStatus = _readUpdateStatus();
        CheckForUpdateCommand = new RelayCommand(() => _ = CheckForUpdateAsync());
        OpenKeyBindingsCommand = new RelayCommand(() => OpenKeyBindings!(), () => OpenKeyBindings is not null);
        OpenManualCommand = new RelayCommand(() => OpenManual!(), () => OpenManual is not null);
    }

    /// <summary>説明書（PDF）を開く処理（null なら「説明書（PDF）」を押せない。v1.0）。</summary>
    public Action? OpenManual { get; init; }

    /// <summary>説明書（PDF）を開く</summary>
    public RelayCommand OpenManualCommand { get; }

    /// <summary>
    /// キー割り当て（W-10）を開く処理（null なら「キー割り当て…」を押せない）。ヘルプの窓は閉じてから呼ぶ（画面が受け持つ）。
    /// </summary>
    public Action? OpenKeyBindings { get; init; }

    /// <summary>キー割り当てを開く</summary>
    public RelayCommand OpenKeyBindingsCommand { get; }

    /// <summary>版数の表示</summary>
    public string VersionText { get; }

    /// <summary>ログの場所の表示</summary>
    public string LogFolderText { get; }

    /// <summary>利用上の注意の題名</summary>
    public string NoticeTitle => Dj1Notices.Title;

    /// <summary>利用上の注意</summary>
    public IReadOnlyList<UsageNotice> Notices => Dj1Notices.All;

    /// <summary>更新の状態（空なら「まだ確認していません」）</summary>
    public string UpdateStatus
    {
        get => _updateStatus;
        private set => SetProperty(ref _updateStatus, value);
    }

    /// <summary>更新を今すぐ確認する</summary>
    public RelayCommand CheckForUpdateCommand { get; }

    /// <summary>更新を確認し、終わったら表示を読み直す（確認の処理は失敗しても例外を出さない UpdateCoordinator を使う）。</summary>
    public async Task CheckForUpdateAsync()
    {
        await _checkForUpdate();
        RefreshUpdateStatus();
    }

    /// <summary>更新の状態の表示を読み直す（更新の状態が変わったときに呼ぶ）。</summary>
    public void RefreshUpdateStatus() => UpdateStatus = _readUpdateStatus();
}
