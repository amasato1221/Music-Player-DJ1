using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Scanning;

namespace Dj1.Library.Tests;

/// <summary>元に戻す・やり直し（LibraryEditor。曲情報と元に戻す_テスト仕様書 3.4）。</summary>
public sealed class LibraryEditorTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly MusicLibrary _lib;
    private readonly LibraryEditor _ed;

    public LibraryEditorTests()
    {
        _lib = new MusicLibrary(Path.Combine(_dir.Path, "library"), new RecordingLogger(), new FakeTagReader(), new FakeTime());
        _ed = new LibraryEditor(_lib, new FakeTime());
    }

    public void Dispose() => _dir.Dispose();

    private LibraryTrack Track(string name) => _lib.Tracks.Add(_dir.Touch("music", name + ".mp3"), TrackTags.FromFileName(name + ".mp3"), TrackSources.Local);

    private TrackInfo Edited(LibraryTrack t) => TrackInfo.From(t) with { Title = "直した", Bpm = 128, FirstBeatSec = 0.1, BeatGridEdited = true };

    // U-01 作成時の値（履歴は空・100 回・まとめない）。ライブラリが null なら例外
    [Fact]
    public void 作成時は空の履歴()
    {
        Assert.False(_ed.CanUndo);
        Assert.False(_ed.CanRedo);
        Assert.Null(_ed.UndoName);
        Assert.Null(_ed.RedoName);
        Assert.False(_ed.Undo());
        Assert.False(_ed.Redo());
        Assert.Equal(100, _ed.History.Limit);
        Assert.Equal(TimeSpan.Zero, _ed.History.MergeWindow);
        Assert.Throws<ArgumentNullException>(() => new LibraryEditor(null!));
        Assert.NotNull(new LibraryEditor(_lib).History);
    }

    // U-02 曲の情報の手直しを戻す・やり直す
    [Fact]
    public void 曲の情報の手直しを戻せる()
    {
        LibraryTrack t = Track("a");
        TrackInfo before = TrackInfo.From(t);

        Assert.True(_ed.EditTrack(t.Id, Edited(t)));
        Assert.Equal("直した", t.Title);
        Assert.True(_ed.CanUndo);
        Assert.Equal(LibraryEditor.EditTrackName, _ed.UndoName);

        Assert.True(_ed.Undo());
        Assert.Equal(before, TrackInfo.From(t));
        Assert.Equal(LibraryEditor.EditTrackName, _ed.RedoName);

        Assert.True(_ed.Redo());
        Assert.Equal("直した", t.Title);
        Assert.True(t.BeatGridEdited);
    }

    // U-03 判定: 曲がない / 何も変わらない → 積まない。値が null は例外
    [Fact]
    public void 変わらない手直しは積まない()
    {
        LibraryTrack t = Track("a");
        Assert.False(_ed.EditTrack("なし", TrackInfo.From(t)));
        Assert.False(_ed.EditTrack(t.Id, TrackInfo.From(t)));
        Assert.False(_ed.SetRating("なし", 3));
        Assert.False(_ed.SetRating(t.Id, 0));
        Assert.False(_ed.CanUndo);
        Assert.Throws<ArgumentNullException>(() => _ed.EditTrack(t.Id, null!));
    }

    // U-04 手直しの BPM が範囲外なら例外で、履歴にも積まない
    [Fact]
    public void 範囲外のBPMは積まない()
    {
        LibraryTrack t = Track("a");
        Assert.Throws<ArgumentOutOfRangeException>(() => _ed.EditTrack(t.Id, Edited(t) with { Bpm = 10 }));
        Assert.False(_ed.CanUndo);
    }

    // U-05 評価を戻す
    [Fact]
    public void 評価を戻せる()
    {
        LibraryTrack t = Track("a");
        Assert.True(_ed.SetRating(t.Id, 9));
        Assert.Equal(5, t.Rating);
        Assert.Equal(LibraryEditor.RatingName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal(0, t.Rating);
    }

    // U-06 手直しを消す（値はそのまま・印だけ外す）と戻す。手直ししていなければ積まない
    [Fact]
    public void 手直しを消して戻せる()
    {
        LibraryTrack t = Track("a");
        Assert.False(_ed.ResetEdits(t.Id));
        _ed.EditTrack(t.Id, Edited(t) with { Key = "Am", KeyEdited = true });

        Assert.True(_ed.ResetEdits(t.Id));
        Assert.False(t.BeatGridEdited);
        Assert.False(t.KeyEdited);
        Assert.Null(t.FirstBeatSec);
        Assert.Equal(128, t.Bpm);
        Assert.Equal(LibraryEditor.ResetEditsName, _ed.UndoName);

        _ed.Undo();
        Assert.True(t.BeatGridEdited);
        Assert.True(t.KeyEdited);
        Assert.Equal(0.1, t.FirstBeatSec);
    }

    // U-07 プレイリスト・フォルダの作成を戻すと消え、やり直すと同じ ID で戻る
    [Fact]
    public void 作成を戻せる()
    {
        Playlist folder = _ed.CreateFolder("F");
        Assert.Equal(LibraryEditor.CreateFolderName, _ed.UndoName);
        Playlist p = _ed.CreatePlaylist("P", folder.Id);
        Assert.Equal(LibraryEditor.CreatePlaylistName, _ed.UndoName);
        Playlist top = _ed.CreatePlaylist(null);
        Assert.Null(top.ParentId);
        Playlist topFolder = _ed.CreateFolder(null);
        Assert.Null(topFolder.ParentId);

        _ed.Undo();
        _ed.Undo();
        _ed.Undo();
        Assert.Null(_lib.Playlists.Get(p.Id));
        _ed.Undo();
        Assert.Empty(_lib.Playlists.All);

        _ed.Redo();
        _ed.Redo();
        Assert.Equal(folder.Id, _lib.Playlists.Get(p.Id)!.ParentId);
        Assert.Equal("P", _lib.Playlists.Get(p.Id)!.Name);
    }

    // U-08 判定: 名前の変更（なし / 空 / 同じ名前 / 前後の空白だけ違う / 別の名前）
    [Fact]
    public void 名前の変更を戻せる()
    {
        Playlist p = _lib.Playlists.CreatePlaylist("前");
        Assert.False(_ed.RenamePlaylist(999, "x"));
        Assert.False(_ed.RenamePlaylist(p.Id, " "));
        Assert.False(_ed.RenamePlaylist(p.Id, null));
        Assert.False(_ed.RenamePlaylist(p.Id, "前"));
        Assert.False(_ed.RenamePlaylist(p.Id, " 前 "));
        Assert.False(_ed.CanUndo);

        Assert.True(_ed.RenamePlaylist(p.Id, " 後 "));
        Assert.Equal("後", p.Name);
        Assert.Equal(LibraryEditor.RenameName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal("前", _lib.Playlists.Get(p.Id)!.Name);
        _ed.Redo();
        Assert.Equal("後", _lib.Playlists.Get(p.Id)!.Name);
    }

    // U-09 フォルダの削除を戻すと中身ごと戻る。ないものは false
    [Fact]
    public void 削除を戻せる()
    {
        Playlist f = _lib.Playlists.CreateFolder("F");
        Playlist p = _lib.Playlists.CreatePlaylist("P", f.Id);
        _lib.Playlists.AddTracks(p.Id, ["t"]);
        Assert.False(_ed.DeletePlaylist(999));

        Assert.True(_ed.DeletePlaylist(f.Id));
        Assert.Empty(_lib.Playlists.All);
        Assert.Equal(LibraryEditor.DeletePlaylistName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal(["t"], _lib.Playlists.Get(p.Id)!.TrackIds);
        _ed.Redo();
        Assert.Empty(_lib.Playlists.All);
    }

    // U-10 判定: フォルダへの移動（なし / 同じ所 / 移せない先 / 移せる）
    [Fact]
    public void フォルダへの移動を戻せる()
    {
        Playlist f = _lib.Playlists.CreateFolder("F");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        Assert.False(_ed.MovePlaylist(999, f.Id));
        Assert.False(_ed.MovePlaylist(p.Id, null));     // 同じ所
        Assert.False(_ed.MovePlaylist(f.Id, f.Id));     // 自分の中へは移せない
        Assert.False(_ed.CanUndo);

        Assert.True(_ed.MovePlaylist(p.Id, f.Id));
        Assert.Equal(f.Id, p.ParentId);
        Assert.Equal(LibraryEditor.MovePlaylistName, _ed.UndoName);
        _ed.Undo();
        Assert.Null(p.ParentId);
        _ed.Redo();
        Assert.Equal(f.Id, p.ParentId);
    }

    // U-11 複数条件: 曲の追加（位置 null / 範囲内 / 負 / 範囲外）を戻すと入れた分だけ外れる
    [Theory]
    [InlineData(null, new[] { "a", "b", "x", "y" })]
    [InlineData(1, new[] { "a", "x", "y", "b" })]
    [InlineData(-1, new[] { "a", "b", "x", "y" })]
    [InlineData(9, new[] { "a", "b", "x", "y" })]
    public void 曲の追加を戻せる(int? index, string[] expected)
    {
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, ["a", "b"]);

        Assert.True(_ed.AddToPlaylist(p.Id, ["x", "y"], index));
        Assert.Equal(expected, p.TrackIds);
        Assert.Equal(LibraryEditor.AddToPlaylistName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal(["a", "b"], p.TrackIds);
        _ed.Redo();
        Assert.Equal(expected, p.TrackIds);
    }

    // U-12 判定: 曲の追加ができない（なし / フォルダ / 曲が空）。null は例外
    [Fact]
    public void 追加できないときは積まない()
    {
        Playlist f = _lib.Playlists.CreateFolder("F");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        Assert.False(_ed.AddToPlaylist(999, ["x"]));
        Assert.False(_ed.AddToPlaylist(f.Id, ["x"]));
        Assert.False(_ed.AddToPlaylist(p.Id, []));
        Assert.False(_ed.CanUndo);
        Assert.Throws<ArgumentNullException>(() => _ed.AddToPlaylist(p.Id, null!));
    }

    // U-13 判定: 曲を外す（なし / 負 / 範囲外 / 範囲内）
    [Fact]
    public void プレイリストから外すのを戻せる()
    {
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, ["a", "b", "c"]);
        Assert.False(_ed.RemoveFromPlaylist(999, 0));
        Assert.False(_ed.RemoveFromPlaylist(p.Id, -1));
        Assert.False(_ed.RemoveFromPlaylist(p.Id, 3));
        Assert.False(_ed.CanUndo);

        Assert.True(_ed.RemoveFromPlaylist(p.Id, 1));
        Assert.Equal(["a", "c"], p.TrackIds);
        Assert.Equal(LibraryEditor.RemoveFromPlaylistName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal(["a", "b", "c"], p.TrackIds);
        _ed.Redo();
        Assert.Equal(["a", "c"], p.TrackIds);
    }

    // U-14 並べ替えを戻せる。動かせないときは積まない
    [Fact]
    public void 並べ替えを戻せる()
    {
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, ["a", "b", "c"]);
        Assert.False(_ed.MoveInPlaylist(p.Id, 0, 0));
        Assert.False(_ed.CanUndo);

        Assert.True(_ed.MoveInPlaylist(p.Id, 0, 2));
        Assert.Equal(["b", "c", "a"], p.TrackIds);
        Assert.Equal(LibraryEditor.MoveInPlaylistName, _ed.UndoName);
        _ed.Undo();
        Assert.Equal(["a", "b", "c"], p.TrackIds);
        _ed.Redo();
        Assert.Equal(["b", "c", "a"], p.TrackIds);
    }

    // U-15 複数の曲をライブラリから外し、1 回で元の位置・プレイリストの位置ごと戻す
    [Fact]
    public void ライブラリから外すのを1回で戻せる()
    {
        LibraryTrack a = Track("a");
        LibraryTrack b = Track("b");
        LibraryTrack c = Track("c");
        LibraryTrack d = Track("d");
        Playlist p = _lib.Playlists.CreatePlaylist("P");
        _lib.Playlists.AddTracks(p.Id, [b.Id, a.Id, b.Id, c.Id]);
        Playlist q = _lib.Playlists.CreatePlaylist("Q");
        _lib.Playlists.AddTracks(q.Id, [c.Id]);

        Assert.Equal(2, _ed.RemoveTracks([b.Id, c.Id, b.Id, "なし"]));
        Assert.Equal([a.Id, d.Id], _lib.Tracks.All.Select(t => t.Id));
        Assert.Equal([a.Id], p.TrackIds);
        Assert.Equal(LibraryEditor.RemoveTracksName, _ed.UndoName);

        Assert.True(_ed.Undo());
        Assert.Equal([a.Id, b.Id, c.Id, d.Id], _lib.Tracks.All.Select(t => t.Id));
        Assert.Equal([b.Id, a.Id, b.Id, c.Id], _lib.Playlists.Get(p.Id)!.TrackIds);
        Assert.Equal([c.Id], _lib.Playlists.Get(q.Id)!.TrackIds);
        Assert.False(_ed.CanUndo);

        Assert.True(_ed.Redo());
        Assert.Equal([a.Id, d.Id], _lib.Tracks.All.Select(t => t.Id));
        Assert.Equal(0, _ed.RemoveTracks(["なし"]));
        Assert.Single(_ed.History.UndoNames);   // 何も外さなければ積まない
        Assert.Throws<ArgumentNullException>(() => _ed.RemoveTracks(null!));
    }

    // U-15b パートの組がある曲を外して戻すと、パートの組も戻る（v0.7。無い曲は組を作らない。P1連携_テスト仕様書 T-L10）
    [Fact]
    public void ライブラリから外すのを戻すとパートの組も戻る()
    {
        LibraryTrack a = Track("a");
        LibraryTrack b = Track("b");
        _lib.Stems.Set(new StemSet { TrackId = a.Id, Folder = "f", Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = ["d.wav"] }] });

        Assert.Equal(2, _ed.RemoveTracks([a.Id, b.Id]));
        Assert.False(_lib.Stems.Has(a.Id));

        Assert.True(_ed.Undo());
        Assert.Equal(["d.wav"], _lib.Stems.Get(a.Id)!.AllFiles);
        Assert.False(_lib.Stems.Has(b.Id));

        Assert.True(_ed.Redo());
        Assert.False(_lib.Stems.Has(a.Id));
    }

    // U-16 キュー点の削除を戻す・やり直す。ないものは null
    [Fact]
    public void キュー点の削除を戻せる()
    {
        CuePoint hot = _lib.Cues.SetHotCue("t", 2, 12.5);
        var changed = new List<string>();
        _lib.Cues.Changed += (_, id) => changed.Add(id);
        Assert.Null(_ed.DeleteCue(999));
        Assert.False(_ed.CanUndo);

        Assert.Same(hot, _ed.DeleteCue(hot.Id));
        Assert.Empty(_lib.Cues.Cues("t"));
        Assert.Equal(LibraryEditor.DeleteCueName, _ed.UndoName);

        _ed.Undo();
        CuePoint back = Assert.Single(_lib.Cues.Cues("t"));
        Assert.Equal((hot.Id, CueKind.Hot, 2, 12.5, hot.Color), (back.Id, back.Kind, back.Slot, back.PositionSeconds, back.Color));
        _ed.Redo();
        Assert.Empty(_lib.Cues.Cues("t"));
        _ed.Undo();
        Assert.Single(_lib.Cues.Cues("t"));
        Assert.Equal(["t", "t", "t", "t"], changed);   // デッキが読み直せるよう毎回知らせる
    }

    // U-17 101 回目の操作でいちばん古い操作は戻せなくなる
    [Fact]
    public void 履歴は100回まで()
    {
        LibraryTrack t = Track("a");
        for (int i = 0; i < 101; i++)
        {
            _ed.SetRating(t.Id, i % 2 == 0 ? 5 : 1);
        }

        Assert.Equal(100, _ed.History.Undo(1000));
        Assert.Equal(5, t.Rating);   // 1 回目（0 → 5）は戻せない
    }
}
