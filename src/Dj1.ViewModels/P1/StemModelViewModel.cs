using System.Globalization;
using Dj1.P1Link.Stems;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.P1;

/// <summary>
/// パート分離の準備の窓（W-06）。AI モデルを初回だけ取得し、進み具合を出す。取得の文言・許諾は P1 と同じ（<see cref="StemModelInfo.DownloadConfirmMessage"/>）。
/// </summary>
public sealed class StemModelViewModel : ObservableObject
{
    private readonly IStemSeparator _separator;
    private readonly Action<Action> _post;
    private CancellationTokenSource? _cancel;
    private bool _isDownloading;
    private bool _isDone;
    private double _progress;
    private string _progressText = string.Empty;
    private string? _errorText;

    /// <summary>作成する。</summary>
    /// <param name="separator">パートを作る部品（モデルの取得）</param>
    /// <param name="post">画面のスレッドで動かす処理（進み具合は裏のスレッドから来る）</param>
    public StemModelViewModel(IStemSeparator separator, Action<Action> post)
    {
        _separator = separator ?? throw new ArgumentNullException(nameof(separator));
        _post = post ?? throw new ArgumentNullException(nameof(post));
        _isDone = separator.IsModelInstalled;
        DownloadCommand = new RelayCommand(() => _ = DownloadAsync(), () => !IsDownloading && !IsDone);
        CancelCommand = new RelayCommand(Cancel);
    }

    /// <summary>窓を閉じてよいとき（取得できた・やめた）。引数は取得できたか</summary>
    public event EventHandler<bool>? Finished;

    /// <summary>説明（大きさ・許諾・使い方の注意）</summary>
    public string Message => StemModelInfo.DownloadConfirmMessage;

    /// <summary>取得している途中か</summary>
    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            // 取得の始め・終わりで必ず変わるので、知らせは毎回出す
            SetProperty(ref _isDownloading, value);
            DownloadCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>取得済みか</summary>
    public bool IsDone
    {
        get => _isDone;
        private set
        {
            // 取得の始め・終わりで必ず変わるので、知らせは毎回出す
            SetProperty(ref _isDone, value);
            DownloadCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>進み具合（0〜1。全体の大きさが分からなければ 0）</summary>
    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    /// <summary>進み具合の文（例「52 / 160 MB」）</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>失敗・取り消しの文（なければ null）</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>取得する</summary>
    public RelayCommand DownloadCommand { get; }

    /// <summary>取得をやめる（取得中でなければ窓を閉じる）</summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>取得する。取得できたら true。</summary>
    public async Task<bool> DownloadAsync()
    {
        if (IsDownloading || IsDone)
        {
            return IsDone;
        }

        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        IsDownloading = true;
        ErrorText = null;
        try
        {
            await _separator.DownloadModelAsync((received, total) => _post(() => ShowProgress(received, total)), cancel.Token);
            IsDone = true;
            ProgressText = "取得しました";
            Finished?.Invoke(this, true);
            return true;
        }
        catch (OperationCanceledException)
        {
            ErrorText = "取得をやめました";
            return false;
        }
        catch (Exception ex)
        {
            ErrorText = $"取得できませんでした（{ex.Message}）。インターネットにつながっているか確かめて、もう一度お試しください";
            return false;
        }
        finally
        {
            _cancel = null;
            IsDownloading = false;
        }
    }

    /// <summary>進み具合を出す。</summary>
    /// <param name="received">受け取ったバイト数</param>
    /// <param name="total">全体のバイト数（分からなければ null）</param>
    internal void ShowProgress(long received, long? total)
    {
        string got = (received / 1048576.0).ToString("0", CultureInfo.InvariantCulture);
        if (total is > 0 and long all)
        {
            Progress = Math.Min(1, (double)received / all);
            ProgressText = $"{got} / {(all / 1048576.0).ToString("0", CultureInfo.InvariantCulture)} MB";
        }
        else
        {
            ProgressText = $"{got} MB";
        }
    }

    private void Cancel()
    {
        if (_cancel is not null)
        {
            _cancel.Cancel();
            return;
        }

        Finished?.Invoke(this, IsDone);
    }
}
