namespace Dj1.Engine.Fx;

/// <summary>エフェクトの種類（詳細設計書 3.5。中身は P1 の内蔵エフェクト、エコーはディレイの設定違い）。</summary>
public enum FxType
{
    /// <summary>なし</summary>
    None,

    /// <summary>ディレイ（くり返しが少ない）</summary>
    Delay,

    /// <summary>エコー（くり返しが多く長く残る。ディレイの設定違い）</summary>
    Echo,

    /// <summary>リバーブ</summary>
    Reverb,

    /// <summary>フランジャー</summary>
    Flanger,

    /// <summary>フェイザー</summary>
    Phaser,

    /// <summary>フィルター（ローパス。つまみで周波数を下げる）</summary>
    Filter,
}

/// <summary>エフェクトをかける先（複数を足して使う）。</summary>
[Flags]
public enum FxTarget
{
    /// <summary>どこにもかけない</summary>
    None = 0,

    /// <summary>デッキ 1（チャンネル 1）</summary>
    Deck1 = 1,

    /// <summary>デッキ 2</summary>
    Deck2 = 2,

    /// <summary>デッキ 3</summary>
    Deck3 = 4,

    /// <summary>デッキ 4</summary>
    Deck4 = 8,

    /// <summary>マスター</summary>
    Master = 16,
}

/// <summary>種類・かける先・拍の長さの名前と換算。</summary>
public static class FxCatalog
{
    /// <summary>選べる種類（画面の一覧の順）</summary>
    public static IReadOnlyList<FxType> Types { get; } =
        [FxType.None, FxType.Delay, FxType.Echo, FxType.Reverb, FxType.Flanger, FxType.Phaser, FxType.Filter];

    /// <summary>拍の長さの選択肢（拍）</summary>
    public static IReadOnlyList<double> Beats { get; } = [0.25, 0.5, 0.75, 1, 2, 4];

    /// <summary>拍の長さの既定（1 拍）の添字</summary>
    public const int DefaultBeatIndex = 3;

    /// <summary>テンポの既定（マスターのデッキの BPM が届くまで）</summary>
    public const double DefaultBpm = 120;

    /// <summary>テンポの下限・上限（これより外は端に寄せる）</summary>
    public const double MinBpm = 40;

    /// <summary>テンポの上限</summary>
    public const double MaxBpm = 300;

    /// <summary>種類の表示名。</summary>
    /// <param name="type">種類</param>
    public static string Name(FxType type) => type switch
    {
        FxType.Delay => "ディレイ",
        FxType.Echo => "エコー",
        FxType.Reverb => "リバーブ",
        FxType.Flanger => "フランジャー",
        FxType.Phaser => "フェイザー",
        FxType.Filter => "フィルター",
        _ => "なし",
    };

    /// <summary>拍の長さの表示（例「1/4」「3/4」「1」「2」）。</summary>
    /// <param name="beats">拍</param>
    public static string BeatText(double beats) => beats switch
    {
        0.25 => "1/4",
        0.5 => "1/2",
        0.75 => "3/4",
        _ => beats.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// 拍の長さを秒にする。
    /// </summary>
    /// <param name="beats">拍</param>
    /// <param name="bpm">テンポ（40〜300 に寄せる。NaN は 120）</param>
    public static double BeatSeconds(double beats, double bpm) => beats * 60.0 / ClampBpm(bpm);

    /// <summary>テンポを範囲に寄せる（NaN は既定）。</summary>
    /// <param name="bpm">テンポ</param>
    public static double ClampBpm(double bpm) => double.IsNaN(bpm) ? DefaultBpm : Math.Clamp(bpm, MinBpm, MaxBpm);

    /// <summary>チャンネルの添字（0〜3）のかける先。</summary>
    /// <param name="channelIndex">添字</param>
    public static FxTarget ForChannel(int channelIndex) => (FxTarget)(1 << channelIndex);
}
