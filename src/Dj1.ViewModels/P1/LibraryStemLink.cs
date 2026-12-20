using System.Globalization;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.P1Link.Stems;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.P1;

/// <summary>
/// ライブラリの画面とパートの準備（<see cref="StemPreparer"/>、F-52）のつなぎ。右クリックの「パートを作る」「取り消す」を順番待ちへ渡し、
/// 曲一覧のパートの列（あり・予約・作成中 n%）と結果の知らせを出す。デッキが鳴っている間は作らない（<see cref="SetPlaying"/>）。
/// 順番待ちの知らせは裏のスレッドから来るので、画面のスレッドへ移してから扱う。
/// </summary>
public sealed class LibraryStemLink : IDisposable
{
    /// <summary>予約中の表示</summary>
    public const string QueuedText = "予約";

    /// <summary>作成中の表示の頭</summary>
    public const string PreparingText = "作成中";

    private readonly MusicLibrary _library;
    private readonly StemPreparer _preparer;
    private readonly LibraryViewModel _view;
    private readonly Action<Action> _post;
    private double _fraction;
    private bool _started;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="preparer">パートの準備</param>
    /// <param name="view">ライブラリの画面</param>
    /// <param name="post">画面のスレッドで動かす処理</param>
    public LibraryStemLink(MusicLibrary library, StemPreparer preparer, LibraryViewModel view, Action<Action> post)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _preparer = preparer ?? throw new ArgumentNullException(nameof(preparer));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _post = post ?? throw new ArgumentNullException(nameof(post));
    }

    /// <summary>AI モデルが無いのでパートを作れない（W-06 の窓を出す。画面のスレッドで出る）</summary>
    public event EventHandler? ModelRequired;

    /// <summary>パートの準備</summary>
    public StemPreparer Preparer => _preparer;

    /// <summary>つなぐ（画面の操作と知らせを受け、順番待ちを始める）。2 回目以降は何もしない。</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _view.PrepareStemsRequested += OnPrepareRequested;
        _view.CancelStemsRequested += OnCancelRequested;
        _view.StemStatusOf = StatusOf;
        _preparer.Changed += OnChanged;
        _preparer.Progress += OnProgress;
        _preparer.Completed += OnCompleted;
        _preparer.ModelRequired += OnModelRequired;
        _preparer.Start();
    }

    /// <summary>曲一覧のパートの列の表示。</summary>
    /// <param name="trackId">曲の ID</param>
    public string StatusOf(string trackId)
    {
        if (_preparer.Current == trackId)
        {
            return $"{PreparingText} {(_fraction * 100).ToString("0", CultureInfo.InvariantCulture)}%";
        }

        if (_preparer.PendingIds.Contains(trackId))
        {
            return QueuedText;
        }

        return _library.Stems.Has(trackId) ? LibraryViewModel.StemStatusHas : string.Empty;
    }

    /// <summary>パートを作る予約をする（もうあれば知らせるだけ）。予約したら true。</summary>
    /// <param name="track">曲</param>
    public bool Prepare(LibraryTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (_library.Stems.Has(track.Id))
        {
            _view.ShowMessage($"「{track.Title}」はパートがあります（作り直すときは先に「パートを外す」）");
            return false;
        }

        if (!_preparer.Enqueue(track.Id))
        {
            _view.ShowMessage($"「{track.Title}」はもう予約してあります");
            return false;
        }

        _view.ShowMessage($"「{track.Title}」のパートを予約しました（演奏していないときに作ります）");
        return true;
    }

    /// <summary>予約を取り消す。取り消したら true。</summary>
    /// <param name="track">曲</param>
    public bool Cancel(LibraryTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        bool done = _preparer.Cancel(track.Id);
        _view.ShowMessage(done ? $"「{track.Title}」のパート作りを取り消しました" : $"「{track.Title}」は予約していません");
        return done;
    }

    /// <summary>デッキが鳴っているか（鳴っている間はパートを作らない）。</summary>
    /// <param name="playing">鳴っているか</param>
    public void SetPlaying(bool playing) => _preparer.IsPlaying = playing;

    /// <summary>AI モデルを取得した（順番待ちを続ける）。</summary>
    public void ModelReady() => _preparer.ModelReady();

    /// <summary>つなぎを外し、順番待ちを止める。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _view.PrepareStemsRequested -= OnPrepareRequested;
        _view.CancelStemsRequested -= OnCancelRequested;
        _preparer.Changed -= OnChanged;
        _preparer.Progress -= OnProgress;
        _preparer.Completed -= OnCompleted;
        _preparer.ModelRequired -= OnModelRequired;
        _preparer.Dispose();
    }

    /// <summary>作り終えた・失敗した知らせを扱う（画面のスレッド）。</summary>
    /// <param name="e">知らせ</param>
    internal void Apply(StemPrepareCompletedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        string title = _library.Tracks.Get(e.TrackId)?.Title ?? e.TrackId;
        _view.ShowMessage(e.Error is null
            ? $"「{title}」のパートを作りました（次にデッキへ読み込むとパートで鳴ります）"
            : $"「{title}」のパートを作れませんでした: {e.Error}");
        _view.RefreshRows();
    }

    private void OnPrepareRequested(object? sender, LibraryTrack track) => Prepare(track);

    private void OnCancelRequested(object? sender, LibraryTrack track) => Cancel(track);

    private void OnChanged(object? sender, EventArgs e) => _post(() =>
    {
        if (!_disposed)
        {
            _fraction = 0;
            _view.RefreshRows();
        }
    });

    private void OnProgress(object? sender, StemPrepareProgressEventArgs e) => _post(() =>
    {
        // 1% 以上進んだときだけ一覧を作り直す（作り直しが多すぎないように）
        if (!_disposed && e.Fraction - _fraction >= 0.01)
        {
            _fraction = e.Fraction;
            _view.RefreshRows();
        }
    });

    private void OnCompleted(object? sender, StemPrepareCompletedEventArgs e) => _post(() => Apply(e));

    private void OnModelRequired(object? sender, EventArgs e) => _post(() =>
    {
        if (!_disposed)
        {
            ModelRequired?.Invoke(this, EventArgs.Empty);
        }
    });
}
