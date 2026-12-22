using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dj1.App.Hosting;
using Dj1.App.Views;
using Dj1.Core.Settings;
using Dj1.Tests.Shared;
using Dj1.ViewModels;
using Dj1.ViewModels.Shortcuts;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Shortcuts;
using MusicSoftware.Core.ViewModels;

namespace Dj1.App.Tests;

/// <summary>キー割り当ての窓（W-10）とヘルプからの開き方・組み立て（キー割り当て テスト仕様書 3.5・3.6、T-K71〜K84）。</summary>
public class KeyBindingsWindowTests
{
    private sealed class NoDispatcher : IUiDispatcher
    {
        public void Post(Action action) => action();

        public bool CheckAccess() => true;
    }

    private static ShortcutSettingsViewModel NewVm() =>
        new(new ShortcutBindings(Dj1Shortcuts.Create(OsKind.Windows)), null, new NoDispatcher());

    private static T Find<T>(Window w, string name) where T : Control => w.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    /// <summary>ボタンの真ん中をマウスで押して離す（本物の操作と同じ流れでコマンドが動く）。</summary>
    private static void Click(Window w, Button button)
    {
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), w)!.Value;
        w.MouseDown(center, MouseButton.Left);
        w.MouseUp(center, MouseButton.Left);
        Ui.Flush();
    }

    private static (KeyBindingsWindow Window, Task<bool?> Result) Open(ShortcutSettingsViewModel vm, OsKind os = OsKind.Windows)
    {
        var owner = new Window { Width = 400, Height = 300 };
        owner.Show();
        var w = new KeyBindingsWindow(vm, os);
        Task<bool?> result = w.ShowDialog<bool?>(owner);
        Ui.Flush();
        return (w, result);
    }

    /// <summary>画面の写真を残す（DJ1_SCREENSHOT_DIR があるときだけ保存する）。</summary>
    private static void SaveShot(Window w, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("DJ1_SCREENSHOT_DIR");
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            using var file = File.Create(Path.Combine(dir, name));
            frame!.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static ShortcutRowViewModel Row(ShortcutSettingsViewModel vm, string id) => vm.Rows.First(r => r.Command.Id == id);

    [Fact]
    public void T_K71_一覧に全部の操作が並び選ぶと名前とキーが出る() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        Assert.Equal(11 + (4 * 29), vm.Rows.Count);
        Assert.True(Find<TextBlock>(w, "SelectionHintText").IsEffectivelyVisible);
        Assert.False(Find<Button>(w, "CaptureButton").IsEffectivelyVisible);
        vm.SelectedRow = Row(vm, "Deck1.PlayPause");
        Ui.Flush();
        Assert.Equal("デッキ 1：再生／一時停止", Find<TextBlock>(w, "SelectedNameText").Text);
        Assert.Equal("Z", Find<TextBlock>(w, "SelectedKeyText").Text);
        Assert.True(Find<Button>(w, "CaptureButton").IsEffectivelyVisible);
        Assert.Equal(KeyBindingsWindow.Note, Find<TextBlock>(w, "NoteText").Text);
        SaveShot(w, "キー割り当て.png");
        w.Close();
    });

    [Fact]
    public void T_K72_検索でデッキの操作に絞り込める() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        Find<TextBox>(w, "SearchBox").Text = "デッキ 2";
        Ui.Flush();
        Assert.Equal(29, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.StartsWith("デッキ 2：", r.Name));
        w.Close();
    });

    [Fact]
    public void T_K73_キーを登録で次に押したキーを割り当てる_修飾キーだけなら待つ() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        vm.SelectedRow = Row(vm, "Deck3.PlayPause");
        Ui.Flush();
        Click(w, Find<Button>(w, "CaptureButton"));
        Assert.True(vm.IsCapturingKey);
        w.KeyPressQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        Assert.True(vm.IsCapturingKey);
        w.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.Shift);
        Ui.Flush();
        Assert.False(vm.IsCapturingKey);
        Assert.Equal("Shift+Q", vm.Bindings.KeysOf("Deck3.PlayPause").Single().DisplayText);
        Assert.Equal("●", Row(vm, "Deck3.PlayPause").ChangedMark);

        // 待っていないときのキーは割り当てに使わない（ふつうに部品へ渡る）
        var e = new KeyEventArgs { Key = Key.W, RoutedEvent = InputElement.KeyDownEvent };
        w.OnPreviewKeyDown(w, e);
        Assert.False(e.Handled);
        w.Close();
    });

    [Theory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Meta)]
    public void T_K74_CtrlとCommandはどちらもCtrlとして登録する(RawInputModifiers modifiers) => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        vm.SelectedRow = Row(vm, Dj1Shortcuts.ToggleFx);
        Ui.Flush();
        Click(w, Find<Button>(w, "CaptureButton"));
        w.KeyPressQwerty(PhysicalKey.F, modifiers | RawInputModifiers.Alt);
        Ui.Flush();
        Assert.Equal(new KeyChord("F", Ctrl: true, Alt: true), vm.Bindings.KeysOf(Dj1Shortcuts.ToggleFx).Single());
        w.Close();
    });

    [Fact]
    public void T_K75_重なるキーは付け替えるかやめるかを聞く() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        vm.SelectedRow = Row(vm, "Deck3.PlayPause");
        Ui.Flush();
        Click(w, Find<Button>(w, "CaptureButton"));
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.None);
        Ui.Flush();
        Assert.True(vm.HasPendingConflict);
        Assert.Contains("デッキ 1：再生／一時停止", Find<TextBlock>(w, "MessageText").Text);
        SaveShot(w, "キー割り当て_重なり.png");
        Click(w, Find<Button>(w, "CancelConflictButton"));
        Assert.Equal("Z", ShortcutBindings.FormatKeys(vm.Bindings.KeysOf("Deck1.PlayPause")));

        Click(w, Find<Button>(w, "CaptureButton"));
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.None);
        Ui.Flush();
        Click(w, Find<Button>(w, "ConfirmButton"));
        Assert.Empty(vm.Bindings.KeysOf("Deck1.PlayPause"));
        Assert.Equal("Z", ShortcutBindings.FormatKeys(vm.Bindings.KeysOf("Deck3.PlayPause")));
        w.Close();
    });

    [Theory]
    [InlineData(OsKind.Windows, PhysicalKey.F4, RawInputModifiers.Alt, true)]
    [InlineData(OsKind.MacOS, PhysicalKey.Q, RawInputModifiers.Meta, true)]
    [InlineData(OsKind.MacOS, PhysicalKey.F4, RawInputModifiers.Alt, false)]
    public void T_K76_使えないキーは理由を出して登録しない(OsKind os, PhysicalKey key, RawInputModifiers modifiers, bool reserved) => Ui.Run(() =>
    {
        var vm = new ShortcutSettingsViewModel(new ShortcutBindings(Dj1Shortcuts.Create(os)), null, new NoDispatcher());
        var (w, _) = Open(vm, os);
        vm.SelectedRow = Row(vm, Dj1Shortcuts.KeyBindings);
        Ui.Flush();
        vm.CaptureKeyCommand.Execute(null);
        w.KeyPressQwerty(key, modifiers);
        Ui.Flush();
        Assert.Equal(reserved, Find<TextBlock>(w, "MessageText").Text!.Contains("割り当てられません", StringComparison.Ordinal));
        Assert.Equal(reserved, vm.Bindings.KeysOf(Dj1Shortcuts.KeyBindings).Count == 0);
        Assert.Equal(os == OsKind.MacOS ? KeyBindingsWindow.Note + KeyBindingsWindow.MacNote : KeyBindingsWindow.Note, Find<TextBlock>(w, "NoteText").Text);
        w.Close();
    });

    [Fact]
    public void T_K77_追加_キーなし_初期値に戻す_すべて初期値に戻す_待つのをやめる() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        vm.SelectedRow = Row(vm, "Deck1.PlayPause");
        Ui.Flush();
        Click(w, Find<Button>(w, "AddButton"));
        w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Ui.Flush();
        Assert.Equal("Z, Space", Find<TextBlock>(w, "SelectedKeyText").Text);
        Click(w, Find<Button>(w, "ClearButton"));
        Assert.Equal("（なし）", Find<TextBlock>(w, "SelectedKeyText").Text);
        Click(w, Find<Button>(w, "ResetRowButton"));
        Assert.Equal("Z", Find<TextBlock>(w, "SelectedKeyText").Text);

        Click(w, Find<Button>(w, "CaptureButton"));
        Click(w, Find<Button>(w, "CancelInputButton"));
        Assert.False(vm.IsCapturingKey);

        vm.Bindings.SetKeys("Deck2.Sync", []);
        Click(w, Find<Button>(w, "ResetAllButton"));
        Assert.False(vm.Bindings.IsKeyCustomized("Deck2.Sync"));
        w.Close();
    });

    [Fact]
    public void T_K78_OKはtrue_キャンセルとバツはfalse() => Ui.Run(() =>
    {
        var (ok, okResult) = Open(NewVm());
        Click(ok, Find<Button>(ok, "OkButton"));
        Assert.True(okResult.IsCompleted);
        Assert.True(okResult.Result);

        var (cancel, cancelResult) = Open(NewVm());
        Click(cancel, Find<Button>(cancel, "CancelButton"));
        Assert.False(cancelResult.Result);

        var (closed, closedResult) = Open(NewVm());
        closed.Close();
        Ui.Flush();
        Assert.Null(closedResult.Result);
    });

    [Fact]
    public void T_K79_ShowAsyncと窓口はOKだけtrueを返す() => Ui.RunAsync(async () =>
    {
        var owner = new Window();
        owner.Show();
        var vm = NewVm();
        Task<bool> shown = KeyBindingsWindow.ShowAsync(owner, vm);
        Ui.Flush();
        KeyBindingsWindow w = owner.OwnedWindows.OfType<KeyBindingsWindow>().Single();
        Click(w, Find<Button>(w, "OkButton"));
        Assert.True(await shown);

        Task<bool> closed = KeyBindingsWindow.ShowAsync(owner, NewVm());
        Ui.Flush();
        owner.OwnedWindows.OfType<KeyBindingsWindow>().Single().Close();
        Assert.False(await closed);
        await Assert.ThrowsAsync<ArgumentNullException>(() => KeyBindingsWindow.ShowAsync(owner, null!));

        // 本物の小さな画面の窓口からも同じ窓が出る
        Task<bool> viaDialogs = new AvaloniaAppDialogs(owner).ShowKeyBindingsAsync(NewVm());
        Ui.Flush();
        KeyBindingsWindow w2 = owner.OwnedWindows.OfType<KeyBindingsWindow>().Single();
        Click(w2, Find<Button>(w2, "CancelButton"));
        Assert.False(await viaDialogs);
    });

    [Fact]
    public void T_K80_中身なしで作れる() => Ui.Run(() =>
    {
        var w = new KeyBindingsWindow();
        w.Show();
        var e = new KeyEventArgs { Key = Key.Z, RoutedEvent = InputElement.KeyDownEvent };
        w.OnPreviewKeyDown(w, e);
        Assert.False(e.Handled);
        w.Close();
    });

    [Fact]
    public void T_K81_閉じると登録の待ちをやめる() => Ui.Run(() =>
    {
        var vm = NewVm();
        var (w, _) = Open(vm);
        vm.SelectedRow = Row(vm, "Deck1.Sync");
        vm.CaptureKeyCommand.Execute(null);
        Assert.True(vm.IsCapturingKey);
        w.Close();
        Ui.Flush();
        Assert.False(vm.IsCapturingKey);
    });

    [Fact]
    public void T_K82_ヘルプのキー割り当てはヘルプを閉じてから開く_開く先がなければ押せない() => Ui.Run(() =>
    {
        var owner = new Window();
        owner.Show();
        int opened = 0;
        var vm = new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask) { OpenKeyBindings = () => opened++ };
        Task shown = HelpWindow.ShowAsync(owner, vm);
        Ui.Flush();
        HelpWindow help = owner.OwnedWindows.OfType<HelpWindow>().Single();
        SaveShot(help, "ヘルプ_キー割り当て.png");
        Click(help, Find<Button>(help, "KeyBindingsButton"));
        Assert.True(shown.IsCompleted);
        Assert.Equal(1, opened);

        var none = new HelpViewModel("1.0.0", "/logs", () => string.Empty, () => Task.CompletedTask);
        Assert.False(none.OpenKeyBindingsCommand.CanExecute(null));
        _ = HelpWindow.ShowAsync(owner, none);
        Ui.Flush();
        HelpWindow help2 = owner.OwnedWindows.OfType<HelpWindow>().Single();
        Assert.False(Find<Button>(help2, "KeyBindingsButton").IsEffectivelyEnabled);
        help2.Close();
    });
}

/// <summary>キー割り当ての組み立て（AppHost、キー割り当て テスト仕様書 3.6）。</summary>
public class AppHostKeyBindingsTests
{
    private readonly MemorySettingsStore _store = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly ListLogger _log = new();

    private AppHost Create() => new(new AppHostOptions
    {
        MasterDevice = new FakeOutputDevice(),
        CueDevice = new FakeOutputDevice(),
        Settings = _store,
        Logger = _log,
        Time = new FixedTime(DateTimeOffset.UnixEpoch),
        Dialogs = _dialogs,
        CreateUpdateClient = _ => new FakeUpdateClient(),
        RequestShutdown = () => { },
        AppVersion = "1.0.0",
        LogFolder = "/logs",
    });

    [Fact]
    public async Task T_K83_OKなら入れ替えて保存しキャンセルなら変えない()
    {
        using var host = Create();
        Assert.False(await host.OpenKeyBindingsAsync());   // 起動前は何もしない
        Assert.Empty(_dialogs.Shown);

        MainViewModel main = host.Start();
        ShortcutSettingsViewModel? shown = null;
        _dialogs.KeyBindings = vm =>
        {
            shown = vm;
            vm.Bindings.SetKeys("Deck1.PlayPause", [new KeyChord("Space")]);
            return Task.FromResult(false);
        };
        Assert.False(await host.OpenKeyBindingsAsync());
        Assert.NotNull(shown);
        Assert.NotSame(main.Keys.Bindings, shown!.Bindings);   // 複製を編集する
        Assert.Equal("Deck1.PlayPause", main.Keys.Find(new KeyChord("Z")));

        _dialogs.KeyBindings = vm =>
        {
            vm.Bindings.SetKeys("Deck1.PlayPause", [new KeyChord("Space")]);
            return Task.FromResult(true);
        };
        main.OpenKeyBindingsCommand.Execute(null);
        Assert.Equal("Deck1.PlayPause", main.Keys.Find(new KeyChord("Space")));
        Assert.Equal("Space", ((KeySettings)_store.Sections[Dj1SettingsService.KeysSection]).Bindings["Deck1.PlayPause"]);
        Assert.Contains(_log.Lines, e => e.Contains("キーの割り当てを変えました", StringComparison.Ordinal));
        Assert.Equal(["keybindings", "keybindings"], _dialogs.Shown.Where(s => s == "keybindings"));
    }

    [Fact]
    public void T_K84_ヘルプからキー割り当てを開ける()
    {
        using var host = Create();
        MainViewModel main = host.Start();
        HelpViewModel? help = null;
        _dialogs.Help = vm =>
        {
            help = vm;
            return Task.CompletedTask;
        };
        main.OpenHelpCommand.Execute(null);
        Assert.True(help!.OpenKeyBindingsCommand.CanExecute(null));
        help.OpenKeyBindingsCommand.Execute(null);
        Assert.Contains("keybindings", _dialogs.Shown);
    }
}
