namespace Dj1.Engine.Mixing;

/// <summary>クロスフェーダーのどちら側に割り当てるか。</summary>
public enum CrossfaderSide
{
    /// <summary>割り当てなし（クロスフェーダーの影響を受けない）</summary>
    Thru,

    /// <summary>左（A）</summary>
    A,

    /// <summary>右（B）</summary>
    B,
}

/// <summary>クロスフェーダーのカーブ。</summary>
public enum CrossfaderCurve
{
    /// <summary>なめらか（音の大きさが一定に感じる。中央で両方 -3dB）</summary>
    Smooth,

    /// <summary>標準（中央で両方そのまま、端へ寄せると反対側が直線で下がる）</summary>
    Standard,

    /// <summary>急（スクラッチ向け。端のごく近くで一気に切れる）</summary>
    Sharp,
}

/// <summary>
/// クロスフェーダー（詳細設計書 3.3）。位置は -1（A だけ）〜+1（B だけ）。
/// </summary>
public sealed class Crossfader
{
    /// <summary>急なカーブで切れ始めるまでの幅（端からこの幅の間で 1→0）</summary>
    public const float SharpWidth = 0.1f;

    private volatile float _position;
    private volatile CrossfaderCurve _curve = CrossfaderCurve.Standard;

    /// <summary>位置（-1〜+1。範囲外は端に、NaN は中央にする）</summary>
    public float Position
    {
        get => _position;
        set => _position = float.IsNaN(value) ? 0f : Math.Clamp(value, -1f, 1f);
    }

    /// <summary>カーブ（決められた値以外は標準にする）</summary>
    public CrossfaderCurve Curve
    {
        get => _curve;
        set => _curve = Enum.IsDefined(value) ? value : CrossfaderCurve.Standard;
    }

    /// <summary>今の位置とカーブで、指定した側に掛ける倍率。</summary>
    /// <param name="side">割り当て</param>
    public float GainFor(CrossfaderSide side) => Gain(side, Position, Curve);

    /// <summary>
    /// 位置とカーブから倍率を求める。
    /// </summary>
    /// <param name="side">割り当て（Thru は常に 1）</param>
    /// <param name="position">位置（-1〜+1）</param>
    /// <param name="curve">カーブ</param>
    public static float Gain(CrossfaderSide side, float position, CrossfaderCurve curve)
    {
        if (side == CrossfaderSide.Thru)
        {
            return 1f;
        }

        float p = Math.Clamp(position, -1f, 1f);
        // 反対側へ寄せた量（0 = 自分の側の端、2 = 反対側の端）
        float away = side == CrossfaderSide.A ? p + 1f : 1f - p;
        switch (curve)
        {
            case CrossfaderCurve.Smooth:
                // 0〜2 を 0〜π/2 にした cos（等パワー）
                return MathF.Cos(away / 2f * MathF.PI / 2f);
            case CrossfaderCurve.Sharp:
                return Math.Clamp((2f - away) / SharpWidth, 0f, 1f);
            default:
                return Math.Clamp(2f - away, 0f, 1f);
        }
    }
}
