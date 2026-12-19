using Dj1.Core.Settings;
using Dj1.Library;
using Dj1.Library.Editing;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.Tests;

/// <summary>曲の情報の画面の中身と、一覧からの開き方・元に戻す（曲情報と元に戻す_テスト仕様書 5章）。</summary>
public sealed class TrackInfoViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-info-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly FakeDialogs _dialogs = new();
    private readonly MusicLibrary _lib;

    public TrackInfoViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static readonly AnalyzedValues Analyzed = new(128, 0.1, "Am");

    private static LibraryTrack Track(double? bpm = 128, string? key = "Am", bool gridEdited = false, bool keyEdited = false, double? first = null) => new()
    {
        Id = "t", Path = "/music/曲.mp3", Title = "曲", Artist = "人", Album = "盤", Genre = "House", Rating = 3, DurationSec = 245,
        Bpm = bpm, Key = key, BeatGridEdited = gridEdited, KeyEdited = keyEdited, FirstBeatSec = first,
    };

    private TrackInfoViewModel Vm(LibraryTrack? t = null, AnalyzedValues? analyzed = null, Func<double?>? playhead = null, KeyNotation notation = KeyNotation.Name)
        => new(t ?? Track(), analyzed, playhead, notation, _time);

    // ---- 5.1 初期値 ----

    [Fact]
    public void I_01_曲と解析の値で始め_手直しの印はない()
    {
        var vm = Vm(analyzed: Analyzed);
        Assert.Equal("曲の情報 — 曲", vm.WindowTitle);
        Assert.Equal("/music/曲.mp3", vm.Path);
        Assert.Equal("4:05", vm.DurationText);
        Assert.Equal(("曲", "人", "盤", "House", 3), (vm.Title, vm.Artist, vm.Album, vm.Genre, vm.Rating));
        Assert.Equal("128.00", vm.BpmText);
        Assert.Equal("0.100", vm.FirstBeatText);   // 手直ししていなければ解析の最初の拍
        Assert.Equal("Am", vm.SelectedKey.Name);
        Assert.Equal(25, vm.KeyChoices.Count);
        Assert.Equal(TrackInfoViewModel.UnknownKeyText, vm.KeyChoices[0].Text);
        Assert.Equal("不明", vm.KeyChoices[0].ToString());
        Assert.Equal([0, 1, 2, 3, 4, 5], vm.RatingChoices);
        Assert.False(vm.IsGridEdited);
        Assert.False(vm.IsKeyEdited);
        Assert.Equal("BPM・拍の位置・キーは解析の値です", vm.EditStateText);
        Assert.Equal(string.Empty, vm.ErrorText);
        Assert.Null(vm.Result);
        Assert.Throws<ArgumentNullException>(() => new TrackInfoViewModel(null!, null, null, KeyNotation.Name));
    }

    // 判定: BPM なし・解析なし・キー不明（読めない名前）・五度圏の表記・長さが負
    [Fact]
    public void I_02_値がないときと五度圏の表記()
    {
        LibraryTrack t = Track(bpm: null, key: "読めない");
        t.DurationSec = -1;
        var vm = Vm(t, notation: KeyNotation.Circle);
        Assert.Equal(string.Empty, vm.BpmText);
        Assert.Equal("0.000", vm.FirstBeatText);
        Assert.Null(vm.SelectedKey.Name);
        Assert.Equal("0:00", vm.DurationText);
        Assert.Equal("8長", vm.KeyChoices[1].Text);    // C 長調
        Assert.Equal("8短", vm.KeyChoices[22].Text);   // A 短調
    }

    // 複数条件: 手直しの印（拍・キー）の組み合わせで始めると状態の表示が変わる。手直しの最初の拍を使う
    [Theory]
    [InlineData(true, true, "BPM・拍の位置・キーは手直し済み（解析で上書きしません）")]
    [InlineData(true, false, "BPM・拍の位置は手直し済み（解析で上書きしません）")]
    [InlineData(false, true, "キーは手直し済み（解析で上書きしません）")]
    public void I_03_手直し済みの曲で始める(bool grid, bool key, string state)
    {
        var vm = Vm(Track(gridEdited: grid, keyEdited: key, first: 0.25), Analyzed);
        Assert.Equal(grid, vm.IsGridEdited);
        Assert.Equal(key, vm.IsKeyEdited);
        Assert.Equal(state, vm.EditStateText);
        Assert.Equal(grid ? "0.250" : "0.100", vm.FirstBeatText);
    }

    // ---- 5.2 入力と印 ----

    [Fact]
    public void I_04_入力を変えると印が付き_同じ値や_nullは印を付けない()
    {
        var vm = Vm(analyzed: Analyzed);
        vm.Title = null!;
        vm.Artist = null!;
        vm.Album = null!;
        vm.Genre = null!;
        Assert.Equal(string.Empty, vm.Title + vm.Artist + vm.Album + vm.Genre);
        vm.Artist = "A";
        vm.Album = "B";
        vm.Genre = "C";
        Assert.Equal("ABC", vm.Artist + vm.Album + vm.Genre);
        vm.Rating = 9;
        Assert.Equal(5, vm.Rating);

        vm.BpmText = "128.00";   // 同じ
        vm.FirstBeatText = "0.100";
        vm.SelectedKey = null!;
        vm.SelectedKey = vm.KeyChoices.First(k => k.Name == "Am");
        Assert.False(vm.IsGridEdited);
        Assert.False(vm.IsKeyEdited);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.FirstBeatText = null!;
        Assert.True(vm.IsGridEdited);
        vm.SelectedKey = vm.KeyChoices[0];
        Assert.True(vm.IsKeyEdited);
        Assert.Contains(nameof(TrackInfoViewModel.EditStateText), changed);
        Assert.Contains(nameof(TrackInfoViewModel.IsKeyEdited), changed);

        var vm2 = Vm(analyzed: Analyzed);
        vm2.BpmText = null!;
        Assert.True(vm2.IsGridEdited);
    }

    // 数の読み方（「.」「,」・空白・読めない・無限）
    [Theory]
    [InlineData("128.5", 128.5)]
    [InlineData(" 128,5 ", 128.5)]
    [InlineData("1e2", 100.0)]
    [InlineData("abc", null)]
    [InlineData("Infinity", null)]
    [InlineData(null, null)]
    public void I_05_数を読む(string? text, double? expected) => Assert.Equal(expected, TrackInfoViewModel.ParseNumber(text));

    // ---- 5.3 BPM の操作 ----

    // 判定: 今の BPM が範囲内か × 倍・半分が範囲内か
    [Theory]
    [InlineData("120", true, "240.00", "")]
    [InlineData("200", true, "200", "倍にすると 300 を超えます")]
    [InlineData("120", false, "60.00", "")]
    [InlineData("50", false, "50", "半分にすると 30 を下回ります")]
    [InlineData("abc", true, "abc", "先に BPM を 30〜300 で入れてください")]
    [InlineData("500", false, "500", "先に BPM を 30〜300 で入れてください")]
    public void I_06_倍と半分(string bpm, bool doubled, string expected, string error)
    {
        var vm = Vm();
        vm.BpmText = bpm;
        (doubled ? vm.DoubleBpmCommand : vm.HalfBpmCommand).Execute(null);
        Assert.Equal(expected, vm.BpmText);
        Assert.Equal(error, vm.ErrorText);
    }

    [Fact]
    public void I_07_TAPは2回目からBPMを入れる()
    {
        var vm = Vm();
        vm.TapCommand.Execute(null);
        Assert.Equal("128.00", vm.BpmText);   // 1 回目は変えない
        Assert.False(vm.IsGridEdited);
        _time.Now = _time.Now.AddSeconds(0.5);
        vm.TapCommand.Execute(null);
        Assert.Equal("120.00", vm.BpmText);
        Assert.True(vm.IsGridEdited);
    }

    // ---- 5.4 拍の位置の操作 ----

    // 判定: 引数が数（int / double / 文字の数）か × BPM が使えるか
    [Theory]
    [InlineData(10, "128", "0.110", "")]
    [InlineData(-1.0, "128", "0.099", "")]
    [InlineData("-10", "128", "0.090", "")]
    [InlineData("10", "abc", "0.100", "先に BPM を 30〜300 で入れてください")]
    public void I_08_拍の線をずらす(object parameter, string bpm, string expected, string error)
    {
        var vm = Vm(analyzed: Analyzed);
        vm.BpmText = bpm;
        Assert.True(vm.ShiftCommand.CanExecute(parameter));
        vm.ShiftCommand.Execute(parameter);
        Assert.Equal(expected, vm.FirstBeatText);
        Assert.Equal(error, vm.ErrorText);
    }

    [Fact]
    public void I_09_ずらす量が数でなければできない_最初の拍が読めなければ0から()
    {
        var vm = Vm();
        Assert.False(vm.ShiftCommand.CanExecute("x"));
        Assert.False(vm.ShiftCommand.CanExecute(null));
        vm.FirstBeatText = "abc";
        vm.ShiftCommand.Execute("1");
        Assert.Equal("0.001", vm.FirstBeatText);
    }

    // 判定: デッキに載っている（位置あり）/ 載っていない / 処理なし × BPM が使えるか × 押すまでに降ろされた
    [Fact]
    public void I_10_デッキの今の位置を1拍目にする()
    {
        double? position = 10.3;
        var vm = Vm(playhead: () => position);   // 120 BPM にして 0.5 秒ごと
        vm.BpmText = "120";
        Assert.True(vm.CanAlignToPlayhead);
        Assert.True(vm.AlignToPlayheadCommand.CanExecute(null));
        vm.AlignToPlayheadCommand.Execute(null);
        Assert.Equal("0.300", vm.FirstBeatText);

        vm.BpmText = "abc";
        vm.AlignToPlayheadCommand.Execute(null);
        Assert.Equal("先に BPM を 30〜300 で入れてください", vm.ErrorText);

        vm.BpmText = "120";
        position = null;   // 押すまでに降ろされた
        vm.AlignToPlayheadCommand.Execute(null);
        Assert.Equal("0.300", vm.FirstBeatText);
        Assert.False(vm.CanAlignToPlayhead);

        // 押せると確かめた直後（実行の中で読むとき）に降ろされた
        int calls = 0;
        var vm3 = Vm(playhead: () => ++calls == 1 ? 5.0 : null);
        vm3.BpmText = "120";
        vm3.FirstBeatText = "0.200";
        vm3.AlignToPlayheadCommand.Execute(null);
        Assert.Equal("0.200", vm3.FirstBeatText);

        Assert.False(Vm().CanAlignToPlayhead);                     // 処理なし
        Assert.False(Vm(playhead: () => null).AlignToPlayheadCommand.CanExecute(null));
    }

    [Fact]
    public void I_11_解析の値に戻すと印も外れる_解析がなければできない()
    {
        var vm = Vm(Track(bpm: 100, key: "C", gridEdited: true, keyEdited: true, first: 0.3), Analyzed);
        vm.TapCommand.Execute(null);
        vm.BpmText = "x";
        vm.DoubleBpmCommand.Execute(null);
        Assert.NotEqual(string.Empty, vm.ErrorText);

        vm.ResetToAnalysisCommand.Execute(null);
        Assert.Equal(("128.00", "0.100", "Am"), (vm.BpmText, vm.FirstBeatText, vm.SelectedKey.Name));
        Assert.False(vm.IsGridEdited);
        Assert.False(vm.IsKeyEdited);
        Assert.Equal(string.Empty, vm.ErrorText);
        Assert.True(vm.TryBuild());
        Assert.Equal(new TrackInfo("曲", "人", "盤", "House", 3, 128, null, "Am", false, false), vm.Result);

        // 解析の BPM・最初の拍・キーがないとき
        var empty = Vm(Track(gridEdited: true, keyEdited: true), new AnalyzedValues(null, null, null));
        empty.ResetToAnalysisCommand.Execute(null);
        Assert.Equal((string.Empty, "0.000", (string?)null), (empty.BpmText, empty.FirstBeatText, empty.SelectedKey.Name));

        Assert.False(Vm().ResetToAnalysisCommand.CanExecute(null));
    }

    // ---- 5.5 書き込む値（TryBuild） ----

    // 複数条件: 拍の手直し × BPM（範囲内 / 範囲外 / 読めない）× 最初の拍（空 / 0 以上 / 負 / 読めない）
    [Theory]
    [InlineData("100", "0.3", true, 100.0, 0.3, "")]
    [InlineData("100", "", true, 100.0, 0.0, "")]          // 空なら 0
    [InlineData("100", "1.0", true, 100.0, 0.4, "")]       // 1 拍（0.6 秒）より後は前へそろえる
    [InlineData("10", "0.3", false, null, null, "BPM は 30〜300 の数で入れてください")]
    [InlineData("abc", "0.3", false, null, null, "BPM は 30〜300 の数で入れてください")]
    [InlineData("100", "-0.1", false, null, null, "最初の拍の位置は 0 以上の秒数で入れてください")]
    [InlineData("100", "abc", false, null, null, "最初の拍の位置は 0 以上の秒数で入れてください")]
    public void I_12_拍を手直ししたときの書き込む値(string bpm, string first, bool ok, double? expectedBpm, double? expectedFirst, string error)
    {
        var vm = Vm();
        vm.BpmText = bpm;
        vm.FirstBeatText = first;
        Assert.Equal(ok, vm.TryBuild());
        Assert.Equal(error, vm.ErrorText);
        Assert.Equal(expectedBpm, vm.Result?.Bpm);
        if (ok)
        {
            Assert.Equal(expectedFirst!.Value, vm.Result!.FirstBeatSec!.Value, 6);
            Assert.True(vm.Result.BeatGridEdited);
        }
        else
        {
            Assert.Null(vm.Result);
        }
    }

    // 判定: 拍・キーとも手直ししていない → BPM・キーは今の値、最初の拍は持たない。誤りの後に直せば誤りは消える
    [Fact]
    public void I_13_手直ししていなければ今の値のまま()
    {
        var vm = Vm(analyzed: Analyzed);
        vm.Title = "新";
        Assert.True(vm.TryBuild());
        Assert.Equal(new TrackInfo("新", "人", "盤", "House", 3, 128, null, "Am", false, false), vm.Result);

        vm.BpmText = "x";
        Assert.False(vm.TryBuild());
        vm.BpmText = "90";
        vm.SelectedKey = vm.KeyChoices[0];
        Assert.True(vm.TryBuild());
        Assert.Equal(string.Empty, vm.ErrorText);
        Assert.Equal((90.0, (string?)null, true, true), (vm.Result!.Bpm!.Value, vm.Result.Key, vm.Result.BeatGridEdited, vm.Result.KeyEdited));
    }

    // ---- 5.6 一覧から開く（LibraryViewModel.EditSelectedInfoAsync）と元に戻す ----

    private LibraryTrack Add(string title)
    {
        string p = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return _lib.Tracks.Add(p, new TrackTags(title, "", "", "", 61), TrackSources.Local);
    }

    private LibraryViewModel List() => new(_lib, () => [], _dialogs, a => a(), _time);

    [Fact]
    public async Task I_14_OKなら書き込み_元に戻すとやり直すで行き来できる()
    {
        LibraryTrack a = Add("a");
        var vm = List();
        vm.AnalyzedValuesOf = id => id == a.Id ? Analyzed : null;
        vm.PlayheadOf = id => 5.0;
        vm.KeyNotation = KeyNotation.Circle;
        vm.SelectedRow = vm.Rows.Single();
        Assert.True(vm.EditInfoCommand.CanExecute(null));
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.RedoCommand.CanExecute(null));
        int undoChanged = 0;
        vm.UndoCommand.CanExecuteChanged += (_, _) => undoChanged++;
        _dialogs.OnEditInfo = info =>
        {
            Assert.Equal("0.100", info.FirstBeatText);       // 解析の値を渡している
            Assert.True(info.CanAlignToPlayhead);           // デッキの位置を渡している
            Assert.Equal("8長", info.KeyChoices[1].Text);   // キーの表記を渡している
            info.Title = "直した";
            info.BpmText = "100";
            return info.TryBuild();
        };

        Assert.True(await vm.EditSelectedInfoAsync());

        Assert.Equal("直した", a.Title);
        Assert.Equal(100, a.Bpm);
        Assert.Equal("「直した」の情報を変えました（Ctrl+Z で元に戻せます）", vm.MessageText);
        Assert.True(vm.UndoCommand.CanExecute(null));
        Assert.True(undoChanged > 0);

        vm.UndoCommand.Execute(null);
        Assert.Equal("a", a.Title);
        Assert.Equal("「曲の情報の変更」を元に戻しました", vm.MessageText);
        Assert.True(vm.RedoCommand.CanExecute(null));
        vm.RedoCommand.Execute(null);
        Assert.Equal("直した", a.Title);
        Assert.Equal("「曲の情報の変更」をやり直しました", vm.MessageText);

        Assert.False(vm.Redo());   // やり直すものがない
        Assert.True(vm.Undo());
        Assert.False(vm.Undo());   // 戻すものがない
    }

    // 判定: 曲を選んでいない / キャンセル / OK でも値がない / 何も変えていない / 処理がない
    [Fact]
    public async Task I_15_書き込まないとき()
    {
        LibraryTrack a = Add("a");
        var vm = List();
        Assert.False(vm.EditInfoCommand.CanExecute(null));
        Assert.False(await vm.EditSelectedInfoAsync());   // 選んでいない

        vm.SelectedRow = vm.Rows.Single();
        _dialogs.OnEditInfo = null;
        Assert.False(await vm.EditSelectedInfoAsync());   // キャンセル
        Assert.False(_dialogs.EditedInfos[^1].CanAlignToPlayhead);              // デッキの位置の処理なし
        Assert.False(_dialogs.EditedInfos[^1].ResetToAnalysisCommand.CanExecute(null)); // 解析の処理なし

        _dialogs.OnEditInfo = _ => true;                  // OK だが TryBuild していない
        Assert.False(await vm.EditSelectedInfoAsync());

        _dialogs.OnEditInfo = info => info.TryBuild();    // 何も変えていない
        Assert.False(await vm.EditSelectedInfoAsync());

        vm.EditInfoCommand.Execute(null);                 // コマンドからも開ける
        Assert.Equal(4, _dialogs.EditedInfos.Count);
        Assert.False(vm.Editor.CanUndo);
        Assert.Equal("a", a.Title);
    }
}
