using MusicSoftware.Audio.Effects;

namespace Dj1.Engine.Fx;

/// <summary>
/// エフェクト 1 つ分の「つまみ 1 つ（量 0〜1）と拍の長さ」を、P1 の内蔵エフェクトのパラメーターに換算する（詳細設計書 3.5）。
/// 濃さ（Dry/Wet）は FxUnit がまとめて掛けるので、ここでは各エフェクトのミックスを 100%（フランジャー・フェイザーは 50%）にする。
/// </summary>
public static class FxParameterMap
{
    /// <summary>フランジャー・フェイザーのゆれ 1 周が拍の長さの何倍か</summary>
    public const double ModulationBeatsPerUnit = 4;

    /// <summary>
    /// 種類に合う P1 のエフェクトを作る（None は null）。
    /// </summary>
    /// <param name="type">種類</param>
    public static IEffect? Create(FxType type) => type switch
    {
        FxType.Delay or FxType.Echo => new DelayEffect(),
        FxType.Reverb => new ReverbEffect(),
        FxType.Flanger => new FlangerEffect(),
        FxType.Phaser => new PhaserEffect(),
        FxType.Filter => new FilterEffect(),
        _ => null,
    };

    /// <summary>
    /// パラメーターを決める。
    /// </summary>
    /// <param name="effect">Create で作ったエフェクト</param>
    /// <param name="type">種類</param>
    /// <param name="amount">量（0〜1）</param>
    /// <param name="beatSeconds">拍の長さ（秒）</param>
    public static void Apply(IEffect effect, FxType type, double amount, double beatSeconds)
    {
        float a = (float)Math.Clamp(double.IsNaN(amount) ? 0 : amount, 0, 1);
        switch (type)
        {
            case FxType.Delay:
                Set(effect, "time", (float)(beatSeconds * 1000));
                Set(effect, "feedback", 10 + (50 * a));
                Set(effect, "mix", 100);
                break;
            case FxType.Echo:
                Set(effect, "time", (float)(beatSeconds * 1000));
                Set(effect, "feedback", 45 + (45 * a));
                Set(effect, "mix", 100);
                break;
            case FxType.Reverb:
                Set(effect, "size", 30 + (70 * a));
                Set(effect, "decay", 0.5f + (5.5f * a));
                Set(effect, "mix", 100);
                break;
            case FxType.Flanger:
            case FxType.Phaser:
                Set(effect, "rate", (float)(1 / (beatSeconds * ModulationBeatsPerUnit)));
                Set(effect, "feedback", 20 + (70 * a));
                Set(effect, "mix", 50);
                break;
            case FxType.Filter:
                Set(effect, "type", 0);
                // 量 0 で 20kHz（素通しに近い）、1 で 200Hz
                Set(effect, "freq", 20000f * MathF.Pow(200f / 20000f, a));
                Set(effect, "resonance", 3f);
                Set(effect, "mix", 100);
                break;
        }
    }

    /// <summary>値を入れる（範囲外はエフェクト側で端に寄せる）。</summary>
    private static void Set(IEffect effect, string key, float value) =>
        effect.Parameters.First(p => p.Key == key).Value = value;
}
