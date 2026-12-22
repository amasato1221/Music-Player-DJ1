namespace Dj1.Core.Settings;

/// <summary>
/// 設定の値の決まり（範囲外・未知の値を初期値に戻す）。手で書き換えた設定ファイルや古い版の値でも安全に動くようにする。
/// </summary>
public static class SettingsRules
{
    /// <summary>バッファの最小（ミリ秒）</summary>
    public const int MinBufferMs = 5;

    /// <summary>バッファの最大（ミリ秒）</summary>
    public const int MaxBufferMs = 50;

    /// <summary>選べるバッファ（ミリ秒）</summary>
    public static IReadOnlyList<int> BufferChoices { get; } = [5, 10, 20, 50];

    /// <summary>選べるテンポの範囲（±%）</summary>
    public static IReadOnlyList<int> TempoRangeChoices { get; } = [6, 10, 16, 50];

    /// <summary>BPM の範囲に指定できる最小値</summary>
    public const int MinBpmLimit = 40;

    /// <summary>BPM の範囲に指定できる最大値</summary>
    public const int MaxBpmLimit = 250;

    /// <summary>BPM の範囲の下限と上限の最小の差（狭すぎると倍・半分にしても入らない曲が増えるため）</summary>
    public const int MinBpmSpan = 20;

    /// <summary>
    /// 設定を正しい範囲に直す（直した結果を返す。元のオブジェクトも書き換える）。
    /// </summary>
    /// <param name="settings">設定（null なら初期値）</param>
    public static Dj1Settings Normalize(Dj1Settings? settings)
    {
        var s = settings ?? new Dj1Settings();
        s.Audio ??= new AudioSettings();
        s.Deck ??= new DeckSettings();
        s.Display ??= new DisplaySettings();
        s.Analysis ??= new AnalysisSettings();
        s.Library ??= new LibrarySettings();
        s.General ??= new GeneralSettings();
        s.Keys ??= new KeySettings();

        s.Audio.BufferMs = Math.Clamp(s.Audio.BufferMs, MinBufferMs, MaxBufferMs);
        if (!Enum.IsDefined(s.Audio.OutputMode))
        {
            s.Audio.OutputMode = default;
        }

        // ヘッドホンを空文字で保存していたら「なし」とみなす
        if (string.IsNullOrWhiteSpace(s.Audio.CueDeviceId))
        {
            s.Audio.CueDeviceId = null;
        }

        if (string.IsNullOrWhiteSpace(s.Audio.MasterDeviceId))
        {
            s.Audio.MasterDeviceId = null;
        }

        if (!Enum.IsDefined(s.Deck.Count))
        {
            s.Deck.Count = DeckCount.Two;
        }

        if (!TempoRangeChoices.Contains(s.Deck.TempoRange))
        {
            s.Deck.TempoRange = 10;
        }

        if (!Enum.IsDefined(s.Display.Layout))
        {
            s.Display.Layout = ScreenLayout.Standard;
        }

        if (!Enum.IsDefined(s.Display.KeyNotation))
        {
            s.Display.KeyNotation = KeyNotation.Name;
        }

        // BPM の範囲は、どちらかが範囲外か、上限と下限の差が狭すぎるときは両方を初期値に戻す
        var a = s.Analysis;
        if (a.BpmMin < MinBpmLimit || a.BpmMax > MaxBpmLimit || a.BpmMax - a.BpmMin < MinBpmSpan)
        {
            a.BpmMin = 70;
            a.BpmMax = 180;
        }

        s.Library.Folders = NormalizeFolders(s.Library.Folders);
        s.Library.P1Folders = NormalizeFolders(s.Library.P1Folders);

        // 知らない系統は安定版にする（手で書き換えた場合に開発者版が届かないように。P1 と同じ）
        if (!Enum.IsDefined(s.General.UpdateChannel))
        {
            s.General.UpdateChannel = MusicSoftware.Core.Update.UpdateChannel.Stable;
        }

        // 同意した版は 0 以上（負の値は「まだ同意していない」）
        s.General.AcceptedNoticeVersion = Math.Max(0, s.General.AcceptedNoticeVersion);

        s.Keys.Bindings = NormalizeBindings(s.Keys.Bindings);

        return s;
    }

    /// <summary>
    /// キー割り当ての保存値を直す（null は空、コマンド ID が空欄の組は除き、値の null は「なし」＝空文字にする）。
    /// キーの書き方が読めるかは読み込む側（P1 の ShortcutBindings.Load）が調べる。
    /// </summary>
    /// <param name="bindings">コマンド ID → キー</param>
    public static Dictionary<string, string> NormalizeBindings(Dictionary<string, string>? bindings)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in bindings ?? [])
        {
            if (!string.IsNullOrWhiteSpace(pair.Key))
            {
                // 設定ファイルを手で書き換えて null にした値は「なし」とみなす
                result[pair.Key] = (string?)pair.Value ?? string.Empty;
            }
        }

        return result;
    }

    /// <summary>
    /// ライブラリのフォルダの一覧を直す（null は空、空欄は除き、前後の空白を取り、同じフォルダは 1 つにする。大文字・小文字は区別しない）。
    /// </summary>
    /// <param name="folders">フォルダの一覧</param>
    public static List<string> NormalizeFolders(IEnumerable<string?>? folders)
    {
        var result = new List<string>();
        foreach (string? folder in folders ?? [])
        {
            string text = folder?.Trim() ?? string.Empty;
            if (text.Length > 0 && !result.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(text);
            }
        }

        return result;
    }
}
