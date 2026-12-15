using MusicSoftware.Audio.Effects;

namespace Dj1.Engine.Mixing;

/// <summary>
/// チャンネルのフィルター（つまみ 1 つ。中央で素通し、左でローパス、右でハイパス。詳細設計書 3.3）。
/// 中身は P1 の FilterEffect を使う。ステレオ専用。
/// </summary>
public sealed class ChannelFilter
{
    /// <summary>レゾナンス（少し持ち上げて DJ らしい効き方にする）</summary>
    public const float Resonance = 1.2f;

    private readonly FilterEffect _effect = new();
    private readonly EffectParameter _type;
    private readonly EffectParameter _freq;
    private int _kind;

    /// <summary>作成する（素通し）。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public ChannelFilter(int sampleRate)
    {
        _effect.Prepare(sampleRate, 2);
        _type = _effect.FindParameter("type")!;
        _freq = _effect.FindParameter("freq")!;
        _effect.FindParameter("resonance")!.Value = Resonance;
        _effect.FindParameter("mix")!.Value = 100;
    }

    /// <summary>今のかけ方（0 = 素通し、-1 = ローパス、+1 = ハイパス）</summary>
    public int Kind => _kind;

    /// <summary>今の周波数（素通しのときは 0）</summary>
    public float FrequencyHz { get; private set; }

    /// <summary>
    /// つまみの位置を決める。かけ方が変わったときは、前の種類の残りが混ざらないよう内部の状態を消す。
    /// </summary>
    /// <param name="value">-1〜+1</param>
    public void Set(float value)
    {
        var (kind, hz) = MixerCurves.FilterSetting(float.IsNaN(value) ? 0f : value);
        if (kind != _kind)
        {
            _kind = kind;
            _effect.Reset();
        }

        FrequencyHz = hz;
        if (kind != 0)
        {
            _type.Value = kind < 0 ? 0 : 1;
            _freq.Value = hz;
        }
    }

    /// <summary>ステレオのサンプル列にその場でかける（素通しのときは何もしない）。</summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    public void Process(Span<float> samples)
    {
        if (_kind != 0)
        {
            _effect.Process(samples);
        }
    }
}
