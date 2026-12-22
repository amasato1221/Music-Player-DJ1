using System.Collections.ObjectModel;
using System.Globalization;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Playlists;
using Dj1.Library.Query;
using Dj1.Library.Scanning;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Library;

/// <summary>並べ替えの選択肢（曲一覧の見出し）。</summary>
/// <param name="Field">列（null は元の並び＝全曲は追加日の新しい順、プレイリストは並べた順、履歴は再生した順）</param>
/// <param name="Name">表示名</param>
public sealed record SortChoice(TrackSortField? Field, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// ライブラリ（画面 5、F-41〜43・F-46）の中身。左のツリー（全曲・プレイリスト・履歴）、右の曲一覧、上の検索欄。
/// 試聴・デッキへの読み込みは受け口（イベント）だけで、つなぐのはデッキ側（2026-12-15 本人了承）。
/// </summary>
public sealed class LibraryViewModel : ObservableObject
{
    /// <summary>「全曲」の表示名</summary>
    public const string AllTracksName = "全曲";

    /// <summary>「プレイリスト」の表示名</summary>
    public const string PlaylistsName = "プレイリスト";

    /// <summary>「P1 から」の表示名</summary>
    public const string P1TracksName = "P1 から";

    /// <summary>「履歴」の表示名</summary>
    public const string HistoryName = "履歴";

    /// <summary>フォルダが未登録のときの案内</summary>
    public const string NoFolderText = "ライブラリのフォルダが未登録です（設定 → ライブラリ で登録してください）";

    private readonly MusicLibrary _library;
    private Dj1.P1Link.Locating.P1Launcher? _p1;
    private readonly Func<IReadOnlyList<string>> _folders;
    private readonly ILibraryDialogs _dialogs;
    private readonly Action<Action> _post;
    private readonly TimeProvider _time;
    private LibraryNodeViewModel? _selectedNode;
    private TrackRowViewModel? _selectedRow;
    private string _searchText = string.Empty;
    private SortChoice _selectedSort;
    private bool _sortDescending;
    private bool _isScanning;
    private string _statusText = string.Empty;
    private string _messageText = string.Empty;
    private CancellationTokenSource? _scanCancel;
    private KeyNotation _keyNotation;
    private Func<string, bool> _isAnalysisFailed = _ => false;
    private Func<string, string>? _stemStatusOf;

    /// <summary>作成する。</summary>
    /// <param name="library">ライブラリ</param>
    /// <param name="folders">登録フォルダ（設定の「ライブラリのフォルダ」を返す）</param>
    /// <param name="dialogs">小さな窓</param>
    /// <param name="post">画面のスレッドで動かす処理（取り込みは裏で動くため）</param>
    /// <param name="time">時刻（地域）</param>
    public LibraryViewModel(MusicLibrary library, Func<IReadOnlyList<string>> folders, ILibraryDialogs dialogs, Action<Action> post, TimeProvider time)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _folders = folders ?? throw new ArgumentNullException(nameof(folders));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _post = post ?? throw new ArgumentNullException(nameof(post));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Editor = new LibraryEditor(library, time);

        SortChoices =
        [
            new(null, "元の並び"),
            new(TrackSortField.Title, "曲名"),
            new(TrackSortField.Artist, "アーティスト"),
            new(TrackSortField.Album, "アルバム"),
            new(TrackSortField.Bpm, "BPM"),
            new(TrackSortField.Key, "キー"),
            new(TrackSortField.Duration, "長さ"),
            new(TrackSortField.Rating, "評価"),
            new(TrackSortField.AddedAt, "追加日"),
        ];
        _selectedSort = SortChoices[0];

        AllTracksNode = new LibraryNodeViewModel(LibraryNodeKind.AllTracks, AllTracksName);
        PlaylistsNode = new LibraryNodeViewModel(LibraryNodeKind.PlaylistsRoot, PlaylistsName) { IsExpanded = true };
        HistoryNode = new LibraryNodeViewModel(LibraryNodeKind.HistoryRoot, HistoryName);
        P1TracksNode = new LibraryNodeViewModel(LibraryNodeKind.P1Tracks, P1TracksName);
        Nodes = [AllTracksNode, P1TracksNode, PlaylistsNode, HistoryNode];

        RescanCommand = new RelayCommand(() => _ = RescanAsync(), () => !IsScanning);
        CancelScanCommand = new RelayCommand(() => _scanCancel?.Cancel(), () => IsScanning);
        NewPlaylistCommand = new RelayCommand(() => _ = NewPlaylistAsync(isFolder: false));
        NewFolderCommand = new RelayCommand(() => _ = NewPlaylistAsync(isFolder: true));
        RenameCommand = new RelayCommand(() => _ = RenameSelectedAsync(), () => SelectedNode?.IsEditable == true);
        DeleteCommand = new RelayCommand(() => _ = DeleteSelectedAsync(), () => SelectedNode?.IsEditable == true);
        ImportPlaylistCommand = new RelayCommand(() => _ = ImportPlaylistAsync());
        ExportPlaylistCommand = new RelayCommand(() => _ = ExportPlaylistAsync(), () => SelectedNode?.Kind == LibraryNodeKind.Playlist);
        AddToPlaylistCommand = new RelayCommand(p => AddSelectedToPlaylist(p), p => SelectedRow is not null && p is int);
        RemoveFromPlaylistCommand = new RelayCommand(RemoveSelectedFromPlaylist, () => CanEditPlaylistOrder);
        MoveUpCommand = new RelayCommand(() => MoveSelected(-1), () => CanEditPlaylistOrder);
        MoveDownCommand = new RelayCommand(() => MoveSelected(1), () => CanEditPlaylistOrder);
        RemoveFromLibraryCommand = new RelayCommand(() => _ = RemoveSelectedFromLibraryAsync(), () => SelectedRow is not null);
        SetRatingCommand = new RelayCommand(p => SetRating(p), p => SelectedRow is not null && ParseInt(p) is >= 0 and <= 5);
        LoadToDeckCommand = new RelayCommand(
            p => LoadToDeckRequested?.Invoke(this, new LoadToDeckEventArgs(SelectedRow!.Track, ParseInt(p)!.Value)),
            p => SelectedRow is { IsMissing: false } && ParseInt(p) is >= 1 and <= 4);
        PreviewCommand = new RelayCommand(() => PreviewRequested?.Invoke(this, SelectedRow!.Track), () => SelectedRow is { IsMissing: false });
        ReanalyzeCommand = new RelayCommand(() => _ = ReanalyzeSelectedAsync(), () => SelectedRow is { IsMissing: false });
        EditInfoCommand = new RelayCommand(() => _ = EditSelectedInfoAsync(), () => SelectedRow is not null);
        UndoCommand = new RelayCommand(() => Undo(), () => Editor.CanUndo);
        RedoCommand = new RelayCommand(() => Redo(), () => Editor.CanRedo);
        Editor.History.Changed += (_, _) =>
        {
            UndoCommand.RaiseCanExecuteChanged();
            RedoCommand.RaiseCanExecuteChanged();
        };
        PrepareStemsCommand = new RelayCommand(() => PrepareStemsRequested?.Invoke(this, SelectedRow!.Track), () => SelectedRow is { IsMissing: false });
        CancelStemsCommand = new RelayCommand(() => CancelStemsRequested?.Invoke(this, SelectedRow!.Track), () => SelectedRow is not null);
        RemoveStemsCommand = new RelayCommand(() => _ = RemoveSelectedStemsAsync(), () => SelectedRow is not null && _library.Stems.Has(SelectedRow.Id));
        ImportFromP1Command = new RelayCommand(() => ImportFromP1Requested?.Invoke(this, EventArgs.Empty));
        OpenPlaylistInP1Command = new RelayCommand(() => OpenPlaylistInP1(), () => SelectedNode?.Kind == LibraryNodeKind.Playlist && P1 is not null);

        _library.Tracks.Changed += (_, _) => _post(RefreshRows);
        _library.Playlists.Changed += (_, _) => _post(RebuildTree);
        _library.History.Changed += (_, _) => _post(RebuildTree);
        _library.Stems.Changed += (_, _) => _post(RefreshRows);
        RebuildTree();
        SelectedNode = AllTracksNode;
    }

    /// <summary>ライブラリの編集の入り口（元に戻す・やり直しの履歴を持つ。F-07）</summary>
    public LibraryEditor Editor { get; }

    /// <summary>曲の解析の結果を返す処理（曲の情報の画面の「解析の値に戻す」に使う。解析がなければ null のまま）</summary>
    public Func<string, AnalyzedValues?>? AnalyzedValuesOf { get; set; }

    /// <summary>曲を載せているデッキの今の位置（秒）を返す処理（載っていなければ null を返す。曲の情報の画面の「今の位置を 1 拍目に」に使う）</summary>
    public Func<string, double?>? PlayheadOf { get; set; }

    /// <summary>曲をデッキへ読み込むよう求められたとき（デッキ側がつなぐ）</summary>
    public event EventHandler<LoadToDeckEventArgs>? LoadToDeckRequested;

    /// <summary>曲を試聴するよう求められたとき（ヘッドホンに流す。デッキ側がつなぐ）</summary>
    public event EventHandler<LibraryTrack>? PreviewRequested;

    /// <summary>
    /// デッキで曲を再生し始めたことを履歴（「履歴」の日ごとの一覧）に残す（F-46）。ライブラリにない曲は残さない。
    /// 履歴が増えると左の一覧を作り直す。
    /// </summary>
    /// <param name="path">曲のファイル</param>
    /// <param name="deck">デッキの番号（1〜4）</param>
    /// <returns>残したなら true</returns>
    public bool RecordPlayed(string path, int deck)
    {
        if (_library.Tracks.FindByPath(path) is not { } track)
        {
            return false;
        }

        _library.History.Record(track.Id, deck);
        return true;
    }

    /// <summary>曲を解析し直すよう求められたとき（右クリックの「解析し直す」。解析とのつなぎ LibraryAnalysisLink が受ける）</summary>
    public event EventHandler<LibraryTrack>? ReanalyzeRequested;

    /// <summary>曲のパートを作るよう求められたとき（右クリックの「パートを作る」。LibraryStemLink が受ける。F-52）</summary>
    public event EventHandler<LibraryTrack>? PrepareStemsRequested;

    /// <summary>パート作りの予約を取り消すよう求められたとき（LibraryStemLink が受ける）</summary>
    public event EventHandler<LibraryTrack>? CancelStemsRequested;

    /// <summary>「P1 から取り込み」が押されたとき（W-03 の窓を出す）</summary>
    public event EventHandler? ImportFromP1Requested;

    /// <summary>P1 の書き出し先として登録したフォルダ（設定 library.p1Folders を返す。再読み込みで一緒に調べる。L-02）</summary>
    public Func<IReadOnlyList<string>> P1Folders { get; set; } = () => [];

    /// <summary>パートの状態の表示（曲の ID から。null ならパートの組があれば「あり」）</summary>
    public Func<string, string>? StemStatusOf
    {
        get => _stemStatusOf;
        set
        {
            _stemStatusOf = value;
            RefreshRows();
        }
    }

    /// <summary>キーの表記（設定 display.keyNotation。変えると一覧を作り直す）</summary>
    public KeyNotation KeyNotation
    {
        get => _keyNotation;
        set
        {
            if (SetProperty(ref _keyNotation, value))
            {
                RefreshRows();
            }
        }
    }

    /// <summary>解析に失敗した曲か（一覧の BPM・キーを「—」にする。解析とつなぐまでは常に偽）</summary>
    public Func<string, bool> IsAnalysisFailed
    {
        get => _isAnalysisFailed;
        set
        {
            _isAnalysisFailed = value ?? throw new ArgumentNullException(nameof(value));
            RefreshRows();
        }
    }

    /// <summary>ツリーの一番上の項目（全曲・プレイリスト・履歴）</summary>
    public ObservableCollection<LibraryNodeViewModel> Nodes { get; }

    /// <summary>「全曲」</summary>
    public LibraryNodeViewModel AllTracksNode { get; }

    /// <summary>「プレイリスト」</summary>
    public LibraryNodeViewModel PlaylistsNode { get; }

    /// <summary>「履歴」</summary>
    public LibraryNodeViewModel HistoryNode { get; }

    /// <summary>「P1 から」</summary>
    public LibraryNodeViewModel P1TracksNode { get; }

    /// <summary>曲一覧</summary>
    public ObservableCollection<TrackRowViewModel> Rows { get; } = [];

    /// <summary>曲を加える先にできるプレイリスト（フォルダは除く。名前順）</summary>
    public ObservableCollection<Playlist> PlaylistTargets { get; } = [];

    /// <summary>並べ替えの選択肢</summary>
    public IReadOnlyList<SortChoice> SortChoices { get; }

    /// <summary>選んでいるツリーの項目</summary>
    public LibraryNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (SetProperty(ref _selectedNode, value))
            {
                OnPropertyChanged(nameof(ListTitle));
                RefreshRows();
                RaiseCommandStates();
            }
        }
    }

    /// <summary>選んでいる曲</summary>
    public TrackRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
            {
                RaiseCommandStates();
            }
        }
    }

    /// <summary>検索語</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                RefreshRows();
                RaiseCommandStates();
            }
        }
    }

    /// <summary>選んでいる並べ替え</summary>
    public SortChoice SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (SetProperty(ref _selectedSort, value ?? SortChoices[0]))
            {
                RefreshRows();
                RaiseCommandStates();
            }
        }
    }

    /// <summary>大きい順か</summary>
    public bool SortDescending
    {
        get => _sortDescending;
        set
        {
            if (SetProperty(ref _sortDescending, value))
            {
                RefreshRows();
            }
        }
    }

    /// <summary>フォルダを調べているか</summary>
    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            // 呼ぶのは始めと終わりの 1 回ずつなので、値は必ず変わる
            _isScanning = value;
            OnPropertyChanged();
            RescanCommand.RaiseCanExecuteChanged();
            CancelScanCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>曲一覧の題（選んでいる項目の名前）</summary>
    public string ListTitle => SelectedNode?.Name ?? string.Empty;

    /// <summary>曲数の表示（例「120 曲（見つからない 2 曲）」）</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>最後に行った操作の結果（取り込み・読み込みなど）</summary>
    public string MessageText
    {
        get => _messageText;
        private set => SetProperty(ref _messageText, value);
    }

    /// <summary>プレイリストの並びを変えられるか（プレイリストを選び、元の並びで検索なし、曲を選んでいる）</summary>
    public bool CanEditPlaylistOrder =>
        SelectedNode?.Kind == LibraryNodeKind.Playlist && SelectedSort.Field is null && SearchText.Trim().Length == 0 && SelectedRow?.PlaylistIndex is not null;

    /// <summary>登録フォルダを調べ直す（裏で動く）</summary>
    public RelayCommand RescanCommand { get; }

    /// <summary>調べるのを止める</summary>
    public RelayCommand CancelScanCommand { get; }

    /// <summary>新しいプレイリスト（選んでいるフォルダの中、なければ一番上）</summary>
    public RelayCommand NewPlaylistCommand { get; }

    /// <summary>新しいフォルダ</summary>
    public RelayCommand NewFolderCommand { get; }

    /// <summary>選んでいるプレイリスト・フォルダの名前を変える</summary>
    public RelayCommand RenameCommand { get; }

    /// <summary>選んでいるプレイリスト・フォルダを消す（確認あり）</summary>
    public RelayCommand DeleteCommand { get; }

    /// <summary>M3U / M3U8 を読み込む</summary>
    public RelayCommand ImportPlaylistCommand { get; }

    /// <summary>選んでいるプレイリストを M3U8 に書き出す</summary>
    public RelayCommand ExportPlaylistCommand { get; }

    /// <summary>選んでいる曲をプレイリストに加える（引数はプレイリストの ID）</summary>
    public RelayCommand AddToPlaylistCommand { get; }

    /// <summary>選んでいる曲をプレイリストから外す</summary>
    public RelayCommand RemoveFromPlaylistCommand { get; }

    /// <summary>選んでいる曲を 1 つ上へ</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>選んでいる曲を 1 つ下へ</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>選んでいる曲をライブラリから外す（確認あり。曲ファイルは消さない）</summary>
    public RelayCommand RemoveFromLibraryCommand { get; }

    /// <summary>選んでいる曲の評価を変える（引数 0〜5）</summary>
    public RelayCommand SetRatingCommand { get; }

    /// <summary>選んでいる曲をデッキへ（引数はデッキの番号 1〜4）</summary>
    public RelayCommand LoadToDeckCommand { get; }

    /// <summary>選んでいる曲を試聴する</summary>
    public RelayCommand PreviewCommand { get; }

    /// <summary>選んだ曲を解析し直す（見つからない曲はできない）</summary>
    public RelayCommand ReanalyzeCommand { get; }

    /// <summary>パートを作る（F-52）</summary>
    public RelayCommand PrepareStemsCommand { get; }

    /// <summary>パート作りを取り消す</summary>
    public RelayCommand CancelStemsCommand { get; }

    /// <summary>パートを外す（DJ1 が作ったパートはファイルも消す）</summary>
    public RelayCommand RemoveStemsCommand { get; }

    /// <summary>P1 から取り込む（W-03）</summary>
    public RelayCommand ImportFromP1Command { get; }

    /// <summary>選んでいるプレイリストを P1 のプレイヤーで開く（L-05、v1.0）</summary>
    public RelayCommand OpenPlaylistInP1Command { get; }

    /// <summary>P1 を起動する部品（v1.0。null なら「P1 で開く」は押せない）</summary>
    public Dj1.P1Link.Locating.P1Launcher? P1
    {
        get => _p1;
        set
        {
            _p1 = value;
            OpenPlaylistInP1Command.RaiseCanExecuteChanged();
        }
    }

    /// <summary>「P1 で開く」で書き出す M3U8 を置くフォルダ（DJ1 のデータの中。毎回同じ名前で上書きする）</summary>
    public string P1PlaylistFolder { get; set; } = Path.Combine(Path.GetTempPath(), "Music-Player-DJ1", "p1-playlists");

    /// <summary>フォルダを中身ごと消す処理（テストで失敗を起こすために差し替える）</summary>
    internal Action<string> DeleteFolder { get; set; } = folder => Directory.Delete(folder, recursive: true);

    /// <summary>操作の結果を出す（取り込み・パート作りの結果など、ほかの部品から）。</summary>
    /// <param name="message">文</param>
    public void ShowMessage(string message) => MessageText = message ?? string.Empty;

    /// <summary>
    /// 選んだ曲のパートを外す（確認してから）。DJ1 が作ったパートはファイルも消す（P1 から取り込んだパートのファイルは P1 のものなので消さない）。
    /// </summary>
    public async Task<bool> RemoveSelectedStemsAsync()
    {
        if (SelectedRow is not TrackRowViewModel row || _library.Stems.Get(row.Id) is not StemSet set)
        {
            return false;
        }

        if (!await _dialogs.ConfirmAsync($"「{row.Title}」のパートを外しますか？（元の曲で鳴らすようになります）"))
        {
            return false;
        }

        _library.Stems.Remove(row.Id);
        if (set.CreatedBy == StemCreators.Dj1 && Directory.Exists(set.Folder))
        {
            try
            {
                DeleteFolder(set.Folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageText = $"パートのファイルを消せませんでした: {ex.Message}";
                return true;
            }
        }

        MessageText = $"「{row.Title}」のパートを外しました";
        return true;
    }

    /// <summary>
    /// 登録フォルダを裏で調べ、結果を表示する。フォルダが未登録なら案内だけ出す。
    /// </summary>
    public async Task<ScanResult?> RescanAsync()
    {
        IReadOnlyList<string> folders = _folders();
        IReadOnlyList<string> p1Folders = P1Folders();
        if (folders.Count == 0 && p1Folders.Count == 0)
        {
            MessageText = NoFolderText;
            return null;
        }

        using var cancel = new CancellationTokenSource();
        _scanCancel = cancel;
        IsScanning = true;
        MessageText = "フォルダを調べています…";
        try
        {
            ScanResult result = await Task.Run(() => _library.Scanner.Scan(folders, p1Folders, cancel.Token));
            MessageText = DescribeScan(result);
            return result;
        }
        finally
        {
            _scanCancel = null;
            IsScanning = false;
        }
    }

    /// <summary>取り込みの結果の文。</summary>
    /// <param name="r">結果</param>
    public static string DescribeScan(ScanResult r)
    {
        ArgumentNullException.ThrowIfNull(r);
        string text = $"取り込み: 追加 {r.Added} 曲・場所の変更 {r.Relocated} 曲・見つからない {r.NewlyMissing} 曲";
        if (r.Restored > 0)
        {
            text += $"・復帰 {r.Restored} 曲";
        }

        if (r.MissingFolders.Count > 0)
        {
            text += $"・見つからないフォルダ {r.MissingFolders.Count}";
        }

        return r.Cancelled ? text + "（途中で中止）" : text;
    }

    /// <summary>新しいプレイリスト・フォルダを作り、選ぶ（名前を聞く。やめたら作らない）。</summary>
    /// <param name="isFolder">フォルダか</param>
    public async Task<Playlist?> NewPlaylistAsync(bool isFolder)
    {
        string? name = await _dialogs.AskNameAsync(isFolder ? "新しいフォルダ" : "新しいプレイリスト", isFolder ? "新しいフォルダ" : "新しいプレイリスト");
        if (name is null)
        {
            return null;
        }

        int? parent = SelectedNode?.Kind == LibraryNodeKind.Folder ? SelectedNode.PlaylistId : null;
        Playlist created = isFolder ? Editor.CreateFolder(name, parent) : Editor.CreatePlaylist(name, parent);
        SelectPlaylistNode(created.Id);
        return created;
    }

    /// <summary>選んでいるプレイリスト・フォルダの名前を変える。</summary>
    public async Task<bool> RenameSelectedAsync()
    {
        if (SelectedNode is not { IsEditable: true, PlaylistId: int id } node)
        {
            return false;
        }

        string? name = await _dialogs.AskNameAsync("名前を変える", node.Name);
        if (string.IsNullOrWhiteSpace(name) || _library.Playlists.Get(id) is null)
        {
            return false;
        }

        // 同じ名前にしたときは履歴に積まないが、成功として扱う
        Editor.RenamePlaylist(id, name);

        SelectPlaylistNode(id);
        return true;
    }

    /// <summary>選んでいるプレイリスト・フォルダを消す（確認する）。</summary>
    public async Task<bool> DeleteSelectedAsync()
    {
        if (SelectedNode is not { IsEditable: true, PlaylistId: int id } node)
        {
            return false;
        }

        string what = node.Kind == LibraryNodeKind.Folder ? $"フォルダ「{node.Name}」と中のプレイリスト" : $"プレイリスト「{node.Name}」";
        if (!await _dialogs.ConfirmAsync($"{what}を消しますか？（曲ファイルとライブラリの曲は消えません）"))
        {
            return false;
        }

        Editor.DeletePlaylist(id);
        SelectedNode = AllTracksNode;
        return true;
    }

    /// <summary>M3U / M3U8 を読み込み、できたプレイリストを選ぶ。</summary>
    public async Task<PlaylistImportResult?> ImportPlaylistAsync()
    {
        string? path = await _dialogs.PickPlaylistToOpenAsync();
        if (path is null)
        {
            return null;
        }

        try
        {
            int? parent = SelectedNode?.Kind == LibraryNodeKind.Folder ? SelectedNode.PlaylistId : null;
            PlaylistImportResult r = _library.PlaylistFiles.Import(path, parentId: parent);
            SelectPlaylistNode(r.Playlist.Id);
            MessageText = $"「{r.Playlist.Name}」を読み込みました（新しい曲 {r.Added}・既にある曲 {r.Existing}・見つからない曲 {r.Missing}）";
            return r;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageText = $"プレイリストを読み込めませんでした: {ex.Message}";
            return null;
        }
    }

    /// <summary>
    /// 選んでいるプレイリストを M3U8（UTF-8・絶対パス）に書き出し、P1 のプレイヤーで開く（L-05）。
    /// </summary>
    /// <returns>P1 を起動できたら true</returns>
    public bool OpenPlaylistInP1()
    {
        if (SelectedNode is not { Kind: LibraryNodeKind.Playlist } node || P1 is null)
        {
            return false;
        }

        // プレイリストの節には必ず番号がある
        int id = node.PlaylistId!.Value;
        try
        {
            Directory.CreateDirectory(P1PlaylistFolder);
            string name = Dj1.Engine.Recording.RecordingFiles.Sanitize(node.Name) ?? "プレイリスト";
            string path = Path.Combine(P1PlaylistFolder, name + ".m3u8");
            int count = _library.PlaylistFiles.Export(id, path);
            if (!P1.Open(path, Dj1.P1Link.Locating.P1OpenTarget.Player))
            {
                MessageText = Dj1.P1Link.Locating.P1Launcher.NotFoundText;
                return false;
            }

            MessageText = $"「{node.Name}」を P1 で開きました（{count} 曲）";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageText = $"P1 で開けませんでした: {ex.Message}";
            return false;
        }
    }

    /// <summary>選んでいるプレイリストを M3U8 に書き出す。</summary>
    public async Task<bool> ExportPlaylistAsync()
    {
        if (SelectedNode is not { Kind: LibraryNodeKind.Playlist, PlaylistId: int id } node)
        {
            return false;
        }

        string? path = await _dialogs.PickPlaylistToSaveAsync(node.Name + ".m3u8");
        if (path is null)
        {
            return false;
        }

        try
        {
            int count = _library.PlaylistFiles.Export(id, path);
            MessageText = $"「{node.Name}」を書き出しました（{count} 曲）";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageText = $"プレイリストを書き出せませんでした: {ex.Message}";
            return false;
        }
    }

    /// <summary>選んでいる曲をライブラリから外す（確認する。曲ファイルは消さない）。</summary>
    public async Task<bool> RemoveSelectedFromLibraryAsync()
    {
        if (SelectedRow is not TrackRowViewModel row)
        {
            return false;
        }

        if (!await _dialogs.ConfirmAsync($"「{row.Title}」をライブラリから外しますか？（曲ファイルは消えません）"))
        {
            return false;
        }

        return Editor.RemoveTracks([row.Id]) > 0;
    }

    /// <summary>曲の情報を開く（右クリック「曲の情報…」）</summary>
    public RelayCommand EditInfoCommand { get; }

    /// <summary>元に戻す（Ctrl+Z）</summary>
    public RelayCommand UndoCommand { get; }

    /// <summary>やり直す（Ctrl+Y・Ctrl+Shift+Z）</summary>
    public RelayCommand RedoCommand { get; }

    /// <summary>
    /// 選んでいる曲の情報の画面を出し、OK なら手直しを書き込む（元に戻せる）。
    /// </summary>
    /// <returns>書き込んだ。曲を選んでいない・やめた・何も変えていないなら false</returns>
    public async Task<bool> EditSelectedInfoAsync()
    {
        if (SelectedRow is not TrackRowViewModel row)
        {
            return false;
        }

        string id = row.Id;
        Func<string, double?>? playhead = PlayheadOf;
        var info = new TrackInfoViewModel(
            row.Track,
            AnalyzedValuesOf?.Invoke(id),
            playhead is null ? null : () => playhead(id),
            KeyNotation,
            _time);
        if (!await _dialogs.EditTrackInfoAsync(info) || info.Result is null || !Editor.EditTrack(id, info.Result))
        {
            return false;
        }

        MessageText = $"「{_library.Tracks.Get(id)!.Title}」の情報を変えました（Ctrl+Z で元に戻せます）";
        return true;
    }

    /// <summary>元に戻す。戻したら操作の名前を知らせる。</summary>
    /// <returns>戻した</returns>
    public bool Undo()
    {
        string? name = Editor.UndoName;
        if (!Editor.Undo())
        {
            return false;
        }

        MessageText = $"「{name}」を元に戻しました";
        return true;
    }

    /// <summary>やり直す。やり直したら操作の名前を知らせる。</summary>
    /// <returns>やり直した</returns>
    public bool Redo()
    {
        string? name = Editor.RedoName;
        if (!Editor.Redo())
        {
            return false;
        }

        MessageText = $"「{name}」をやり直しました";
        return true;
    }

    /// <summary>
    /// 選んでいる曲を解析し直すよう求める。BPM・拍の位置・キーを手直ししてあれば、手直しが消えることを確かめてから消す（元に戻せる）。
    /// </summary>
    /// <returns>求めた。曲を選んでいない・見つからない曲・やめたなら false</returns>
    public async Task<bool> ReanalyzeSelectedAsync()
    {
        if (SelectedRow is not { IsMissing: false } row)
        {
            return false;
        }

        LibraryTrack track = row.Track;
        if (track.BeatGridEdited || track.KeyEdited)
        {
            if (!await _dialogs.ConfirmAsync($"「{row.Title}」の手直しした BPM・拍の位置・キーは、解析の結果に置き換わります。解析し直しますか？（Ctrl+Z で手直しに戻せます）"))
            {
                return false;
            }

            Editor.ResetEdits(track.Id);
        }

        ReanalyzeRequested?.Invoke(this, track);
        return true;
    }

    /// <summary>曲一覧を作り直す（選んでいる曲はできるだけ残す）。</summary>
    public void RefreshRows()
    {
        string? keep = SelectedRow?.Id;
        int? keepIndex = SelectedRow?.PlaylistIndex;
        TimeZoneInfo zone = _time.LocalTimeZone;
        List<TrackRowViewModel> rows = BuildRows(zone);
        Rows.Clear();
        foreach (TrackRowViewModel row in rows)
        {
            Rows.Add(row);
        }

        SelectedRow = rows.FirstOrDefault(r => r.Id == keep && r.PlaylistIndex == keepIndex) ?? rows.FirstOrDefault(r => r.Id == keep);
        int missing = rows.Count(r => r.IsMissing);
        StatusText = missing > 0 ? $"{rows.Count} 曲（見つからない {missing} 曲）" : $"{rows.Count} 曲";
    }

    private List<TrackRowViewModel> BuildRows(TimeZoneInfo zone)
    {
        LibraryNodeViewModel? node = SelectedNode;
        var rows = new List<TrackRowViewModel>();
        switch (node?.Kind)
        {
            case LibraryNodeKind.AllTracks:
                rows.AddRange(_library.Tracks.All.OrderByDescending(t => t.AddedAt).Select(t => Row(t, zone)));
                break;
            case LibraryNodeKind.P1Tracks:
                rows.AddRange(_library.Tracks.All.Where(t => t.Source == TrackSources.P1).OrderByDescending(t => t.AddedAt).Select(t => Row(t, zone)));
                break;
            case LibraryNodeKind.Playlist:
                Playlist? playlist = _library.Playlists.Get(node.PlaylistId!.Value);
                List<string> ids = playlist?.TrackIds ?? [];
                for (int i = 0; i < ids.Count; i++)
                {
                    if (_library.Tracks.Get(ids[i]) is LibraryTrack t)
                    {
                        rows.Add(Row(t, zone, playlistIndex: i));
                    }
                }

                break;
            case LibraryNodeKind.HistoryDay:
                foreach (HistoryEntry e in _library.History.ForDay(node.Day!.Value))
                {
                    if (_library.Tracks.Get(e.TrackId) is LibraryTrack t)
                    {
                        rows.Add(Row(t, zone, playedAt: e.PlayedAt));
                    }
                }

                break;
        }

        // 検索と並べ替え（元の並びのときは並べ替えない）
        var found = LibraryQuery.Search(rows.Select(r => r.Track), SearchText).ToHashSet();
        IEnumerable<TrackRowViewModel> result = rows.Where(r => found.Contains(r.Track));
        if (SelectedSort.Field is TrackSortField field)
        {
            var order = LibraryQuery.Sort(result.Select(r => r.Track).Distinct(), field, SortDescending)
                .Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i);
            result = result.OrderBy(r => order[r.Track]);
        }

        return [.. result];
    }

    private TrackRowViewModel Row(LibraryTrack t, TimeZoneInfo zone, int? playlistIndex = null, DateTimeOffset? playedAt = null)
        => new(t, _library.Store.ArtworkPath(t.ArtworkFile), zone, playlistIndex, playedAt)
        {
            KeyNotation = KeyNotation,
            AnalysisFailed = _isAnalysisFailed(t.Id),
            StemText = _stemStatusOf?.Invoke(t.Id) ?? (_library.Stems.Has(t.Id) ? StemStatusHas : string.Empty),
        };

    /// <summary>パートがある曲の表示</summary>
    public const string StemStatusHas = "あり";

    /// <summary>ツリーのプレイリスト・履歴を作り直す（選んでいる項目はできるだけ残す）。</summary>
    public void RebuildTree()
    {
        LibraryNodeViewModel? before = SelectedNode;
        var expanded = new HashSet<int>();
        foreach (LibraryNodeViewModel child in PlaylistsNode.Children)
        {
            CollectExpanded(child, expanded);
        }

        PlaylistsNode.Children.Clear();
        AddPlaylistChildren(PlaylistsNode, null, expanded);

        HistoryNode.Children.Clear();
        DateOnly today = _library.History.Today;
        foreach (DateOnly day in _library.History.Days())
        {
            string name = day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) + (day == today ? "（今日）" : string.Empty);
            HistoryNode.Children.Add(new LibraryNodeViewModel(LibraryNodeKind.HistoryDay, name, day: day));
        }

        PlaylistTargets.Clear();
        foreach (Playlist p in _library.Playlists.All.Where(p => !p.IsFolder).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            PlaylistTargets.Add(p);
        }

        // 同じ項目（プレイリストは ID、履歴は日）を選び直す。なくなっていれば全曲
        LibraryNodeViewModel? again = before?.Kind switch
        {
            LibraryNodeKind.Playlist or LibraryNodeKind.Folder => PlaylistsNode.Find(n => n.IsEditable && n.PlaylistId == before.PlaylistId),
            LibraryNodeKind.HistoryDay => HistoryNode.Find(n => n.Day == before.Day),
            _ => before,
        };
        _selectedNode = null;
        SelectedNode = again ?? AllTracksNode;
    }

    private void AddPlaylistChildren(LibraryNodeViewModel parent, int? parentId, HashSet<int> expanded)
    {
        foreach (Playlist p in _library.Playlists.Children(parentId))
        {
            var node = new LibraryNodeViewModel(p.IsFolder ? LibraryNodeKind.Folder : LibraryNodeKind.Playlist, p.Name, p.Id)
            {
                IsExpanded = expanded.Contains(p.Id),
            };
            parent.Children.Add(node);
            if (p.IsFolder)
            {
                AddPlaylistChildren(node, p.Id, expanded);
            }
        }
    }

    private static void CollectExpanded(LibraryNodeViewModel node, HashSet<int> into)
    {
        if (node.IsExpanded)
        {
            into.Add(node.PlaylistId!.Value);
        }

        foreach (LibraryNodeViewModel child in node.Children)
        {
            CollectExpanded(child, into);
        }
    }

    private void SelectPlaylistNode(int id)
    {
        LibraryNodeViewModel? node = PlaylistsNode.Find(n => n.IsEditable && n.PlaylistId == id);
        if (node is not null)
        {
            SelectedNode = node;
        }
    }

    private void AddSelectedToPlaylist(object? parameter)
    {
        // 実行できるのは曲を選び、引数が ID のときだけ（CanExecute で確かめ済み）
        int id = (int)parameter!;
        if (Editor.AddToPlaylist(id, [SelectedRow!.Id]))
        {
            MessageText = $"「{SelectedRow.Title}」を「{_library.Playlists.Get(id)!.Name}」に加えました";
        }
    }

    private void RemoveSelectedFromPlaylist()
    {
        // 実行できるのはプレイリストの曲を選んでいるときだけ（CanEditPlaylistOrder で確かめ済み）
        Editor.RemoveFromPlaylist(SelectedNode!.PlaylistId!.Value, SelectedRow!.PlaylistIndex!.Value);
    }

    private void MoveSelected(int delta)
    {
        int id = SelectedNode!.PlaylistId!.Value;
        int from = SelectedRow!.PlaylistIndex!.Value;
        string trackId = SelectedRow.Id;
        if (Editor.MoveInPlaylist(id, from, from + delta))
        {
            SelectedRow = Rows.FirstOrDefault(r => r.Id == trackId && r.PlaylistIndex == from + delta);
        }
    }

    private void SetRating(object? parameter)
    {
        Editor.SetRating(SelectedRow!.Id, ParseInt(parameter)!.Value);
    }

    private void RaiseCommandStates()
    {
        OnPropertyChanged(nameof(CanEditPlaylistOrder));
        RenameCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        ExportPlaylistCommand.RaiseCanExecuteChanged();
        OpenPlaylistInP1Command.RaiseCanExecuteChanged();
        AddToPlaylistCommand.RaiseCanExecuteChanged();
        RemoveFromPlaylistCommand.RaiseCanExecuteChanged();
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
        RemoveFromLibraryCommand.RaiseCanExecuteChanged();
        SetRatingCommand.RaiseCanExecuteChanged();
        LoadToDeckCommand.RaiseCanExecuteChanged();
        PreviewCommand.RaiseCanExecuteChanged();
        ReanalyzeCommand.RaiseCanExecuteChanged();
        EditInfoCommand.RaiseCanExecuteChanged();
        PrepareStemsCommand.RaiseCanExecuteChanged();
        CancelStemsCommand.RaiseCanExecuteChanged();
        RemoveStemsCommand.RaiseCanExecuteChanged();
    }

    /// <summary>引数を数にする（数か数の文字列。ほかは null）。</summary>
    internal static int? ParseInt(object? parameter) => parameter switch
    {
        int i => i,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) => v,
        _ => null,
    };
}

/// <summary>デッキへの読み込みの求め。</summary>
/// <param name="Track">曲</param>
/// <param name="Deck">デッキの番号（1〜4）</param>
public sealed record LoadToDeckEventArgs(LibraryTrack Track, int Deck);
