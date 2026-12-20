using Dj1.Analysis.Models;
using Dj1.Analysis.Queue;
using Dj1.Analysis.Storage;
using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Library;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Analysis;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.Tests;

/// <summary>
/// 手直しをデッキ・一覧へつなぐ部分と、キュー点の削除・一覧の操作を元に戻せる形にした部分（曲情報と元に戻す_テスト仕様書 4章）。
/// </summary>
public sealed class TrackEditLinkTests : IDisposable
{
    private static readonly WaveformData Wave = new([10, 200], [20, 100], [30, 50]);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-edit-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly MusicLibrary _lib;
    private readonly AnalysisStore _store;
    private readonly AnalysisQueue _queue;
    private readonly StubDecoder _decoder = new() { Handler = (_, _) => StubDecoder.Track(8) };
    private readonly FakeDialogs _dialogs = new();

    public TrackEditLinkTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        _store = new AnalysisStore(Path.Combine(_dir, "analysis"));
        _queue = new AnalysisQueue(new FakeAnalyzer(), _store, new ListLogger());
    }

    public void Dispose()
    {
        _queue.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static AnalysisResult Done(double bpm = 128, double first = 0.1, MusicalKey? key = null) =>
        new(AnalysisStatus.Done, 60, new BeatGrid(bpm, first), key ?? new MusicalKey(0, false), Wave);

    private LibraryTrack Add(string title)
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return _lib.Tracks.Add(p, new TrackTags(title, "", "", "", 61), TrackSources.Local);
    }

    private DeckSlotViewModel Deck(int number = 1) => new(
        new DeckPlayer(number, _decoder) { KeyLock = false }, new DeckSettings { KeyLockDefault = false }, _time, () => null);

    private static async Task Load(DeckSlotViewModel deck, LibraryTrack track)
    {
        await deck.LoadFileAsync(track.Path, null, null, track.Id);
        TempoSyncTests.Pump(deck);
    }

    private LibraryAnalysisLink Link() => new(_lib, _queue, _store, a => a());

    private TrackInfo GridEdit(LibraryTrack t, double bpm = 100, double first = 0.3) =>
        TrackInfo.From(t) with { Bpm = bpm, FirstBeatSec = first, BeatGridEdited = true };

    // ---- 4.1 解析の結果に手直しを重ねる（LibraryAnalysisLink.WithEdits） ----

    // 判定: 曲なし / 失敗 / 手直しなし → 結果のまま
    [Fact]
    public void L_01_手直しがなければ結果のまま()
    {
        AnalysisResult done = Done();
        AnalysisResult failed = AnalysisResult.Failed("x");
        var edited = new LibraryTrack { Bpm = 100, BeatGridEdited = true };

        Assert.Same(done, LibraryAnalysisLink.WithEdits(done, null));
        Assert.Same(failed, LibraryAnalysisLink.WithEdits(failed, edited));
        Assert.Same(done, LibraryAnalysisLink.WithEdits(done, new LibraryTrack { Bpm = 100 }));
    }

    // 複数条件: 拍の手直し(真/偽) × キーの手直し(真/偽)、BPM(あり/なし)、最初の拍(あり/なし)、キー(読める/読めない)
    [Theory]
    [InlineData(true, false, 100.0, 0.3, null, 100.0, 0.3, "C")]
    [InlineData(true, false, 100.0, null, null, 100.0, 0.0, "C")]   // 最初の拍がなければ 0
    [InlineData(true, false, null, 0.3, null, null, null, "C")]     // BPM がなければ拍の線なし
    [InlineData(true, false, 0.0, 0.3, null, null, null, "C")]      // BPM が 0（壊れたファイル）でも拍の線なし
    [InlineData(false, true, 100.0, 0.3, "Am", 128.0, 0.1, "Am")]
    [InlineData(false, true, null, null, null, 128.0, 0.1, null)]   // キーを「不明」に手直し
    [InlineData(true, true, 90.0, 0.2, "F#m", 90.0, 0.2, "F#m")]
    public void L_02_手直しした項目だけ置き換える(
        bool gridEdited, bool keyEdited, double? bpm, double? first, string? key,
        double? expectedBpm, double? expectedFirst, string? expectedKey)
    {
        var track = new LibraryTrack { Bpm = bpm, FirstBeatSec = first, Key = key, BeatGridEdited = gridEdited, KeyEdited = keyEdited };

        AnalysisResult r = LibraryAnalysisLink.WithEdits(Done(), track);

        Assert.Equal(expectedBpm, r.Grid?.Bpm);
        Assert.Equal(expectedFirst, r.Grid?.FirstBeatSeconds);
        Assert.Equal(expectedKey, r.Key?.Name);
        Assert.Same(Wave, r.Waveform);
    }

    // ---- 4.2 デッキへの反映 ----

    [Fact]
    public async Task L_03_保存済みの結果にも解析の知らせにも手直しを重ねてデッキに入れる()
    {
        LibraryTrack a = Add("a");
        _lib.Tracks.SetInfo(a.Id, GridEdit(a));
        _store.Save(a.Id, Done(), _queue.Options);
        var deck = Deck();
        using var link = Link();
        link.AttachDecks([deck]);

        await Load(deck, a);
        Assert.Equal(new BeatGrid(100, 0.3), deck.Grid);
        Assert.Equal(100, deck.Bpm);

        link.Apply(new AnalysisCompletedEventArgs(a.Id, Done(140), false));
        Assert.Equal(new BeatGrid(100, 0.3), deck.Grid);
        Assert.Equal(100, a.Bpm);   // ライブラリの値も手直しのまま
    }

    [Fact]
    public async Task L_04_手直しを変えると載っているデッキに入れ直し_同じなら入れ直さない()
    {
        LibraryTrack a = Add("a");
        _lib.Tracks.SetAnalysis(a.Id, 128, "C");   // 解析済み（始めても順番待ちに入らない）
        _store.Save(a.Id, Done(), _queue.Options);
        var deckA = Deck(1);
        var deckB = Deck(2);
        var empty = Deck(3);
        using var link = Link();
        link.Start();
        link.AttachDecks([deckA, deckB, empty]);
        await Load(deckA, a);
        await deckB.LoadFileAsync(Path.Combine(_dir, "ほか.wav"));   // ライブラリにない曲（結果なし）
        Assert.Equal(new BeatGrid(128, 0.1), deckA.Grid);
        var editor = new LibraryEditor(_lib, _time);

        int gridChanges = 0;
        deckA.PropertyChanged += (_, e) => gridChanges += e.PropertyName == nameof(DeckSlotViewModel.Grid) ? 1 : 0;
        editor.EditTrack(a.Id, GridEdit(a));
        Assert.Equal(new BeatGrid(100, 0.3), deckA.Grid);
        Assert.Equal(1, gridChanges);
        Assert.Null(deckB.Grid);

        editor.SetRating(a.Id, 3);   // 拍・キーは同じ → 入れ直さない
        Assert.Equal(1, gridChanges);

        editor.Undo();
        editor.Undo();               // 手直しを戻すと解析の結果に戻る
        Assert.Equal(new BeatGrid(128, 0.1), deckA.Grid);

        editor.EditTrack(a.Id, TrackInfo.From(a) with { Key = "Am", KeyEdited = true });
        Assert.Equal("Am", deckA.KeyText);

        // ライブラリから外した曲は結果のまま（重ねる手直しがない）
        editor.RemoveTracks([a.Id]);
        Assert.Equal("C", deckA.KeyText);
    }

    // ---- 4.3 キュー点の削除（DeckSlotViewModel.Editor） ----

    // 判定: 編集の入り口あり / なし × ライブラリの曲 / 手元の曲
    [Fact]
    public async Task L_05_入り口があればホットキューとメモリーキューの削除を元に戻せる()
    {
        LibraryTrack a = Add("a");
        var editor = new LibraryEditor(_lib, _time);
        var deck = Deck();
        deck.CueStore = _lib.Cues;
        deck.Editor = editor;
        Assert.Same(editor, deck.Editor);
        await Load(deck, a);

        deck.Deck.Seek(2);
        TempoSyncTests.Pump(deck);
        deck.HotCues[0].PressCommand.Execute(null);
        deck.MemoryCueCommand.Execute(null);
        Assert.True(deck.HotCues[0].IsSet);
        Assert.Single(deck.MemoryCues);

        deck.HotCues[0].DeleteCommand.Execute(null);
        deck.MemoryCueCommand.Execute(null);   // 同じ位置で押す → 消える
        Assert.False(deck.HotCues[0].IsSet);
        Assert.Empty(deck.MemoryCues);
        Assert.Equal(LibraryEditor.DeleteCueName, editor.UndoName);

        editor.Undo();
        Assert.Single(deck.MemoryCues);
        editor.Undo();
        Assert.True(deck.HotCues[0].IsSet);
        Assert.Equal(2, deck.HotCues[0].Position!.Value, 3);
    }

    [Fact]
    public async Task L_06_手元の曲と入り口がないときは履歴に積まない()
    {
        LibraryTrack a = Add("a");
        var editor = new LibraryEditor(_lib, _time);

        // 手元の曲（ライブラリの ID なし）
        var local = Deck(1);
        local.CueStore = _lib.Cues;
        local.Editor = editor;
        await local.LoadFileAsync(Path.Combine(_dir, "ほか.wav"));
        TempoSyncTests.Pump(local);
        local.HotCues[1].PressCommand.Execute(null);
        local.HotCues[1].DeleteCommand.Execute(null);
        Assert.False(local.HotCues[1].IsSet);

        // 入り口なし（そのまま消す）
        var plain = Deck(2);
        plain.CueStore = _lib.Cues;
        await Load(plain, a);
        plain.HotCues[2].PressCommand.Execute(null);
        plain.HotCues[2].DeleteCommand.Execute(null);
        Assert.Empty(_lib.Cues.Cues(a.Id));

        Assert.False(editor.CanUndo);
    }

    // ---- 4.4 一覧の操作を元に戻せる形に（LibraryViewModel） ----

    private LibraryViewModel Vm() => new(_lib, () => [], _dialogs, a => a(), _time);

    [Fact]
    public async Task L_07_一覧の操作は1つずつ元に戻せる()
    {
        LibraryTrack a = Add("a");
        LibraryTrack b = Add("b");
        var vm = Vm();
        Assert.NotNull(vm.Editor);

        vm.SelectedRow = vm.Rows.First(r => r.Id == a.Id);
        vm.SetRatingCommand.Execute("4");
        Assert.Equal(LibraryEditor.RatingName, vm.Editor.UndoName);

        _dialogs.Name = "リスト";
        Playlist p = (await vm.NewPlaylistAsync(isFolder: false))!;
        Assert.Equal(LibraryEditor.CreatePlaylistName, vm.Editor.UndoName);

        _dialogs.Name = "フォルダ";
        await vm.NewPlaylistAsync(isFolder: true);
        Assert.Equal(LibraryEditor.CreateFolderName, vm.Editor.UndoName);

        vm.SelectedNode = vm.AllTracksNode;
        vm.SelectedRow = vm.Rows.First(r => r.Id == a.Id);
        vm.AddToPlaylistCommand.Execute(p.Id);
        vm.SelectedRow = vm.Rows.First(r => r.Id == b.Id);
        vm.AddToPlaylistCommand.Execute(p.Id);
        Assert.Equal(LibraryEditor.AddToPlaylistName, vm.Editor.UndoName);

        vm.SelectedNode = vm.PlaylistsNode.Find(n => n.PlaylistId == p.Id);
        vm.SelectedRow = vm.Rows[0];
        vm.MoveDownCommand.Execute(null);
        Assert.Equal([b.Id, a.Id], _lib.Playlists.Get(p.Id)!.TrackIds);
        Assert.Equal(LibraryEditor.MoveInPlaylistName, vm.Editor.UndoName);

        vm.SelectedRow = vm.Rows[0];
        vm.RemoveFromPlaylistCommand.Execute(null);
        Assert.Equal(LibraryEditor.RemoveFromPlaylistName, vm.Editor.UndoName);

        _dialogs.Name = "新しい名前";
        Assert.True(await vm.RenameSelectedAsync());
        Assert.Equal(LibraryEditor.RenameName, vm.Editor.UndoName);

        Assert.True(await vm.DeleteSelectedAsync());
        Assert.Equal(LibraryEditor.DeletePlaylistName, vm.Editor.UndoName);

        vm.SelectedRow = vm.Rows.First(r => r.Id == a.Id);
        Assert.True(await vm.RemoveSelectedFromLibraryAsync());
        Assert.Equal(LibraryEditor.RemoveTracksName, vm.Editor.UndoName);

        Assert.Equal(10, vm.Editor.History.Undo(100));
        Assert.Empty(_lib.Playlists.All);
        Assert.Equal(0, _lib.Tracks.Get(a.Id)!.Rating);
    }

    // 判定: 名前の変更（やめた / 空 / 同じ名前 / 別の名前）
    [Fact]
    public async Task L_08_同じ名前に変えたときは成功として扱うが積まない()
    {
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        var vm = Vm();
        vm.SelectedNode = vm.PlaylistsNode.Find(n => n.PlaylistId == p.Id);

        _dialogs.Name = null;
        Assert.False(await vm.RenameSelectedAsync());
        _dialogs.Name = " ";
        Assert.False(await vm.RenameSelectedAsync());
        _dialogs.Name = " P ";
        Assert.True(await vm.RenameSelectedAsync());
        Assert.False(vm.Editor.CanUndo);

        _lib.Playlists.Delete(p.Id);
        _dialogs.Name = "Q";
        Assert.False(await vm.RenameSelectedAsync());   // 選んだ後に消えていた
    }

    // ---- 4.5 解析し直す（手直しがあれば確かめる） ----

    // 判定: 曲を選んでいない / 見つからない曲 / 手直しなし / 手直しあり（拍・キー）× 確認（はい / いいえ）
    [Theory]
    [InlineData(false, false, true, true, false)]   // 手直しなし → 確かめずに求める
    [InlineData(true, false, true, true, true)]     // 拍の手直し・はい → 消して求める
    [InlineData(false, true, true, true, true)]     // キーの手直し・はい
    [InlineData(true, true, false, false, true)]    // いいえ → 何もしない
    public async Task L_09_手直しがあれば確かめてから消して解析し直す(bool gridEdited, bool keyEdited, bool confirm, bool requested, bool asked)
    {
        LibraryTrack a = Add("a");
        _lib.Tracks.SetInfo(a.Id, TrackInfo.From(a) with { Bpm = gridEdited ? 100 : null, BeatGridEdited = gridEdited, KeyEdited = keyEdited });
        var vm = Vm();
        var got = new List<LibraryTrack>();
        vm.ReanalyzeRequested += (_, t) => got.Add(t);
        vm.SelectedRow = vm.Rows.Single();
        _dialogs.Confirm = confirm;

        Assert.Equal(requested, await vm.ReanalyzeSelectedAsync());

        Assert.Equal(requested ? 1 : 0, got.Count);
        Assert.Equal(asked, _dialogs.Asked.Count == 1);
        bool reset = requested && (gridEdited || keyEdited);
        Assert.Equal(reset ? false : gridEdited, a.BeatGridEdited);
        Assert.Equal(reset ? false : keyEdited, a.KeyEdited);
        Assert.Equal(reset, vm.Editor.CanUndo);
    }

    [Fact]
    public async Task L_10_曲を選んでいないか見つからない曲は解析し直さない()
    {
        LibraryTrack a = Add("a");
        var vm = Vm();
        Assert.False(await vm.ReanalyzeSelectedAsync());

        _lib.Tracks.SetMissing(a.Id, true);
        vm.SelectedRow = vm.Rows.Single();
        Assert.False(await vm.ReanalyzeSelectedAsync());

        // コマンドからも呼べる
        _lib.Tracks.SetMissing(a.Id, false);
        vm.SelectedRow = vm.Rows.Single();
        var got = new List<LibraryTrack>();
        vm.ReanalyzeRequested += (_, t) => got.Add(t);
        vm.ReanalyzeCommand.Execute(null);
        Assert.Single(got);
    }

    // 判定: 保存した結果が 解析済み / 失敗 / ない / 読めない（例外）
    [Fact]
    public void L_11_曲の情報の画面へ渡す解析の値は解析済みのものだけ()
    {
        using var link = Link();
        _store.Save("ok", Done(), _queue.Options);
        _store.Save("ng", new AnalysisResult(AnalysisStatus.Failed, 60, null, null, WaveformData.Empty), _queue.Options);

        Assert.Equal(new BeatGrid(128, 0.1), link.LoadAnalyzed("ok")!.Grid);
        Assert.Null(link.LoadAnalyzed("ng"));
        Assert.Null(link.LoadAnalyzed("none"));
        Assert.Null(link.LoadAnalyzed("a/b"));   // ファイル名にできない ID
    }
}
