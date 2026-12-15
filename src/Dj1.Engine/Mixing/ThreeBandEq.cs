using MusicSoftware.Audio.Dsp;

namespace Dj1.Engine.Mixing;

/// <summary>
/// チャンネルの 3 バンド EQ（詳細設計書 3.3）。P1 の BiQuadFilter で
/// ローシェルフ 250Hz・ピーキング 1kHz・ハイシェルフ 4kHz を直列にかける。ステレオ（交互に並んだ 2ch）専用。
/// </summary>
public sealed class ThreeBandEq
{
    /// <summary>低域の周波数（Hz）</summary>
    public const double LowHz = 250;

    /// <summary>中域の周波数（Hz）</summary>
    public const double MidHz = 1000;

    /// <summary>高域の周波数（Hz）</summary>
    public const double HighHz = 4000;

    private const double ShelfQ = 0.707;
    private const double MidQ = 0.7;

    private readonly int _sampleRate;
    private readonly BiQuadFilter[] _low = new BiQuadFilter[2];
    private readonly BiQuadFilter[] _mid = new BiQuadFilter[2];
    private readonly BiQuadFilter[] _high = new BiQuadFilter[2];
    private float _lowDb;
    private float _midDb;
    private float _highDb;

    /// <summary>作成する（全バンド 0dB＝素通し）。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public ThreeBandEq(int sampleRate)
    {
        _sampleRate = sampleRate;
        for (int ch = 0; ch < 2; ch++)
        {
            _low[ch] = new BiQuadFilter(BiQuadType.LowShelf, sampleRate, LowHz, ShelfQ);
            _mid[ch] = new BiQuadFilter(BiQuadType.Peaking, sampleRate, MidHz, MidQ);
            _high[ch] = new BiQuadFilter(BiQuadType.HighShelf, sampleRate, HighHz, ShelfQ);
        }
    }

    /// <summary>今かけている低域の dB（カットは EqKillDb）</summary>
    public float AppliedLowDb => _lowDb;

    /// <summary>今かけている中域の dB</summary>
    public float AppliedMidDb => _midDb;

    /// <summary>今かけている高域の dB</summary>
    public float AppliedHighDb => _highDb;

    /// <summary>全バンドが 0dB（素通し）か</summary>
    public bool IsFlat => _lowDb == 0f && _midDb == 0f && _highDb == 0f;

    /// <summary>
    /// 各バンドの増減を決める。-∞ や EqKillDb より下は EqKillDb（カット）、EqMaxDb より上は EqMaxDb にする。
    /// 値が変わったバンドだけ係数を作り直す（内部の状態は残すので音は途切れない）。
    /// </summary>
    /// <param name="lowDb">低域</param>
    /// <param name="midDb">中域</param>
    /// <param name="highDb">高域</param>
    public void Set(float lowDb, float midDb, float highDb)
    {
        lowDb = Limit(lowDb);
        midDb = Limit(midDb);
        highDb = Limit(highDb);
        if (lowDb != _lowDb)
        {
            _lowDb = lowDb;
            Configure(_low, BiQuadType.LowShelf, LowHz, ShelfQ, lowDb);
        }

        if (midDb != _midDb)
        {
            _midDb = midDb;
            Configure(_mid, BiQuadType.Peaking, MidHz, MidQ, midDb);
        }

        if (highDb != _highDb)
        {
            _highDb = highDb;
            Configure(_high, BiQuadType.HighShelf, HighHz, ShelfQ, highDb);
        }
    }

    /// <summary>ステレオのサンプル列にその場でかける。全バンド 0dB なら何もしない。</summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    public void Process(Span<float> samples)
    {
        if (IsFlat)
        {
            return;
        }

        for (int i = 0; i < samples.Length; i++)
        {
            int ch = i & 1;
            samples[i] = _high[ch].Transform(_mid[ch].Transform(_low[ch].Transform(samples[i])));
        }
    }

    /// <summary>内部の状態を消す。</summary>
    public void Reset()
    {
        for (int ch = 0; ch < 2; ch++)
        {
            _low[ch].Reset();
            _mid[ch].Reset();
            _high[ch].Reset();
        }
    }

    private static float Limit(float db) =>
        float.IsNaN(db) ? 0f : Math.Clamp(db, MixerCurves.EqKillDb, MixerCurves.EqMaxDb);

    private void Configure(BiQuadFilter[] filters, BiQuadType type, double hz, double q, float db)
    {
        foreach (var f in filters)
        {
            f.Configure(type, _sampleRate, hz, q, db);
        }
    }
}
