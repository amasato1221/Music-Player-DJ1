using Dj1.Engine.Fx;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Effects;

namespace Dj1.Engine.Mixing;

/// <summary>チャンネルのワンタッチエフェクトの種類（F-36。全チャンネル共通で 1 つ選ぶ）。</summary>
public enum ColorFxType
{
    /// <summary>フィルター（中央で素通し、左でローパス、右でハイパス）</summary>
    Filter,

    /// <summary>エコー（回すほど 3/4 拍のくり返しが濃くなる。左右どちらでも同じ）</summary>
    Echo,

    /// <summary>ノイズ（回すほどホワイトノイズを足す。左はこもった音、右はシャリシャリした音）</summary>
    Noise,
}

/// <summary>
/// チャンネルのフィルターのつまみ 1 つで動かすワンタッチエフェクト（詳細設計書 3.3・3.5）。
/// つまみの中央 ±0.02 はどの種類でも素通し。
/// </summary>
public sealed class ColorFx
{
    /// <summary>エコーのくり返しの間隔（拍）</summary>
    public const double EchoBeats = 0.75;

    /// <summary>エコーを回しきったときの濃さ（%）</summary>
    public const float EchoMaxMix = 70f;

    /// <summary>ノイズを回しきったときの大きさ（振幅）</summary>
    public const float NoiseMaxLevel = 0.2f;

    private readonly ChannelFilter _filter;
    private readonly DelayEffect _echo = new();
    private readonly BiQuadFilter[] _noiseFilter;
    private readonly int _sampleRate;
    private uint _random = 0x9E3779B9;
    private ColorFxType _applied = ColorFxType.Filter;
    private bool _echoActive;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public ColorFx(int sampleRate)
    {
        _sampleRate = sampleRate;
        _filter = new ChannelFilter(sampleRate);
        _echo.Prepare(sampleRate, 2);
        _echo.FindParameter("feedback")!.Value = 55;
        _noiseFilter = [new BiQuadFilter(BiQuadType.LowPass, sampleRate, 1000, 0.707), new BiQuadFilter(BiQuadType.LowPass, sampleRate, 1000, 0.707)];
    }

    /// <summary>フィルター（確認用）</summary>
    internal ChannelFilter FilterUnit => _filter;

    /// <summary>
    /// かける（音声スレッド）。
    /// </summary>
    /// <param name="samples">ステレオのサンプル</param>
    /// <param name="type">種類</param>
    /// <param name="value">つまみ（-1〜+1）</param>
    /// <param name="bpm">マスターのテンポ</param>
    public void Process(Span<float> samples, ColorFxType type, float value, double bpm)
    {
        if (type != _applied)
        {
            // 種類を変えたら前の種類の状態を消す（フィルターは素通しに戻す）
            _applied = type;
            _filter.Set(0);
            _echo.Reset();
            _echoActive = false;
        }

        switch (type)
        {
            case ColorFxType.Echo:
                ProcessEcho(samples, value, bpm);
                break;
            case ColorFxType.Noise:
                ProcessNoise(samples, value);
                break;
            default:
                _filter.Set(value);
                _filter.Process(samples);
                break;
        }
    }

    private void ProcessEcho(Span<float> samples, float value, double bpm)
    {
        var (kind, _) = MixerCurves.FilterSetting(value);
        if (kind == 0)
        {
            _echoActive = false;
            return;
        }

        if (!_echoActive)
        {
            _echo.Reset();
            _echoActive = true;
        }

        float amount = MathF.Abs(Math.Clamp(value, -1f, 1f));
        _echo.FindParameter("time")!.Value = (float)(FxCatalog.BeatSeconds(EchoBeats, bpm) * 1000);
        _echo.FindParameter("mix")!.Value = amount * EchoMaxMix;
        _echo.Process(samples);
    }

    private void ProcessNoise(Span<float> samples, float value)
    {
        var (kind, hz) = MixerCurves.FilterSetting(value);
        if (kind == 0)
        {
            return;
        }

        var type = kind < 0 ? BiQuadType.LowPass : BiQuadType.HighPass;
        // ノイズは回しきっても聞こえるよう、ローパスは 300Hz・ハイパスは 6kHz までにとどめる
        double f = kind < 0 ? Math.Max(hz, 300) : Math.Min(hz, 6000);
        foreach (var filter in _noiseFilter)
        {
            filter.Configure(type, _sampleRate, f, 0.707);
        }

        float level = MathF.Abs(Math.Clamp(value, -1f, 1f)) * NoiseMaxLevel;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] += _noiseFilter[i & 1].Transform(NextNoise() * level);
        }
    }

    /// <summary>-1〜+1 のホワイトノイズ（xorshift。毎回同じ並びになるので確かめやすい）。</summary>
    private float NextNoise()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return (_random / (float)uint.MaxValue * 2f) - 1f;
    }
}
