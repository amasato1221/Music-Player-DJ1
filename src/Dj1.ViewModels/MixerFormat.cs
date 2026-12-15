using System.Globalization;
using Dj1.Engine.Mixing;
using MusicSoftware.Audio.Dsp;

namespace Dj1.ViewModels;

/// <summary>ミキサーの数値の表示とメーターの換算。</summary>
public static class MixerFormat
{
    /// <summary>メーターが 1 回の更新で下がる量（0〜1 の割合。60 回/秒で約 1 秒で 0 になる）</summary>
    public const double MeterFall = 1.0 / 60.0;

    /// <summary>dB の表示（例「+3.0 dB」「-∞ dB」「0.0 dB」）。</summary>
    /// <param name="db">dB</param>
    public static string Db(float db)
    {
        if (float.IsNegativeInfinity(db))
        {
            return "-∞ dB";
        }

        // -0.0 を 0.0 と出す
        float rounded = MathF.Round(db, 1);
        string sign = rounded > 0 ? "+" : string.Empty;
        return sign + (rounded == 0 ? 0f : rounded).ToString("0.0", CultureInfo.InvariantCulture) + " dB";
    }

    /// <summary>EQ の表示（下げきったときは「カット」）。</summary>
    /// <param name="knob">つまみの位置（0〜1）</param>
    public static string Eq(double knob)
    {
        float db = MixerCurves.KnobToDb((float)knob, MixerCurves.EqMaxDb);
        return db <= MixerCurves.EqKillDb ? "カット" : Db(db);
    }

    /// <summary>フィルターの表示（例「素通し」「ローパス 1.2kHz」「ハイパス 300Hz」）。</summary>
    /// <param name="value">つまみの位置（-1〜+1）</param>
    public static string Filter(double value)
    {
        var (kind, hz) = MixerCurves.FilterSetting((float)value);
        if (kind == 0)
        {
            return "素通し";
        }

        string name = kind < 0 ? "ローパス" : "ハイパス";
        return $"{name} {Hz(hz)}";
    }

    /// <summary>ワンタッチエフェクトの名前。</summary>
    /// <param name="type">種類</param>
    public static string ColorName(ColorFxType type) => type switch
    {
        ColorFxType.Echo => "エコー",
        ColorFxType.Noise => "ノイズ",
        _ => "フィルター",
    };

    /// <summary>ワンタッチエフェクトのつまみの表示（フィルターは周波数、エコー・ノイズは「エコー 40%」の形）。</summary>
    /// <param name="type">種類</param>
    /// <param name="value">つまみの位置（-1〜+1）</param>
    public static string Color(ColorFxType type, double value)
    {
        if (type == ColorFxType.Filter)
        {
            return Filter(value);
        }

        var (kind, _) = MixerCurves.FilterSetting((float)value);
        if (kind == 0)
        {
            return "素通し";
        }

        int percent = (int)Math.Round(Math.Min(Math.Abs(value), 1) * 100);
        return $"{ColorName(type)} {percent}%";
    }

    /// <summary>周波数の表示（1000Hz 以上は kHz）。</summary>
    /// <param name="hz">Hz</param>
    public static string Hz(float hz) =>
        hz >= 1000f
            ? (hz / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + "kHz"
            : MathF.Round(hz).ToString("0", CultureInfo.InvariantCulture) + "Hz";

    /// <summary>
    /// メーターの次の値。新しい最大の振幅を割合にし、前の値より小さいときはゆっくり下げる。
    /// </summary>
    /// <param name="previous">前の値（0〜1）</param>
    /// <param name="peak">前に読んでからの最大の振幅</param>
    public static double NextMeter(double previous, float peak)
    {
        double now = LevelMeter.ToRatio(LevelMeter.ToDb(peak));
        return now >= previous ? now : Math.Max(now, previous - MeterFall);
    }
}
