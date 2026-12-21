using Dj1.Core.Settings;
using Dj1.Engine.Decks;
using Dj1.Engine.Mixing;
using Dj1.Engine.Recording;
using Dj1.Library;
using Dj1.Library.Models;
using Dj1.Library.Scanning;
using Dj1.Tests.Shared;
using Dj1.ViewModels.Library;
using Dj1.ViewModels.Recording;
using Dj1.ViewModels.Shortcuts;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace Dj1.ViewModels.Tests;

/// <summary>キー割り当ての一覧（キー割り当て テスト仕様書 3.2、T-K11〜K24）。</summary>
public class Dj1ShortcutsTests
{
    private static readonly ShortcutCatalog Catalog = Dj1Shortcuts.Create(OsKind.Windows);

    [Fact]
    public void T_K11_コマンドはアプリ全体11個とデッキごとに29個でIDは重ならない()
    {
        Assert.Equal(11 + (4 * 29), Catalog.Commands.Count);
        Assert.Equal(Catalog.Commands.Count, Catalog.Commands.Select(c => c.Id).Distinct().Count());
        Assert.All(Catalog.Commands, c => Assert.Equal(ModeIds.App, c.Scope));
        Assert.All(Catalog.Commands, c => Assert.False(string.IsNullOrWhiteSpace(c.Name)));
        Assert.Equal("アプリ全体", Catalog.ScopeName(ModeIds.App));
        Assert.Equal("デッキ 1：再生／一時停止", Catalog.Find("Deck1.PlayPause")!.Name);
        Assert.Equal("デッキ 4：ホットキュー 8", Catalog.Find("Deck4.HotCue8")!.Name);
        Assert.Equal("録音の開始・停止", Catalog.Find(Dj1Shortcuts.Record)!.Name);
    }

    [Fact]
    public void T_K12_初期のキーはどれも重ならず使えないキーでもない()
    {
        var bindings = new ShortcutBindings(Catalog);
        foreach (ShortcutCommand command in Catalog.Commands)
        {
            foreach (KeyChord chord in command.DefaultKeys)
            {
                Assert.Empty(ShortcutConflicts.FindKeyConflicts(bindings, command.Id, chord));
                Assert.Null(ShortcutConflicts.FindReserved(bindings, command.Id, chord));
            }
        }
    }

    [Theory]
    [InlineData(Dj1Shortcuts.ToggleDeckCount, "Tab")]
    [InlineData(Dj1Shortcuts.Settings, "Ctrl+,")]
    [InlineData(Dj1Shortcuts.Help, "F1")]
    [InlineData(Dj1Shortcuts.KeyBindings, "（なし）")]
    [InlineData(Dj1Shortcuts.Undo, "Ctrl+Z")]
    [InlineData(Dj1Shortcuts.Redo, "Ctrl+Y, Ctrl+Shift+Z")]
    [InlineData(Dj1Shortcuts.Record, "Ctrl+R")]
    [InlineData(Dj1Shortcuts.ToggleFx, "（なし）")]
    [InlineData("Deck1.PlayPause", "Z")]
    [InlineData("Deck1.Cue", "X")]
    [InlineData("Deck1.Sync", "C")]
    [InlineData("Deck1.AutoLoop", "V")]
    [InlineData("Deck1.HotCue1", "1")]
    [InlineData("Deck1.HotCue4", "4")]
    [InlineData("Deck1.HotCue5", "（なし）")]
    [InlineData("Deck2.PlayPause", "/")]
    [InlineData("Deck2.Cue", ".")]
    [InlineData("Deck2.Sync", ",")]
    [InlineData("Deck2.AutoLoop", "M")]
    [InlineData("Deck2.HotCue1", "7")]
    [InlineData("Deck2.HotCue4", "0")]
    [InlineData("Deck1.Load", "Shift+1")]
    [InlineData("Deck4.Load", "Shift+4")]
    [InlineData("Deck3.PlayPause", "（なし）")]
    [InlineData("Deck4.Eject", "（なし）")]
    public void T_K13_初期のキーは決めたとおり(string id, string expected) =>
        Assert.Equal(expected, ShortcutBindings.FormatKeys(Catalog.Find(id)!.DefaultKeys));

    [Theory]
    [InlineData(OsKind.Windows, "F4", false, true, true)]
    [InlineData(OsKind.Other, "F4", false, true, true)]
    [InlineData(OsKind.Windows, "Q", true, false, false)]
    [InlineData(OsKind.MacOS, "Q", true, false, true)]
    [InlineData(OsKind.MacOS, "W", true, false, true)]
    [InlineData(OsKind.MacOS, "H", true, false, true)]
    [InlineData(OsKind.MacOS, "F4", false, true, false)]
    public void T_K14_使えないキーはOSに合わせる(OsKind os, string key, bool ctrl, bool alt, bool reserved)
    {
        var bindings = new ShortcutBindings(Dj1Shortcuts.Create(os));
        string? reason = ShortcutConflicts.FindReserved(bindings, "Deck3.PlayPause", new KeyChord(key, Ctrl: ctrl, Alt: alt));
        Assert.Equal(reserved, reason is not null);
    }

    [Theory]
    [InlineData("Deck1.PlayPause", true, 1, DeckAction.PlayPause)]
    [InlineData("Deck4.HotCue8", true, 4, DeckAction.HotCue8)]
    [InlineData(null, false, 0, DeckAction.Load)]
    [InlineData("App.Help", false, 0, DeckAction.Load)]          // Deck で始まらない
    [InlineData("Deck.PlayPause", false, 0, DeckAction.Load)]    // 番号がない
    [InlineData("Deck1PlayPause", false, 0, DeckAction.Load)]    // 区切りがない
    [InlineData("DeckX.PlayPause", false, 0, DeckAction.Load)]   // 番号が数でない
    [InlineData("Deck0.PlayPause", false, 0, DeckAction.Load)]   // 1 未満
    [InlineData("Deck5.PlayPause", false, 0, DeckAction.Load)]   // 4 を超える
    [InlineData("Deck1.Dance", false, 1, DeckAction.Load)]       // 知らない操作
    [InlineData("Deck1.99", false, 1, DeckAction.Load)]          // 数で書いた知らない操作
    public void T_K15_デッキのコマンドIDを読む(string? id, bool ok, int deck, DeckAction action)
    {
        Assert.Equal(ok, Dj1Shortcuts.TryParseDeckId(id, out int d, out DeckAction a));
        if (ok)
        {
            Assert.Equal(deck, d);
            Assert.Equal(action, a);
            Assert.Equal(id, Dj1Shortcuts.DeckId(d, a));
        }
    }

    [Fact]
    public void T_K16_見出しと押している間の操作とホットキューの番号()
    {
        Assert.Equal("デッキ 2", Dj1Shortcuts.GroupOf("Deck2.Sync"));
        Assert.Equal("アプリ全体", Dj1Shortcuts.GroupOf(Dj1Shortcuts.Record));
        Assert.True(Dj1Shortcuts.IsHold("Deck3.Cue"));
        Assert.False(Dj1Shortcuts.IsHold("Deck3.PlayPause"));
        Assert.False(Dj1Shortcuts.IsHold(Dj1Shortcuts.Help));
        Assert.Equal(1, Dj1Shortcuts.HotCueNumber(DeckAction.HotCue1));
        Assert.Equal(8, Dj1Shortcuts.HotCueNumber(DeckAction.HotCue8));
        Assert.Equal(0, Dj1Shortcuts.HotCueNumber(DeckAction.NextCue));
        Assert.Equal(0, Dj1Shortcuts.HotCueNumber(DeckAction.KeyUp));
    }
}

/// <summary>押したキーで主画面を操作する（キー割り当て テスト仕様書 3.3、T-K31〜K52）。</summary>
public sealed class KeyCommandRouterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dj1-keys-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.FromHours(9)));
    private readonly Dj1Settings _settings = new();
    private readonly List<Dj1Settings> _saved = [];
    private readonly DjMixer _mixer = new();
    private readonly DeckPlayer[] _players;

    public KeyCommandRouterTests()
    {
        Directory.CreateDirectory(_dir);
        _players = [.. Enumerable.Range(1, 4).Select(n => new DeckPlayer(n, new StubDecoder { Handler = (_, _) => StubDecoder.Track(8) }) { KeyLock = false })];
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

    private MainViewModel NewMain() => new(_settings, _saved.Add, _time, _mixer, _players);

    private static KeyInput Down(string key, bool ctrl = false, bool shift = false, bool alt = false, bool repeat = false) =>
        new(key, true, repeat, ctrl, shift, alt);

    private static KeyInput Up(string key, bool shift = false) => new(key, false, false, false, shift, false);

    /// <summary>デッキに曲を載せ、拍の線を入れる（SYNC・ループ・ビートジャンプが押せるように）。</summary>
    private static async Task Ready(DeckSlotViewModel deck)
    {
        await deck.LoadFileAsync("/music/a.wav", "a", "b");
        TempoSyncTests.Pump(deck);
        deck.ApplyAnalysis(TempoSyncTests.Done(120));
    }

    private static void Press(MainViewModel vm, string id)
    {
        KeyChord chord = vm.Keys.Bindings.KeysOf(id)[0];
        Assert.True(vm.HandleKey(Down(chord.Key, chord.Ctrl, chord.Shift, chord.Alt), typing: false));
        vm.HandleKey(new KeyInput(chord.Key, false, false, chord.Ctrl, chord.Shift, chord.Alt), typing: false);
        foreach (DeckSlotViewModel deck in vm.Decks)
        {
            TempoSyncTests.Pump(deck);   // 状態の表示を読み直す
        }
    }

    /// <summary>コマンドにキー（初期値は F12）を割り当てる。前にそのキーを使っていたコマンドからは外す。</summary>
    private static void Assign(MainViewModel vm, string id, string key = "F12")
    {
        ShortcutBindings b = vm.Keys.Bindings.Clone();
        var chord = new KeyChord(key);
        foreach (ShortcutCommand other in b.Catalog.Commands.Where(c => b.KeysOf(c.Id).Contains(chord)))
        {
            b.SetKeys(other.Id, b.KeysOf(other.Id).Where(k => k != chord));
        }

        b.SetKeys(id, [chord]);
        vm.ApplyKeyBindings(b);
    }

    [Fact]
    public void T_K31_割り当てのないキーと修飾キーの違うキーは受け取らない()
    {
        var vm = NewMain();
        Assert.False(vm.HandleKey(Down("Q"), false));
        Assert.False(vm.HandleKey(Down("Z", shift: true), false));
        Assert.False(vm.HandleKey(Up("Q"), false));
        Assert.Null(vm.Keys.Find(new KeyChord("Q")));
        Assert.Equal("Deck1.PlayPause", vm.Keys.Find(new KeyChord("Z")));
        Assert.Throws<ArgumentNullException>(() => vm.HandleKey(null!, false));
        Assert.Throws<ArgumentNullException>(() => new KeyCommandRouter(null!, vm.Keys.Bindings));
        Assert.Throws<ArgumentNullException>(() => new KeyCommandRouter(vm, null!));
        Assert.Throws<ArgumentNullException>(() => vm.Keys.SetBindings(null!));
    }

    [Fact]
    public void T_K32_アプリ全体の操作()
    {
        var vm = NewMain();
        int settings = 0, help = 0, keys = 0;
        vm.SettingsRequested += (_, _) => settings++;
        vm.HelpRequested += (_, _) => help++;
        vm.KeyBindingsRequested += (_, _) => keys++;

        Press(vm, Dj1Shortcuts.ToggleDeckCount);
        Assert.True(vm.IsFourDecks);
        Press(vm, Dj1Shortcuts.Settings);
        Press(vm, Dj1Shortcuts.Help);
        Assign(vm, Dj1Shortcuts.KeyBindings);
        Press(vm, Dj1Shortcuts.KeyBindings);
        Assert.Equal((1, 1, 1), (settings, help, keys));

        Assign(vm, Dj1Shortcuts.ToggleFx);
        Press(vm, Dj1Shortcuts.ToggleFx);
        Assert.True(vm.IsFxOpen);
        Assign(vm, Dj1Shortcuts.LayoutWaveform, "F9");
        Press(vm, Dj1Shortcuts.LayoutWaveform);
        Assert.Equal(ScreenLayout.Waveform, vm.Layout);
        Assign(vm, Dj1Shortcuts.LayoutLibrary, "F10");
        Press(vm, Dj1Shortcuts.LayoutLibrary);
        Assert.Equal(ScreenLayout.Library, vm.Layout);
        Assign(vm, Dj1Shortcuts.LayoutStandard, "F11");
        Press(vm, Dj1Shortcuts.LayoutStandard);
        Assert.Equal(ScreenLayout.Standard, vm.Layout);
    }

    [Fact]
    public void T_K33_ライブラリも録音もなければ元に戻す_録音_読み込みは受け取らない()
    {
        var vm = NewMain();
        Assert.False(vm.HandleKey(Down("Z", ctrl: true), false));
        Assert.False(vm.HandleKey(Down("Y", ctrl: true), false));
        Assert.False(vm.HandleKey(Down("R", ctrl: true), false));
        Assert.False(vm.HandleKey(Down("D1", shift: true), false));
    }

    [Fact]
    public void T_K34_元に戻す_やり直す_読み込みはライブラリへ渡す()
    {
        var lib = new MusicLibrary(Path.Combine(_dir, "library"), new ListLogger(), new NameTagReader(), _time);
        string path = Path.Combine(_dir, "a.mp3");
        File.WriteAllText(path, "x");
        LibraryTrack a = lib.Tracks.Add(path, new TrackTags("a", "", "", "", 8), TrackSources.Local);
        var library = new LibraryViewModel(lib, () => [], new FakeDialogs(), x => x(), _time);
        var vm = NewMain();
        vm.Library = library;
        library.Editor.SetRating(a.Id, 5);

        Assert.True(vm.HandleKey(Down("Z", ctrl: true), false));
        Assert.Equal(0, a.Rating);
        Assert.True(vm.HandleKey(Down("Z", ctrl: true, shift: true), false));
        Assert.Equal(5, a.Rating);
        library.Editor.Undo();
        Assert.True(vm.HandleKey(Down("Y", ctrl: true), false));
        Assert.Equal(5, a.Rating);

        // 曲を選んでいなければ読み込めない（受け取るが何もしない）、選べばそのデッキへ
        Assert.True(vm.HandleKey(Down("D2", shift: true), false));
        library.SelectedRow = library.Rows[0];
        Assert.True(vm.HandleKey(Down("D2", shift: true), false));
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                TempoSyncTests.Pump(vm.Deck2);
                return vm.Deck2.HasTrack;
            },
            TimeSpan.FromSeconds(10)));
        Assert.False(vm.Deck1.HasTrack);
    }

    [Fact]
    public void T_K35_録音の開始と停止()
    {
        var vm = NewMain();
        vm.Recording = new MixRecordingViewModel(_mixer, vm.Decks, (f, n) => new MixRecorder(f, n, pumpInterval: TimeSpan.Zero), () => _dir, _time);
        Assert.True(vm.HandleKey(Down("R", ctrl: true), false));
        Assert.True(vm.Recording.IsRecording);
        Assert.True(vm.HandleKey(Down("R", ctrl: true), false));
        Assert.False(vm.Recording.IsRecording);
    }

    [Fact]
    public async Task T_K36_再生_SYNC_マスター_キー固定_テンポ_移調_取り出し()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck1;
        await Ready(d);

        Press(vm, "Deck1.PlayPause");
        TempoSyncTests.Pump(d);
        Assert.True(d.IsPlaying);
        Press(vm, "Deck1.PlayPause");
        TempoSyncTests.Pump(d, 4800);
        Assert.False(d.IsPlaying);

        Press(vm, "Deck1.Sync");
        Assert.True(d.IsSyncOn);

        Assign(vm, "Deck1.SetMaster");
        Press(vm, "Deck1.SetMaster");
        vm.RefreshDecks();
        Assert.True(d.IsMaster);

        bool keyLock = d.KeyLock;
        Assign(vm, "Deck1.KeyLock");
        Press(vm, "Deck1.KeyLock");
        Assert.NotEqual(keyLock, d.KeyLock);

        d.TempoPercent = 3;
        Assign(vm, "Deck1.ResetTempo");
        Press(vm, "Deck1.ResetTempo");
        Assert.Equal(0, d.TempoPercent);

        Assign(vm, "Deck1.KeyUp");
        Press(vm, "Deck1.KeyUp");
        Assert.Equal(1, d.KeyShift);
        Assign(vm, "Deck1.KeyDown");
        Press(vm, "Deck1.KeyDown");
        Press(vm, "Deck1.KeyDown");
        Assert.Equal(-1, d.KeyShift);
        Assign(vm, "Deck1.ResetKey");
        Press(vm, "Deck1.ResetKey");
        Assert.Equal(0, d.KeyShift);

        Assign(vm, "Deck1.Eject");
        Press(vm, "Deck1.Eject");
        TempoSyncTests.Pump(d);
        Assert.False(d.HasTrack);
    }

    [Fact]
    public async Task T_K37_ループとビートジャンプ()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck2;
        await Ready(d);
        d.Deck.Seek(2);
        TempoSyncTests.Pump(d);

        Press(vm, "Deck2.AutoLoop");
        Assert.True(d.IsLooping);
        double beats = d.LoopBeats;
        Assign(vm, "Deck2.HalveLoop");
        Press(vm, "Deck2.HalveLoop");
        Assert.Equal(beats / 2, d.LoopBeats);
        Assign(vm, "Deck2.DoubleLoop");
        Press(vm, "Deck2.DoubleLoop");
        Assert.Equal(beats, d.LoopBeats);
        Press(vm, "Deck2.AutoLoop");
        Assert.False(d.IsLooping);

        Assign(vm, "Deck2.LoopIn");
        Press(vm, "Deck2.LoopIn");
        d.Deck.Seek(3);
        TempoSyncTests.Pump(d);
        Assign(vm, "Deck2.LoopOut");
        Press(vm, "Deck2.LoopOut");
        Assert.True(d.IsLooping);
        Press(vm, "Deck2.AutoLoop");

        d.Deck.Seek(4);
        TempoSyncTests.Pump(d);
        Assign(vm, "Deck2.BeatJumpForward");
        Press(vm, "Deck2.BeatJumpForward");
        TempoSyncTests.Pump(d);
        double forward = d.Deck.PositionSeconds;
        Assert.True(forward > 4.1);
        Assign(vm, "Deck2.BeatJumpBack");
        Press(vm, "Deck2.BeatJumpBack");
        TempoSyncTests.Pump(d);
        Assert.True(d.Deck.PositionSeconds < forward - 0.1);
    }

    [Fact]
    public async Task T_K38_ホットキューとメモリーキュー()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck1;
        await Ready(d);
        d.Deck.Seek(1);
        TempoSyncTests.Pump(d);

        Press(vm, "Deck1.HotCue1");
        Assert.True(d.HotCues[0].IsSet);
        Assign(vm, "Deck1.HotCue8");
        Press(vm, "Deck1.HotCue8");
        Assert.True(d.HotCues[7].IsSet);

        Assign(vm, "Deck1.MemoryCue");
        Press(vm, "Deck1.MemoryCue");
        int marks = d.CueMarks.Count;
        d.Deck.Seek(5);
        TempoSyncTests.Pump(d);
        Press(vm, "Deck1.MemoryCue");
        Assert.Equal(marks + 1, d.CueMarks.Count);

        Assign(vm, "Deck1.PreviousCue");
        Press(vm, "Deck1.PreviousCue");
        TempoSyncTests.Pump(d);
        double previous = d.Deck.PositionSeconds;
        Assert.True(previous < 4.9);
        Assign(vm, "Deck1.NextCue");
        Press(vm, "Deck1.NextCue");
        TempoSyncTests.Pump(d);
        Assert.True(d.Deck.PositionSeconds > previous);
    }

    // CUE は押している間だけ鳴らし、離すと戻る。離したときに Shift が変わっていても離せる
    [Fact]
    public async Task T_K39_CUEは押している間だけで繰り返しは何もしない()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck1;
        await Ready(d);

        Assert.True(vm.HandleKey(Down("X"), false));
        TempoSyncTests.Pump(d);
        Assert.True(d.IsCuePreview);
        Assert.True(vm.HandleKey(Down("X", repeat: true), false));
        TempoSyncTests.Pump(d);
        Assert.True(d.IsCuePreview);
        Assert.True(vm.HandleKey(Up("X", shift: true), false));
        TempoSyncTests.Pump(d, 4800);
        Assert.False(d.IsCuePreview);
        Assert.False(vm.HandleKey(Up("X"), false));   // もう離した

        // 再生の繰り返しは 2 回押したことにしない
        Assert.True(vm.HandleKey(Down("Z"), false));
        Assert.True(vm.HandleKey(Down("Z", repeat: true), false));
        TempoSyncTests.Pump(d);
        Assert.True(d.IsPlaying);
    }

    [Fact]
    public async Task T_K40_裏に回ったときと割り当てを変えたときは押している間の操作を離す()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck1;
        await Ready(d);
        vm.HandleKey(Down("X"), false);
        TempoSyncTests.Pump(d);
        Assert.True(d.IsCuePreview);
        vm.Keys.ReleaseAll();
        TempoSyncTests.Pump(d, 4800);
        Assert.False(d.IsCuePreview);
        Assert.False(vm.HandleKey(Up("X"), false));

        vm.HandleKey(Down("X"), false);
        TempoSyncTests.Pump(d);
        Assert.True(d.IsCuePreview);
        vm.ApplyKeyBindings(vm.Keys.Bindings.Clone());
        TempoSyncTests.Pump(d, 4800);
        Assert.False(d.IsCuePreview);
    }

    // 判定: 文字の入力中か × (Ctrl か Alt か F キーか) × 元に戻す・やり直すか
    [Theory]
    [InlineData("Z", false, false, "Deck1.PlayPause", false, true)]   // 入力中でなければ働く
    [InlineData("Z", false, false, "Deck1.PlayPause", true, false)]   // 入力中は修飾なしのキーは欄へ
    [InlineData("R", true, false, Dj1Shortcuts.Record, true, true)]   // Ctrl 付きは入力中も働く
    [InlineData("R", false, true, Dj1Shortcuts.Record, true, true)]   // Alt 付きも
    [InlineData("F1", false, false, Dj1Shortcuts.Help, true, true)]   // F キーも
    [InlineData("Z", true, false, Dj1Shortcuts.Undo, true, false)]    // 元に戻すは欄を優先
    [InlineData("Y", true, false, Dj1Shortcuts.Redo, true, false)]    // やり直すも
    [InlineData("Tab", false, false, Dj1Shortcuts.ToggleDeckCount, true, false)]
    public void T_K41_文字の入力中に働くキー(string key, bool ctrl, bool alt, string id, bool typing, bool works) =>
        Assert.Equal(works, !typing || KeyCommandRouter.WorksWhileTyping(new KeyChord(key, ctrl, false, alt), id));

    [Fact]
    public void T_K42_入力中は欄へ渡し入力中でなければ受け取る()
    {
        var vm = NewMain();
        int help = 0;
        vm.HelpRequested += (_, _) => help++;
        Assert.False(vm.HandleKey(Down("Tab"), typing: true));
        Assert.True(vm.IsTwoDecks);
        Assert.True(vm.HandleKey(Down("F1"), typing: true));
        Assert.Equal(1, help);
        Assert.True(vm.HandleKey(Down("Tab"), typing: false));
        Assert.True(vm.IsFourDecks);
    }

    [Theory]
    [InlineData("F1", true)]
    [InlineData("F24", true)]
    [InlineData("F25", false)]
    [InlineData("F0", false)]
    [InlineData("F", false)]
    [InlineData("Fx", false)]
    [InlineData("A1", false)]
    public void T_K43_Fキーの見分け(string key, bool expected) => Assert.Equal(expected, KeyCommandRouter.IsFunctionKey(key));

    [Fact]
    public async Task T_K44_2デッキの表示ではデッキ3と4を操作しない()
    {
        var vm = NewMain();
        DeckSlotViewModel d = vm.Deck3;
        await Ready(d);
        Assign(vm, "Deck3.PlayPause");
        Assert.False(vm.HandleKey(Down("F12"), false));
        TempoSyncTests.Pump(d);
        Assert.False(d.IsPlaying);

        vm.ToggleDeckCountCommand.Execute(null);
        Assert.True(vm.HandleKey(Down("F12"), false));
        TempoSyncTests.Pump(d);
        Assert.True(d.IsPlaying);
    }

    [Fact]
    public void T_K45_曲がなければ押せないコマンドは何もしない()
    {
        var vm = NewMain();
        Assert.True(vm.HandleKey(Down("V"), false));   // 自動ループ（拍がないので押せない）
        Assert.False(vm.Deck1.IsLooping);
    }

    [Fact]
    public void T_K46_割り当ては変えたものだけ保存し次に開くと読み直す()
    {
        var vm = NewMain();
        ShortcutBindings b = vm.Keys.Bindings.Clone();
        b.SetKeys("Deck1.PlayPause", [new KeyChord("Space")]);
        b.SetKeys("Deck2.PlayPause", []);
        vm.ApplyKeyBindings(b);
        Assert.Single(_saved);
        Assert.Equal(new Dictionary<string, string> { ["Deck1.PlayPause"] = "Space", ["Deck2.PlayPause"] = string.Empty }, _settings.Keys.Bindings);
        Assert.Same(b, vm.Keys.Bindings);
        Assert.Equal("Deck1.PlayPause", vm.Keys.Find(new KeyChord("Space")));
        Assert.Null(vm.Keys.Find(new KeyChord("Z")));
        Assert.Null(vm.Keys.Find(new KeyChord("OemQuestion")));

        // 読めない値は無視して初期値、知らない ID は持ち回る
        _settings.Keys.Bindings["Deck1.Cue"] = "Ctrl+Hyper+X";
        _settings.Keys.Bindings["Future.Command"] = "Ctrl+Q";
        var again = NewMain();
        Assert.Equal("Deck1.PlayPause", again.Keys.Find(new KeyChord("Space")));
        Assert.Equal("Deck1.Cue", again.Keys.Find(new KeyChord("X")));
        Assert.Equal("Ctrl+Q", again.Keys.Bindings.ExportKeys()["Future.Command"]);
    }

    [Fact]
    public void T_K47_同じキーが2つにあれば一覧で先のコマンドにする()
    {
        var vm = NewMain();
        ShortcutBindings b = vm.Keys.Bindings.Clone();
        b.SetKeys("Deck4.Eject", [new KeyChord("Z")]);
        vm.ApplyKeyBindings(b);
        Assert.Equal("Deck1.PlayPause", vm.Keys.Find(new KeyChord("Z")));
    }
}

/// <summary>ヘルプの「キー割り当て…」（キー割り当て テスト仕様書 3.5、T-K85）。</summary>
public class HelpKeyBindingsTests
{
    [Fact]
    public void T_K85_開く先があれば押せて呼ぶ_なければ押せない()
    {
        int opened = 0;
        var vm = new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask) { OpenKeyBindings = () => opened++ };
        Assert.True(vm.OpenKeyBindingsCommand.CanExecute(null));
        vm.OpenKeyBindingsCommand.Execute(null);
        Assert.Equal(1, opened);
        Assert.False(new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask).OpenKeyBindingsCommand.CanExecute(null));
    }
}

/// <summary>ヘルプの「説明書（PDF）」（説明書 テスト仕様書 T-M36）。</summary>
public class HelpManualTests
{
    [Fact]
    public void T_M36_開く処理があるときだけ押せる()
    {
        int opened = 0;
        var vm = new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask) { OpenManual = () => opened++ };
        Assert.True(vm.OpenManualCommand.CanExecute(null));
        vm.OpenManualCommand.Execute(null);
        Assert.Equal(1, opened);
        Assert.False(new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask).OpenManualCommand.CanExecute(null));
    }
}
