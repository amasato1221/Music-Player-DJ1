using Dj1.Core.Settings;
using MusicSoftware.Core.ViewModels;

namespace Dj1.ViewModels.Analysis;

/// <summary>BPM の範囲の選択肢。</summary>
/// <param name="Min">下限</param>
/// <param name="Max">上限</param>
/// <param name="Name">表示名</param>
public sealed record BpmRangeChoice(int Min, int Max, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>キーの表記の選択肢。</summary>
/// <param name="Value">値</param>
/// <param name="Name">表示名</param>
public sealed record KeyNotationChoice(KeyNotation Value, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// 設定画面の「解析」のページ（BPM の範囲・演奏中も解析する・キーの表記。詳細設計書 9章）。
/// </summary>
public sealed class AnalysisSettingsViewModel : ObservableObject
{
    /// <summary>決まった BPM の範囲（曲の種類に合わせて選ぶ。倍・半分でこの範囲に入れる）</summary>
    public static IReadOnlyList<BpmRangeChoice> Presets { get; } =
    [
        new(70, 180, "70〜180（標準）"),
        new(58, 115, "58〜115（遅い曲）"),
        new(78, 155, "78〜155"),
        new(88, 175, "88〜175"),
        new(98, 195, "98〜195（速い曲）"),
    ];

    /// <summary>キーの表記の選択肢</summary>
    public static IReadOnlyList<KeyNotationChoice> NotationChoices { get; } =
    [
        new(KeyNotation.Name, "音名（Am）"),
        new(KeyNotation.Circle, "五度圏の番号（8短）"),
    ];

    private BpmRangeChoice _selectedRange;
    private bool _whilePlaying;
    private KeyNotationChoice _selectedNotation;

    /// <summary>作成する。</summary>
    /// <param name="current">今の解析の設定</param>
    /// <param name="notation">今のキーの表記</param>
    public AnalysisSettingsViewModel(AnalysisSettings current, KeyNotation notation)
    {
        ArgumentNullException.ThrowIfNull(current);
        BpmRangeChoice? preset = Presets.FirstOrDefault(p => p.Min == current.BpmMin && p.Max == current.BpmMax);

        // 設定ファイルを手で書き換えた範囲は、選択肢に足してそのまま選べるようにする
        RangeChoices = preset is null ? [.. Presets, new(current.BpmMin, current.BpmMax, $"{current.BpmMin}〜{current.BpmMax}")] : Presets;
        _selectedRange = preset ?? RangeChoices[^1];
        _whilePlaying = current.WhilePlaying;
        _selectedNotation = NotationChoices.FirstOrDefault(c => c.Value == notation) ?? NotationChoices[0];
    }

    /// <summary>BPM の範囲の選択肢</summary>
    public IReadOnlyList<BpmRangeChoice> RangeChoices { get; }

    /// <summary>選んだ BPM の範囲</summary>
    public BpmRangeChoice SelectedRange
    {
        get => _selectedRange;
        set => SetProperty(ref _selectedRange, value ?? RangeChoices[0]);
    }

    /// <summary>演奏中も解析する</summary>
    public bool WhilePlaying
    {
        get => _whilePlaying;
        set => SetProperty(ref _whilePlaying, value);
    }

    /// <summary>選んだキーの表記</summary>
    public KeyNotationChoice SelectedNotation
    {
        get => _selectedNotation;
        set => SetProperty(ref _selectedNotation, value ?? NotationChoices[0]);
    }

    /// <summary>画面の値から解析の設定を作る。</summary>
    public AnalysisSettings BuildResult() => new()
    {
        BpmMin = SelectedRange.Min,
        BpmMax = SelectedRange.Max,
        WhilePlaying = WhilePlaying,
    };
}
