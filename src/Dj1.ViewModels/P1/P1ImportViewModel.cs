using System.Collections.ObjectModel;
using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.P1Link.Import;
using Dj1.P1Link.Locating;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.P1;

/// <summary>取り込む種類（W-03 の左の選択）。</summary>
public enum P1ImportKind
{
    /// <summary>プレイリスト（L-01）</summary>
    Playlist,

    /// <summary>書き出した曲のフォルダ（L-02）</summary>
    ExportFolder,

    /// <summary>パート分離の結果（L-03）</summary>
    Stems,
}

/// <summary>
/// 「P1 から取り込み」の窓（W-03、画面遷移図 5 章）。プレイリスト・書き出した曲のフォルダ・パート分離の結果を選んで取り込む。
/// P1 が見つからなくても、ファイル・フォルダを直接選んで続けられる。
/// </summary>
public sealed class P1ImportViewModel : ObservableObject
{
    private readonly P1Environment _p1;
    private readonly P1PlaylistImporter _playlists;
    private readonly P1StemImporter _stems;
    private readonly LibrarySettings _settings;
    private readonly Action _saveSettings;
    private readonly Func<Task> _rescan;
    private readonly IP1ImportDialogs _dialogs;
    private P1ImportKind _kind = P1ImportKind.Playlist;
    private P1StemCandidate? _selectedCandidate;
    private LibraryTrack? _selectedTrack;
    private string _resultText = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="p1">P1 の場所</param>
    /// <param name="library">ライブラリ</param>
    /// <param name="stems">パート分離の結果の取り込み</param>
    /// <param name="settings">ライブラリの設定（書き出し先を加える）</param>
    /// <param name="saveSettings">設定を保存する処理</param>
    /// <param name="rescan">ライブラリのフォルダを調べ直す処理</param>
    /// <param name="dialogs">ファイル・フォルダの選択</param>
    public P1ImportViewModel(
        P1Environment p1,
        MusicLibrary library,
        P1StemImporter stems,
        LibrarySettings settings,
        Action saveSettings,
        Func<Task> rescan,
        IP1ImportDialogs dialogs)
    {
        _p1 = p1 ?? throw new ArgumentNullException(nameof(p1));
        ArgumentNullException.ThrowIfNull(library);
        _playlists = new P1PlaylistImporter(library);
        _stems = stems ?? throw new ArgumentNullException(nameof(stems));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _saveSettings = saveSettings ?? throw new ArgumentNullException(nameof(saveSettings));
        _rescan = rescan ?? throw new ArgumentNullException(nameof(rescan));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        ExportFolders = [.. settings.P1Folders];
        Tracks = [.. library.Tracks.All.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)];

        ImportPlaylistCommand = new RelayCommand(() => _ = ImportPlaylistAsync());
        AddFolderCommand = new RelayCommand(() => _ = AddFolderAsync());
        RemoveFolderCommand = new RelayCommand(p => RemoveFolder((string)p!), p => p is string);
        ReloadStemsCommand = new RelayCommand(ReloadStems);
        PickStemFolderCommand = new RelayCommand(() => _ = PickStemFolderAsync());
        ImportStemsCommand = new RelayCommand(() => ImportStems(), () => CanImportStems);
        ReloadStems();
    }

    /// <summary>P1 が見つかったか</summary>
    public bool IsP1Found => _p1.IsInstalled;

    /// <summary>P1 の状態の文</summary>
    public string P1StatusText => _p1.IsInstalled
        ? $"P1 が見つかりました（パート分離の保存先: {_p1.StemSaveFolder}）"
        : "P1 の保存場所が見つかりません。ファイル・フォルダを直接選んで取り込めます";

    /// <summary>選んでいる種類</summary>
    public P1ImportKind Kind
    {
        get => _kind;
        set
        {
            if (SetProperty(ref _kind, value))
            {
                OnPropertyChanged(nameof(IsPlaylistKind));
                OnPropertyChanged(nameof(IsFolderKind));
                OnPropertyChanged(nameof(IsStemsKind));
            }
        }
    }

    /// <summary>プレイリストを選んでいるか（ラジオボタン）</summary>
    public bool IsPlaylistKind
    {
        get => _kind == P1ImportKind.Playlist;
        set => SelectKind(value, P1ImportKind.Playlist);
    }

    /// <summary>書き出した曲のフォルダを選んでいるか（ラジオボタン）</summary>
    public bool IsFolderKind
    {
        get => _kind == P1ImportKind.ExportFolder;
        set => SelectKind(value, P1ImportKind.ExportFolder);
    }

    /// <summary>パート分離の結果を選んでいるか（ラジオボタン）</summary>
    public bool IsStemsKind
    {
        get => _kind == P1ImportKind.Stems;
        set => SelectKind(value, P1ImportKind.Stems);
    }

    /// <summary>「P1 から」として登録した書き出し先</summary>
    public ObservableCollection<string> ExportFolders { get; }

    /// <summary>パート分離の結果の一覧（P1 の保存先から。選んだフォルダは先頭に足す）</summary>
    public ObservableCollection<P1StemCandidate> Candidates { get; } = [];

    /// <summary>結び付ける曲の選択肢（ライブラリの曲、曲名順）</summary>
    public IReadOnlyList<LibraryTrack> Tracks { get; }

    /// <summary>選んでいる結果（選ぶと、元の曲がライブラリにあればその曲を選ぶ）</summary>
    public P1StemCandidate? SelectedCandidate
    {
        get => _selectedCandidate;
        set
        {
            if (SetProperty(ref _selectedCandidate, value))
            {
                SelectedTrack = value?.Track;
                OnPropertyChanged(nameof(CandidatePartsText));
                OnPropertyChanged(nameof(CandidateSourceText));
                ImportStemsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>結び付ける曲（null なら結果の元の曲）</summary>
    public LibraryTrack? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            if (SetProperty(ref _selectedTrack, value))
            {
                ImportStemsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>選んでいる結果のパート（例「ボーカル・ドラム・ベース・その他」）</summary>
    public string CandidatePartsText => _selectedCandidate is null
        ? string.Empty
        : string.Join("・", _selectedCandidate.Parts.Select(p => StemPartKinds.DisplayName(p.Kind)));

    /// <summary>選んでいる結果の元の曲の説明</summary>
    public string CandidateSourceText => _selectedCandidate switch
    {
        null => string.Empty,
        { Track: not null } c => $"元の曲: {c.Track.Title}（ライブラリにあります）",
        { SourcePath: not null } c => $"元の曲: {Path.GetFileName(c.SourcePath)}（取り込むとライブラリに加えます）",
        _ => "元の曲が分かりません。下で結び付ける曲を選んでください",
    };

    /// <summary>パートを取り込めるか（結果を選び、曲を選んだか元の曲が分かる）</summary>
    public bool CanImportStems => _selectedCandidate is not null && (_selectedTrack is not null || _selectedCandidate.HasKnownSource);

    /// <summary>結果の文</summary>
    public string ResultText
    {
        get => _resultText;
        private set => SetProperty(ref _resultText, value);
    }

    /// <summary>プレイリストを選んで取り込む</summary>
    public RelayCommand ImportPlaylistCommand { get; }

    /// <summary>書き出した曲のフォルダを選んで加える</summary>
    public RelayCommand AddFolderCommand { get; }

    /// <summary>書き出した曲のフォルダを外す（引数はフォルダ）</summary>
    public RelayCommand RemoveFolderCommand { get; }

    /// <summary>パート分離の結果を読み直す</summary>
    public RelayCommand ReloadStemsCommand { get; }

    /// <summary>パート分離の結果のフォルダを選ぶ</summary>
    public RelayCommand PickStemFolderCommand { get; }

    /// <summary>選んだパートを取り込む</summary>
    public RelayCommand ImportStemsCommand { get; }

    /// <summary>プレイリストを選んで取り込む。取り込んだら true。</summary>
    public async Task<bool> ImportPlaylistAsync()
    {
        string? path = await _dialogs.PickPlaylistAsync();
        if (path is null)
        {
            return false;
        }

        try
        {
            var r = _playlists.Import(path);
            ResultText = $"「{r.Playlist.Name}」を取り込みました（追加 {r.Added} 曲・既にある曲 {r.Existing} 曲・見つからない {r.Missing} 曲）";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ResultText = $"プレイリストを読み込めませんでした: {ex.Message}";
            return false;
        }
    }

    /// <summary>書き出した曲のフォルダを選んで加え、設定を保存してライブラリを調べ直す。加えたら true。</summary>
    public async Task<bool> AddFolderAsync()
    {
        string? folder = await _dialogs.PickFolderAsync("P1 で書き出した曲のフォルダ");
        if (folder is null)
        {
            return false;
        }

        P1FolderAddResult result = P1ExportFolders.Add(_settings, folder);
        if (result == P1FolderAddResult.AlreadyRegistered)
        {
            ResultText = "このフォルダはもう登録してあります";
            return false;
        }

        ResetFolders();
        _saveSettings();
        ResultText = result == P1FolderAddResult.Converted
            ? "登録フォルダを「P1 から」に変えました。新しく入る曲は「P1 から」になります"
            : "「P1 から」のフォルダに加えました。曲を取り込んでいます…";
        await _rescan();
        return true;
    }

    /// <summary>書き出した曲のフォルダを外し、設定を保存する（曲はライブラリに残る）。外したら true。</summary>
    /// <param name="folder">フォルダ</param>
    public bool RemoveFolder(string folder)
    {
        if (!P1ExportFolders.Remove(_settings, folder))
        {
            return false;
        }

        ResetFolders();
        _saveSettings();
        ResultText = "フォルダを外しました（取り込んだ曲はライブラリに残ります）";
        return true;
    }

    /// <summary>P1 の保存先からパート分離の結果を読み直す。</summary>
    public void ReloadStems()
    {
        Candidates.Clear();
        foreach (P1StemCandidate c in _stems.List(_p1.StemSaveFolder))
        {
            Candidates.Add(c);
        }

        SelectedCandidate = Candidates.FirstOrDefault();
    }

    /// <summary>パート分離の結果のフォルダを選んで、一覧の先頭に足して選ぶ。足したら true。</summary>
    public async Task<bool> PickStemFolderAsync()
    {
        string? folder = await _dialogs.PickFolderAsync("パート分離の結果のフォルダ");
        if (folder is null)
        {
            return false;
        }

        P1StemCandidate? c = _stems.Inspect(folder);
        if (c is null)
        {
            ResultText = "このフォルダにはパートのファイル（drums.wav など）がありません";
            return false;
        }

        Candidates.Insert(0, c);
        SelectedCandidate = c;
        return true;
    }

    /// <summary>選んだ結果を取り込む。取り込んだら true。</summary>
    public bool ImportStems()
    {
        if (!CanImportStems)
        {
            return false;
        }

        StemImportResult r = _stems.Import(_selectedCandidate!, _selectedTrack?.Id);
        ResultText = r.Status switch
        {
            StemImportStatus.Imported => $"「{r.Track!.Title}」のパートを取り込みました（{r.Set!.Parts.Count} パート。次にデッキへ読み込むとパートで鳴ります）",
            StemImportStatus.TrackNotFound => "元の曲が見つかりません。結び付ける曲を選んでください",
            StemImportStatus.LengthMismatch => $"パートの長さが元の曲と合いません（{Path.GetFileName(r.ProblemFile)}）。別の曲の結果ではないか確かめてください",
            _ => $"長さを読めませんでした（{Path.GetFileName(r.ProblemFile)}）",
        };
        return r.Status == StemImportStatus.Imported;
    }

    private void SelectKind(bool selected, P1ImportKind kind)
    {
        if (selected)
        {
            Kind = kind;
        }
    }

    private void ResetFolders()
    {
        ExportFolders.Clear();
        foreach (string f in _settings.P1Folders)
        {
            ExportFolders.Add(f);
        }
    }
}
