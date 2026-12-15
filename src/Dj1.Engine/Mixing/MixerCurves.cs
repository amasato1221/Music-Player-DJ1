namespace Dj1.Engine.Mixing;

/// <summary>
/// つまみ・フェーダーの位置と、音の大きさ（dB・倍率）の換算（詳細設計書 3.3）。
/// 画面のつまみは 0〜1（中央 0.5）、フィルターは -1〜+1 で扱う。
/// </summary>
public static class MixerCurves
{
    /// <summary>ゲインの最大（dB）</summary>
    public const float GainMaxDb = 12f;

    /// <summary>EQ の最大（dB）</summary>
    public const float EqMaxDb = 6f;

    /// <summary>EQ を下げきったとき（カット）に実際に使う値（dB）。双二次フィルターは -∞ にできないため</summary>
    public const float EqKillDb = -40f;

    /// <summary>
    /// 中央が 0dB のつまみの位置を dB にする。中央より上は直線で最大まで、下は倍率が (位置/0.5)² になり、0 で -∞。
    /// </summary>
    /// <param name="knob">つまみの位置（0〜1。範囲外は端に寄せる）</param>
    /// <param name="maxDb">右に回しきったときの dB</param>
    public static float KnobToDb(float knob, float maxDb)
    {
        float k = Math.Clamp(knob, 0f, 1f);
        if (k >= 0.5f)
        {
            return (k - 0.5f) * 2f * maxDb;
        }

        // 0 のときは log10(0) = -∞ になる
        return 40f * MathF.Log10(k * 2f);
    }

    /// <summary>dB を倍率にする（-∞ は 0）。</summary>
    /// <param name="db">dB</param>
    public static float DbToAmplitude(float db) => float.IsNegativeInfinity(db) ? 0f : MathF.Pow(10f, db / 20f);

    /// <summary>
    /// 音量フェーダー・マスター音量・ヘッドホン音量の位置を倍率にする（2 乗のカーブ。耳で聞いた変化が均等に近い）。
    /// </summary>
    /// <param name="position">位置（0〜1。範囲外は端に寄せる）</param>
    public static float FaderToAmplitude(float position)
    {
        float p = Math.Clamp(position, 0f, 1f);
        return p * p;
    }

    /// <summary>フィルターのつまみで素通しにする中央の幅（この絶対値より小さければ素通し）</summary>
    public const float FilterDeadZone = 0.02f;

    /// <summary>ローパスを回しきったときの周波数（Hz）</summary>
    public const float LowPassMinHz = 60f;

    /// <summary>ハイパスを回しきったときの周波数（Hz）</summary>
    public const float HighPassMaxHz = 8000f;

    /// <summary>
    /// フィルターのつまみ（-1〜+1）から、かけ方を決める。中央付近は素通し、左はローパス、右はハイパス。
    /// 周波数は耳に均等に聞こえるよう指数で動かす。
    /// </summary>
    /// <param name="value">つまみの位置（範囲外は端に寄せる）</param>
    /// <returns>種類（0 = 素通し、-1 = ローパス、+1 = ハイパス）と周波数</returns>
    public static (int Kind, float FrequencyHz) FilterSetting(float value)
    {
        float v = Math.Clamp(value, -1f, 1f);
        if (MathF.Abs(v) < FilterDeadZone)
        {
            return (0, 0f);
        }

        // 素通しの端から回しきりまでを 0〜1 にする
        float amount = (MathF.Abs(v) - FilterDeadZone) / (1f - FilterDeadZone);
        if (v < 0)
        {
            return (-1, 20000f * MathF.Pow(LowPassMinHz / 20000f, amount));
        }

        return (1, 20f * MathF.Pow(HighPassMaxHz / 20f, amount));
    }
}
