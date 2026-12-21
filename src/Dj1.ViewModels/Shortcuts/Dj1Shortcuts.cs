using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Shortcuts;

namespace Dj1.ViewModels.Shortcuts;

/// <summary>デッキの操作（キー割り当てのコマンド ID の後ろ半分。保存に使うので変えない）。</summary>
public enum DeckAction
{
    /// <summary>ライブラリで選んだ曲を読み込む</summary>
    Load,

    /// <summary>再生／一時停止</summary>
    PlayPause,

    /// <summary>CUE（押している間だけ鳴らす。離すと戻る）</summary>
    Cue,

    /// <summary>SYNC の入・切</summary>
    Sync,

    /// <summary>マスターにする</summary>
    SetMaster,

    /// <summary>自動ループの入・切</summary>
    AutoLoop,

    /// <summary>ループを半分に</summary>
    HalveLoop,

    /// <summary>ループを倍に</summary>
    DoubleLoop,

    /// <summary>手動ループの IN</summary>
    LoopIn,

    /// <summary>手動ループの OUT</summary>
    LoopOut,

    /// <summary>ビートジャンプ（戻る）</summary>
    BeatJumpBack,

    /// <summary>ビートジャンプ（進む）</summary>
    BeatJumpForward,

    /// <summary>メモリーキューを打つ・消す</summary>
    MemoryCue,

    /// <summary>前のメモリーキューへ</summary>
    PreviousCue,

    /// <summary>次のメモリーキューへ</summary>
    NextCue,

    /// <summary>ホットキュー 1</summary>
    HotCue1,

    /// <summary>ホットキュー 2</summary>
    HotCue2,

    /// <summary>ホットキュー 3</summary>
    HotCue3,

    /// <summary>ホットキュー 4</summary>
    HotCue4,

    /// <summary>ホットキュー 5</summary>
    HotCue5,

    /// <summary>ホットキュー 6</summary>
    HotCue6,

    /// <summary>ホットキュー 7</summary>
    HotCue7,

    /// <summary>ホットキュー 8</summary>
    HotCue8,

    /// <summary>半音上げる</summary>
    KeyUp,

    /// <summary>半音下げる</summary>
    KeyDown,

    /// <summary>移調を ±0 に戻す</summary>
    ResetKey,

    /// <summary>キー固定の入・切</summary>
    KeyLock,

    /// <summary>テンポを 0% に戻す</summary>
    ResetTempo,

    /// <summary>曲を取り出す</summary>
    Eject,
}

/// <summary>
/// DJ1 のキー割り当ての一覧（F-08・W-10、詳細設計書 5.8）。部品は P1 の <see cref="ShortcutCatalog"/>・<see cref="ShortcutBindings"/>・
/// <see cref="ShortcutConflicts"/> をそのまま使う（P1 は変更しない）。
/// DJ1 はモードを持たず、どのキーも同時に働くので、コマンドの場所はすべて「アプリ全体」（<see cref="ModeIds.App"/>）にする
/// （場所が同じなので、デッキ 1 とデッキ 2 のキーの重なりも見つかる）。デッキの操作は名前の頭に「デッキ 1：」を付けて見分ける
/// （キー割り当ての画面は P1 の ShortcutSettingsViewModel をそのまま使い、検索で絞り込める）。
/// </summary>
public static class Dj1Shortcuts
{
    /// <summary>2/4 デッキの切り替え</summary>
    public const string ToggleDeckCount = "App.ToggleDeckCount";

    /// <summary>設定を開く</summary>
    public const string Settings = "App.Settings";

    /// <summary>ヘルプを開く</summary>
    public const string Help = "App.Help";

    /// <summary>キー割り当てを開く</summary>
    public const string KeyBindings = "App.KeyBindings";

    /// <summary>元に戻す</summary>
    public const string Undo = "Edit.Undo";

    /// <summary>やり直す</summary>
    public const string Redo = "Edit.Redo";

    /// <summary>録音の開始・停止</summary>
    public const string Record = "App.Record";

    /// <summary>FX の欄の表示・非表示</summary>
    public const string ToggleFx = "App.ToggleFx";

    /// <summary>画面の並び：標準</summary>
    public const string LayoutStandard = "App.Layout.Standard";

    /// <summary>画面の並び：波形大</summary>
    public const string LayoutWaveform = "App.Layout.Waveform";

    /// <summary>画面の並び：ライブラリ大</summary>
    public const string LayoutLibrary = "App.Layout.Library";

    /// <summary>デッキの数</summary>
    public const int DeckCount = 4;

    /// <summary>アプリ全体の見出し</summary>
    public const string AppGroup = "アプリ全体";

    private const string DeckPrefix = "Deck";

    // デッキの操作の名前（画面に出す）
    private static readonly Dictionary<DeckAction, string> ActionNames = new()
    {
        [DeckAction.Load] = "選んだ曲を読み込む",
        [DeckAction.PlayPause] = "再生／一時停止",
        [DeckAction.Cue] = "CUE（押している間）",
        [DeckAction.Sync] = "SYNC",
        [DeckAction.SetMaster] = "マスターにする",
        [DeckAction.AutoLoop] = "自動ループ",
        [DeckAction.HalveLoop] = "ループを半分に",
        [DeckAction.DoubleLoop] = "ループを倍に",
        [DeckAction.LoopIn] = "ループ IN",
        [DeckAction.LoopOut] = "ループ OUT",
        [DeckAction.BeatJumpBack] = "ビートジャンプ（戻る）",
        [DeckAction.BeatJumpForward] = "ビートジャンプ（進む）",
        [DeckAction.MemoryCue] = "メモリーキュー",
        [DeckAction.PreviousCue] = "前のメモリーキューへ",
        [DeckAction.NextCue] = "次のメモリーキューへ",
        [DeckAction.HotCue1] = "ホットキュー 1",
        [DeckAction.HotCue2] = "ホットキュー 2",
        [DeckAction.HotCue3] = "ホットキュー 3",
        [DeckAction.HotCue4] = "ホットキュー 4",
        [DeckAction.HotCue5] = "ホットキュー 5",
        [DeckAction.HotCue6] = "ホットキュー 6",
        [DeckAction.HotCue7] = "ホットキュー 7",
        [DeckAction.HotCue8] = "ホットキュー 8",
        [DeckAction.KeyUp] = "半音上げる（♯）",
        [DeckAction.KeyDown] = "半音下げる（♭）",
        [DeckAction.ResetKey] = "移調を ±0 に",
        [DeckAction.KeyLock] = "キー固定",
        [DeckAction.ResetTempo] = "テンポを 0% に",
        [DeckAction.Eject] = "曲を取り出す",
    };

    /// <summary>
    /// 一覧を作る。使えないキーは OS に合わせる（Windows・その他は Alt+F4、Mac は ⌘Q・⌘W・⌘H。⌘ は Ctrl として表す）。
    /// </summary>
    /// <param name="os">動いている OS</param>
    public static ShortcutCatalog Create(OsKind os)
    {
        var list = new List<ShortcutCommand>
        {
            App(ToggleDeckCount, "2 デッキ／4 デッキの切り替え", K("Tab")),
            App(Settings, "設定を開く", C("OemComma")),
            App(Help, "ヘルプを開く", K("F1")),
            App(KeyBindings, "キー割り当てを開く"),
            App(Undo, "元に戻す", C("Z")),
            App(Redo, "やり直す", C("Y"), new KeyChord("Z", Ctrl: true, Shift: true)),
            App(Record, "録音の開始・停止", C("R")),
            App(ToggleFx, "FX の欄の表示・非表示"),
            App(LayoutStandard, "画面の並び：標準"),
            App(LayoutWaveform, "画面の並び：波形大"),
            App(LayoutLibrary, "画面の並び：ライブラリ大"),
        };

        for (int deck = 1; deck <= DeckCount; deck++)
        {
            foreach (DeckAction action in Enum.GetValues<DeckAction>())
            {
                list.Add(new ShortcutCommand(DeckId(deck, action), ModeIds.App, $"{DeckName(deck)}：{ActionNames[action]}", DefaultDeckKeys(deck, action)));
            }
        }

        List<ReservedKeys> reserved = os == OsKind.MacOS
            ?
            [
                Reserved(new KeyChord("Q", Ctrl: true), "Mac の「終了」（⌘Q）に使います"),
                Reserved(new KeyChord("W", Ctrl: true), "Mac の「ウィンドウを閉じる」（⌘W）に使います"),
                Reserved(new KeyChord("H", Ctrl: true), "Mac の「隠す」（⌘H）に使います"),
            ]
            : [Reserved(new KeyChord("F4", Alt: true), "Windows の「閉じる」に使います")];

        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [ModeIds.App] = AppGroup };
        return new ShortcutCatalog(list, reserved, names);
    }

    /// <summary>デッキの操作のコマンド ID（"Deck1.PlayPause" など）。</summary>
    /// <param name="deck">デッキの番号（1〜4）</param>
    /// <param name="action">操作</param>
    public static string DeckId(int deck, DeckAction action) => $"{DeckPrefix}{deck}.{action}";

    /// <summary>
    /// デッキの操作のコマンド ID を読む。デッキの操作でなければ false。
    /// </summary>
    /// <param name="id">コマンド ID</param>
    /// <param name="deck">デッキの番号（1〜4）</param>
    /// <param name="action">操作</param>
    public static bool TryParseDeckId(string? id, out int deck, out DeckAction action)
    {
        deck = 0;
        action = default;
        if (id is null || !id.StartsWith(DeckPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        int dot = id.IndexOf('.', StringComparison.Ordinal);
        return dot > DeckPrefix.Length
            && int.TryParse(id.AsSpan(DeckPrefix.Length, dot - DeckPrefix.Length), out deck)
            && deck is >= 1 and <= DeckCount
            && Enum.TryParse(id.AsSpan(dot + 1), ignoreCase: false, out action)
            && Enum.IsDefined(action);
    }

    /// <summary>画面の見出し（「アプリ全体」「デッキ 1」など）。</summary>
    /// <param name="id">コマンド ID</param>
    public static string GroupOf(string id) => TryParseDeckId(id, out int deck, out _) ? DeckName(deck) : AppGroup;

    /// <summary>デッキの名前（「デッキ 1」。デッキの操作の名前の頭に付け、検索でも絞り込める）。</summary>
    /// <param name="deck">デッキの番号</param>
    public static string DeckName(int deck) => $"デッキ {deck}";

    /// <summary>押している間だけ働く操作か（離したときにも知らせる）。</summary>
    /// <param name="id">コマンド ID</param>
    public static bool IsHold(string id) => TryParseDeckId(id, out _, out DeckAction action) && action == DeckAction.Cue;

    /// <summary>ホットキューの番号（1〜8。ホットキューでなければ 0）。</summary>
    /// <param name="action">操作</param>
    public static int HotCueNumber(DeckAction action) =>
        action is >= DeckAction.HotCue1 and <= DeckAction.HotCue8 ? action - DeckAction.HotCue1 + 1 : 0;

    // デッキの初期値のキー。デッキ 1 は左手（Z X C V と 1〜4）、デッキ 2 は右手（/ . , M と 7〜0）。
    // 読み込みは Shift+1〜4（画面遷移図 4 章）。デッキ 3・4 は読み込み以外は初期値なし（W-10 で割り当てる）。
    private static KeyChord[] DefaultDeckKeys(int deck, DeckAction action)
    {
        if (action == DeckAction.Load)
        {
            return [new KeyChord($"D{deck}", Shift: true)];
        }

        string? key = (deck, action) switch
        {
            (1, DeckAction.PlayPause) => "Z",
            (1, DeckAction.Cue) => "X",
            (1, DeckAction.Sync) => "C",
            (1, DeckAction.AutoLoop) => "V",
            (1, DeckAction.HotCue1) => "D1",
            (1, DeckAction.HotCue2) => "D2",
            (1, DeckAction.HotCue3) => "D3",
            (1, DeckAction.HotCue4) => "D4",
            (2, DeckAction.PlayPause) => "OemQuestion",
            (2, DeckAction.Cue) => "OemPeriod",
            (2, DeckAction.Sync) => "OemComma",
            (2, DeckAction.AutoLoop) => "M",
            (2, DeckAction.HotCue1) => "D7",
            (2, DeckAction.HotCue2) => "D8",
            (2, DeckAction.HotCue3) => "D9",
            (2, DeckAction.HotCue4) => "D0",
            _ => null,
        };
        return key is null ? [] : [K(key)];
    }

    private static KeyChord K(string key) => new(key);

    private static KeyChord C(string key) => new(key, Ctrl: true);

    private static ShortcutCommand App(string id, string name, params KeyChord[] keys) => new(id, ModeIds.App, name, keys);

    private static ReservedKeys Reserved(KeyChord chord, string reason) => new(ModeIds.App, [], false, chord, reason);
}
