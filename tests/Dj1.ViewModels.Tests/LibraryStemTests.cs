using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;

namespace Dj1.ViewModels.Tests;

/// <summary>ライブラリの画面の P1 連携（「P1 から」・パートの列・右クリック、P1連携_テスト仕様書 3.11、T-V81〜V92）。</summary>
public sealed class LibraryStemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-libstem-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)));
    private readonly FakeDialogs _dialogs = new();
    private readonly List<string> _folders = [];
    private readonly MusicLibrary _lib;

    public LibraryStemTests()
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

    private LibraryViewModel NewVm() => new(_lib, () => _folders, _dialogs, a => a(), _time);

    private LibraryTrack AddTrack(string title, string source = TrackSources.Local, int minutesAgo = 0)
    {
        string path = Path.Combine(_dir, "m", title + ".mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        _time.Now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9)).AddMinutes(-minutesAgo);
        var t = _lib.Tracks.Add(path, new TrackTags(title, "", "", "", 61), source);
        _time.Now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.FromHours(9));
        return t;
    }

    private StemSet SetStems(LibraryTrack track, string createdBy = StemCreators.Dj1, bool createFolder = true)
    {
        string folder = Path.Combine(_dir, "stems", track.Id);
        if (createFolder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "drums.wav"), "x");
        }

        var set = new StemSet
        {
            TrackId = track.Id,
            Folder = folder,
            CreatedBy = createdBy,
            Parts = [new StemPart { Kind = StemPartKinds.Drums, Files = [Path.Combine(folder, "drums.wav")] }],
        };
        _lib.Stems.Set(set);
        return set;
    }

    private static void Select(LibraryViewModel vm, LibraryTrack t) => vm.SelectedRow = vm.Rows.First(r => r.Id == t.Id);

    [Fact]
    public void T_V81_P1からはP1の曲だけを新しい順で出す()
    {
        AddTrack("自分の曲");
        AddTrack("P1古い", TrackSources.P1, minutesAgo: 10);
        AddTrack("P1新しい", TrackSources.P1, minutesAgo: 1);
        var vm = NewVm();

        vm.SelectedNode = vm.P1TracksNode;

        Assert.Equal(LibraryNodeKind.P1Tracks, vm.P1TracksNode.Kind);
        Assert.Equal(LibraryViewModel.P1TracksName, vm.ListTitle);
        Assert.Equal(["P1新しい", "P1古い"], vm.Rows.Select(r => r.Title));
    }

    [Fact]
    public void T_V82_パートの列はパートがあればあり_組が変わると作り直す()
    {
        var a = AddTrack("a");
        var vm = NewVm();
        Assert.Equal(string.Empty, vm.Rows[0].StemText);

        SetStems(a);
        Assert.Equal(LibraryViewModel.StemStatusHas, vm.Rows[0].StemText);

        vm.StemStatusOf = id => "作成中 10%";
        Assert.Equal("作成中 10%", vm.Rows[0].StemText);
        Assert.NotNull(vm.StemStatusOf);
    }

    [Fact]
    public void T_V83_パートを作るは見つかる曲を選んだときだけ()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        _lib.Tracks.SetMissing(b.Id, true);
        var vm = NewVm();
        LibraryTrack? asked = null;
        vm.PrepareStemsRequested += (_, t) => asked = t;

        Assert.False(vm.PrepareStemsCommand.CanExecute(null));   // 選んでいない
        Select(vm, b);
        Assert.False(vm.PrepareStemsCommand.CanExecute(null));   // 見つからない曲
        Assert.True(vm.CancelStemsCommand.CanExecute(null));
        Select(vm, a);
        Assert.True(vm.PrepareStemsCommand.CanExecute(null));

        vm.PrepareStemsCommand.Execute(null);
        Assert.Equal(a.Id, asked!.Id);
    }

    [Fact]
    public void T_V84_取り消しは曲を選んでいるときだけ()
    {
        var a = AddTrack("a");
        var vm = NewVm();
        LibraryTrack? asked = null;
        vm.CancelStemsRequested += (_, t) => asked = t;
        Assert.False(vm.CancelStemsCommand.CanExecute(null));
        Select(vm, a);
        vm.CancelStemsCommand.Execute(null);
        Assert.Equal(a.Id, asked!.Id);

        // 受け手がいなくても落ちない
        var vm2 = NewVm();
        Select(vm2, a);
        vm2.CancelStemsCommand.Execute(null);
        vm2.PrepareStemsCommand.Execute(null);
        vm2.ImportFromP1Command.Execute(null);
    }

    [Fact]
    public void T_V85_パートを外すはパートのある曲を選んだときだけ()
    {
        var a = AddTrack("a");
        var b = AddTrack("b");
        SetStems(a);
        var vm = NewVm();
        Assert.False(vm.RemoveStemsCommand.CanExecute(null));
        Select(vm, b);
        Assert.False(vm.RemoveStemsCommand.CanExecute(null));
        Select(vm, a);
        Assert.True(vm.RemoveStemsCommand.CanExecute(null));
    }

    [Fact]
    public async Task T_V86_DJ1が作ったパートは確かめてからファイルも消す()
    {
        var a = AddTrack("a");
        var set = SetStems(a);
        var vm = NewVm();
        Select(vm, a);

        vm.RemoveStemsCommand.Execute(null);
        await Task.Yield();

        Assert.False(_lib.Stems.Has(a.Id));
        Assert.False(Directory.Exists(set.Folder));
        Assert.Equal("「a」のパートを外しました", vm.MessageText);
        Assert.Contains("「a」のパートを外しますか？（元の曲で鳴らすようになります）", _dialogs.Asked);
    }

    [Fact]
    public async Task T_V87_P1から取り込んだパートのファイルは消さない()
    {
        var a = AddTrack("a");
        var set = SetStems(a, StemCreators.P1);
        var vm = NewVm();
        Select(vm, a);

        Assert.True(await vm.RemoveSelectedStemsAsync());
        Assert.False(_lib.Stems.Has(a.Id));
        Assert.True(Directory.Exists(set.Folder));
    }

    [Fact]
    public async Task T_V88_確かめてやめたら外さない()
    {
        var a = AddTrack("a");
        SetStems(a);
        _dialogs.Confirm = false;
        var vm = NewVm();
        Select(vm, a);
        Assert.False(await vm.RemoveSelectedStemsAsync());
        Assert.True(_lib.Stems.Has(a.Id));
    }

    [Fact]
    public async Task T_V89_選んでいない_パートが無いときは何もしない()
    {
        var a = AddTrack("a");
        var vm = NewVm();
        Assert.False(await vm.RemoveSelectedStemsAsync());
        Select(vm, a);
        Assert.False(await vm.RemoveSelectedStemsAsync());
        Assert.Empty(_dialogs.Asked);
    }

    [Fact]
    public async Task T_V90_フォルダが無くても外し_消せなければ知らせる()
    {
        var a = AddTrack("a");
        SetStems(a, createFolder: false);
        var vm = NewVm();
        Select(vm, a);
        vm.DeleteFolder = _ => throw new InvalidOperationException("呼ばれないはず");
        Assert.True(await vm.RemoveSelectedStemsAsync());
        Assert.Equal("「a」のパートを外しました", vm.MessageText);

        var b = AddTrack("b");
        SetStems(b);
        Select(vm, b);
        vm.DeleteFolder = _ => throw new UnauthorizedAccessException("使用中");
        Assert.True(await vm.RemoveSelectedStemsAsync());
        Assert.False(_lib.Stems.Has(b.Id));
        Assert.Equal("パートのファイルを消せませんでした: 使用中", vm.MessageText);

        var c = AddTrack("c");
        SetStems(c);
        Select(vm, c);
        vm.DeleteFolder = _ => throw new IOException("ロック");
        Assert.True(await vm.RemoveSelectedStemsAsync());
        Assert.Equal("パートのファイルを消せませんでした: ロック", vm.MessageText);
    }

    [Fact]
    public async Task T_V91_書き出し先だけ登録されていても調べ直す()
    {
        string export = Path.Combine(_dir, "export");
        Directory.CreateDirectory(export);
        File.WriteAllText(Path.Combine(export, "書き出し.wav"), "x");
        var vm = NewVm();
        vm.P1Folders = () => [export];

        var r = await vm.RescanAsync();

        Assert.Equal(1, r!.Added);
        Assert.Equal(TrackSources.P1, _lib.Tracks.All.Single().Source);
    }

    [Fact]
    public void T_V92_P1から取り込みを知らせ_文を出す()
    {
        var vm = NewVm();
        int asked = 0;
        vm.ImportFromP1Requested += (_, _) => asked++;
        vm.ImportFromP1Command.Execute(null);
        Assert.Equal(1, asked);
        Assert.Empty(vm.P1Folders());

        vm.ShowMessage("こんにちは");
        Assert.Equal("こんにちは", vm.MessageText);
        vm.ShowMessage(null!);
        Assert.Equal(string.Empty, vm.MessageText);
    }
}
