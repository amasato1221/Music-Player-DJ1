using System.Windows.Input;
using Dj1.Core.Settings;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;

namespace Dj1.ViewModels.Shortcuts;

/// <summary>
/// 押したキーを、今の割り当てのコマンドにして主画面の操作を行う（F-08、詳細設計書 5.8）。
/// 文字の入力欄にいるときは、Ctrl・Alt の付かないキー（F1〜F24 は除く）と、元に戻す・やり直すを働かせない（欄の操作を優先する）。
/// CUE のような押している間だけの操作は、押したキーを覚えておき、離したとき（修飾キーが変わっていても）に戻す。
/// 押しっぱなしの繰り返しは、受け取るだけで何もしない（2 回押したことにしない）。
/// </summary>
public sealed class KeyCommandRouter
{
    private readonly MainViewModel _main;
    private readonly Dictionary<string, Action> _held = new(StringComparer.Ordinal);
    private Dictionary<KeyChord, string> _byChord = [];

    /// <summary>作成する。</summary>
    /// <param name="main">主画面</param>
    /// <param name="bindings">今の割り当て</param>
    public KeyCommandRouter(MainViewModel main, ShortcutBindings bindings)
    {
        _main = main ?? throw new ArgumentNullException(nameof(main));
        Bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        Rebuild();
    }

    /// <summary>今の割り当て</summary>
    public ShortcutBindings Bindings { get; private set; }

    /// <summary>
    /// 割り当てを入れ替える（キー割り当ての画面の OK）。押している間の操作は先に離したことにする。
    /// </summary>
    /// <param name="bindings">新しい割り当て</param>
    public void SetBindings(ShortcutBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ReleaseAll();
        Bindings = bindings;
        Rebuild();
    }

    /// <summary>そのキーの組み合わせのコマンド ID（なければ null）。</summary>
    /// <param name="chord">キーの組み合わせ</param>
    public string? Find(KeyChord chord) => _byChord.GetValueOrDefault(chord);

    /// <summary>押している間の操作をすべて離したことにする（ウィンドウが裏に回って、離したことが届かないとき）。</summary>
    public void ReleaseAll()
    {
        Action[] releases = [.. _held.Values];
        _held.Clear();
        foreach (Action release in releases)
        {
            release();
        }
    }

    /// <summary>
    /// キーの入力を受ける。
    /// </summary>
    /// <param name="key">キー（キー名は WPF の Key の名前。Mac の ⌘ は Ctrl）</param>
    /// <param name="typing">文字の入力欄にいるか</param>
    /// <returns>受け取った（ほかの部品へ渡さない）なら true</returns>
    public bool Handle(KeyInput key, bool typing)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!key.IsDown)
        {
            if (_held.Remove(key.Key, out Action? release))
            {
                release();
                return true;
            }

            return false;
        }

        var chord = new KeyChord(key.Key, key.Ctrl, key.Shift, key.Alt);
        string? id = Find(chord);
        if (id is null || (typing && !WorksWhileTyping(chord, id)))
        {
            return false;
        }

        if (Resolve(id) is not { } actions)
        {
            return false;
        }

        if (!key.IsRepeat)
        {
            actions.Press();
            if (actions.Release is { } up)
            {
                _held[key.Key] = up;
            }
        }

        return true;
    }

    /// <summary>文字の入力欄でも働くキーか（Ctrl・Alt 付きか F キーで、元に戻す・やり直すでないもの）。</summary>
    /// <param name="chord">キーの組み合わせ</param>
    /// <param name="id">コマンド ID</param>
    internal static bool WorksWhileTyping(KeyChord chord, string id) =>
        (chord.Ctrl || chord.Alt || IsFunctionKey(chord.Key)) && id is not (Dj1Shortcuts.Undo or Dj1Shortcuts.Redo);

    /// <summary>F1〜F24 のキー名か。</summary>
    /// <param name="key">キー名</param>
    internal static bool IsFunctionKey(string key) =>
        key.Length >= 2 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out int n) && n is >= 1 and <= 24;

    // 割り当ての一覧から「キー → コマンド」を作る。同じキーが 2 つにあれば、一覧で先のコマンドにする（画面では重なりを止めている）
    private void Rebuild()
    {
        var map = new Dictionary<KeyChord, string>();
        foreach (ShortcutCommand command in Bindings.Catalog.Commands)
        {
            foreach (KeyChord chord in Bindings.KeysOf(command.Id))
            {
                map.TryAdd(chord, command.Id);
            }
        }

        _byChord = map;
    }

    // コマンドを、押したときの処理と離したときの処理にする。操作する先がない（ライブラリ・録音がない、隠れているデッキ）なら null
    private (Action Press, Action? Release)? Resolve(string id)
    {
        if (Dj1Shortcuts.TryParseDeckId(id, out int number, out DeckAction action))
        {
            return ResolveDeck(number, action);
        }

        return id switch
        {
            Dj1Shortcuts.ToggleDeckCount => Of(_main.ToggleDeckCountCommand),
            Dj1Shortcuts.Settings => Of(_main.OpenSettingsCommand),
            Dj1Shortcuts.Help => Of(_main.OpenHelpCommand),
            Dj1Shortcuts.KeyBindings => Of(_main.OpenKeyBindingsCommand),
            Dj1Shortcuts.ToggleFx => Of(_main.ToggleFxCommand),
            Dj1Shortcuts.LayoutStandard => Of(_main.SetLayoutCommand, ScreenLayout.Standard),
            Dj1Shortcuts.LayoutWaveform => Of(_main.SetLayoutCommand, ScreenLayout.Waveform),
            Dj1Shortcuts.LayoutLibrary => Of(_main.SetLayoutCommand, ScreenLayout.Library),
            Dj1Shortcuts.Undo when _main.Library is { } library => (() => library.Undo(), null),
            Dj1Shortcuts.Redo when _main.Library is { } library => (() => library.Redo(), null),
            Dj1Shortcuts.Record when _main.Recording is { } recording => Of(recording.ToggleCommand),
            _ => null,
        };
    }

    private (Action Press, Action? Release)? ResolveDeck(int number, DeckAction action)
    {
        // 2 デッキの表示では、隠れているデッキ 3・4 は操作しない
        if (number > 2 && _main.IsTwoDecks)
        {
            return null;
        }

        DeckSlotViewModel deck = _main.Decks[number - 1];
        int hotCue = Dj1Shortcuts.HotCueNumber(action);
        if (hotCue > 0)
        {
            return Of(deck.HotCues[hotCue - 1].PressCommand);
        }

        return action switch
        {
            DeckAction.Load => _main.Library is { } library ? Of(library.LoadToDeckCommand, number) : null,
            DeckAction.PlayPause => Of(deck.PlayPauseCommand),
            DeckAction.Cue => (() => Run(deck.CueDownCommand, null), () => Run(deck.CueUpCommand, null)),
            DeckAction.Sync => Of(deck.ToggleSyncCommand),
            DeckAction.SetMaster => Of(deck.SetMasterCommand),
            DeckAction.AutoLoop => Of(deck.AutoLoopCommand),
            DeckAction.HalveLoop => Of(deck.HalveLoopCommand),
            DeckAction.DoubleLoop => Of(deck.DoubleLoopCommand),
            DeckAction.LoopIn => Of(deck.LoopInCommand),
            DeckAction.LoopOut => Of(deck.LoopOutCommand),
            DeckAction.BeatJumpBack => Of(deck.BeatJumpBackCommand),
            DeckAction.BeatJumpForward => Of(deck.BeatJumpForwardCommand),
            DeckAction.MemoryCue => Of(deck.MemoryCueCommand),
            DeckAction.PreviousCue => Of(deck.PreviousCueCommand),
            DeckAction.NextCue => Of(deck.NextCueCommand),
            DeckAction.KeyUp => Of(deck.KeyUpCommand),
            DeckAction.KeyDown => Of(deck.KeyDownCommand),
            DeckAction.ResetKey => Of(deck.ResetKeyCommand),
            DeckAction.KeyLock => Of(deck.ToggleKeyLockCommand),
            DeckAction.ResetTempo => Of(deck.ResetTempoCommand),
            _ => Of(deck.EjectCommand),
        };
    }

    private static (Action Press, Action? Release) Of(ICommand command, object? parameter = null) => (() => Run(command, parameter), null);

    // 押せないとき（曲がない・拍がないなど）は何もしない
    private static void Run(ICommand command, object? parameter)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }
}
