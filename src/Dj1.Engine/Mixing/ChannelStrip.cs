using NAudio.Wave;

namespace Dj1.Engine.Mixing;

/// <summary>
/// ミキサーのチャンネル 1 本（詳細設計書 3.3）。処理の順は ゲイン → 3 バンド EQ → フィルター（ワンタッチエフェクト）→ FX1・FX2 → 音量フェーダー → クロスフェーダー。
/// 試聴（ヘッドホン）にはフェーダーの手前の音を送る。
/// つまみの値は画面のスレッドから書き、音声スレッドが次の処理の頭で読む（float・bool・列挙の読み書きは途中の値にならない）。
/// </summary>
public sealed class ChannelStrip
{
    private readonly ThreeBandEq _eq;
    private readonly ColorFx _color;
    private volatile ISampleProvider? _source;
    private volatile float _gainKnob = 0.5f;
    private volatile float _lowKnob = 0.5f;
    private volatile float _midKnob = 0.5f;
    private volatile float _highKnob = 0.5f;
    private volatile float _filterValue;
    private volatile float _volume = 1f;
    private volatile bool _cueOn;
    private volatile CrossfaderSide _side = CrossfaderSide.Thru;
    private float _appliedGain = 1f;
    private float _appliedPost = -1f;

    /// <summary>作成する。</summary>
    /// <param name="number">チャンネル番号（1〜4。デッキ番号と同じ）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    public ChannelStrip(int number, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 4);
        Number = number;
        _eq = new ThreeBandEq(sampleRate);
        _color = new ColorFx(sampleRate);
    }

    /// <summary>チャンネル番号（1〜4）</summary>
    public int Number { get; }

    /// <summary>
    /// 入ってくる音（デッキ。48kHz・ステレオ・浮動小数）。null なら無音。
    /// </summary>
    public ISampleProvider? Source
    {
        get => _source;
        set
        {
            if (value is not null && (value.WaveFormat.Channels != 2 || value.WaveFormat.SampleRate != DjEngine.MixFormat.SampleRate))
            {
                throw new ArgumentException("48kHz・ステレオの音をつないでください。", nameof(value));
            }

            _source = value;
        }
    }

    /// <summary>ゲインのつまみ（0〜1、中央 0.5 = 0dB、右端 +12dB、左端 -∞）</summary>
    public float GainKnob
    {
        get => _gainKnob;
        set => _gainKnob = Knob(value);
    }

    /// <summary>EQ 低域のつまみ（0〜1、中央 0dB、右端 +6dB、左端 カット）</summary>
    public float LowKnob
    {
        get => _lowKnob;
        set => _lowKnob = Knob(value);
    }

    /// <summary>EQ 中域のつまみ</summary>
    public float MidKnob
    {
        get => _midKnob;
        set => _midKnob = Knob(value);
    }

    /// <summary>EQ 高域のつまみ</summary>
    public float HighKnob
    {
        get => _highKnob;
        set => _highKnob = Knob(value);
    }

    /// <summary>フィルター（ワンタッチエフェクト）のつまみ（-1〜+1、中央で素通し。フィルターなら左でローパス、右でハイパス。NaN は中央）</summary>
    public float Filter
    {
        get => _filterValue;
        set => _filterValue = float.IsNaN(value) ? 0f : Math.Clamp(value, -1f, 1f);
    }

    /// <summary>音量フェーダー（0〜1。NaN は 0）</summary>
    public float Volume
    {
        get => _volume;
        set => _volume = float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
    }

    /// <summary>試聴（ヘッドホンへ送る）</summary>
    public bool CueOn
    {
        get => _cueOn;
        set => _cueOn = value;
    }

    /// <summary>クロスフェーダーの割り当て（決められた値以外は Thru）</summary>
    public CrossfaderSide Side
    {
        get => _side;
        set => _side = Enum.IsDefined(value) ? value : CrossfaderSide.Thru;
    }

    /// <summary>フェーダー手前の音の大きさ（メーター用、前に読んでからの最大の振幅）</summary>
    public PeakHolder Meter { get; } = new();

    /// <summary>EQ（確認用）</summary>
    internal ThreeBandEq Eq => _eq;

    /// <summary>フィルター（確認用）</summary>
    internal ChannelFilter FilterUnit => _color.FilterUnit;

    /// <summary>
    /// 音を読み、フェーダー手前の処理（ゲイン・EQ・ワンタッチエフェクト）をかける（音声スレッド）。メーターは FX の後で <see cref="Measure"/> が測る。
    /// </summary>
    /// <param name="buffer">書き込む先（足りない分は 0 で埋める）</param>
    /// <param name="color">ワンタッチエフェクトの種類</param>
    /// <param name="bpm">マスターのテンポ</param>
    /// <returns>音がつながっていれば true（false のとき buffer は 0）</returns>
    internal bool ReadPreFader(Span<float> buffer, ColorFxType color = ColorFxType.Filter, double bpm = Fx.FxCatalog.DefaultBpm)
    {
        var source = _source;
        if (source is null)
        {
            buffer.Clear();
            _eq.Reset();
            _appliedGain = MixerCurves.DbToAmplitude(MixerCurves.KnobToDb(_gainKnob, MixerCurves.GainMaxDb));
            return false;
        }

        int read = source.Read(buffer);
        buffer[Math.Max(read, 0)..].Clear();

        float gain = MixerCurves.DbToAmplitude(MixerCurves.KnobToDb(_gainKnob, MixerCurves.GainMaxDb));
        Ramp(buffer, _appliedGain, gain);
        _appliedGain = gain;

        _eq.Set(
            MixerCurves.KnobToDb(_lowKnob, MixerCurves.EqMaxDb),
            MixerCurves.KnobToDb(_midKnob, MixerCurves.EqMaxDb),
            MixerCurves.KnobToDb(_highKnob, MixerCurves.EqMaxDb));
        _eq.Process(buffer);
        _color.Process(buffer, color, _filterValue, bpm);
        return true;
    }

    /// <summary>フェーダー手前の音の大きさをメーターに出す（音声スレッド）。</summary>
    /// <param name="preFader">ReadPreFader と FX の後の音</param>
    internal void Measure(ReadOnlySpan<float> preFader) => Meter.Offer(Peak(preFader));

    /// <summary>
    /// フェーダー手前の音に、音量フェーダーとクロスフェーダーの倍率を掛けて足し込む（音声スレッド）。
    /// 倍率が変わったときは、その回の長さで少しずつ変える（ジッという音を防ぐ）。
    /// </summary>
    /// <param name="preFader">ReadPreFader の結果</param>
    /// <param name="crossfader">クロスフェーダー</param>
    /// <param name="mix">足し込む先</param>
    internal void AddPostFader(ReadOnlySpan<float> preFader, Crossfader crossfader, Span<float> mix)
    {
        float target = MixerCurves.FaderToAmplitude(_volume) * crossfader.GainFor(_side);
        float start = _appliedPost < 0f ? target : _appliedPost;
        _appliedPost = target;
        int frames = preFader.Length / 2;
        if (start == target)
        {
            if (target == 0f)
            {
                return;
            }

            for (int i = 0; i < preFader.Length; i++)
            {
                mix[i] += preFader[i] * target;
            }

            return;
        }

        for (int f = 0; f < frames; f++)
        {
            float g = start + (target - start) * (f + 1) / frames;
            mix[2 * f] += preFader[2 * f] * g;
            mix[(2 * f) + 1] += preFader[(2 * f) + 1] * g;
        }
    }

    /// <summary>ステレオのサンプル列に、start から target へ少しずつ変わる倍率を掛ける。</summary>
    internal static void Ramp(Span<float> buffer, float start, float target)
    {
        int frames = buffer.Length / 2;
        if (start == target)
        {
            if (target != 1f)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] *= target;
                }
            }

            return;
        }

        for (int f = 0; f < frames; f++)
        {
            float g = start + (target - start) * (f + 1) / frames;
            buffer[2 * f] *= g;
            buffer[(2 * f) + 1] *= g;
        }
    }

    /// <summary>サンプル列の最大の振幅。</summary>
    internal static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0f;
        foreach (float v in samples)
        {
            peak = MathF.Max(peak, MathF.Abs(v));
        }

        return peak;
    }

    private static float Knob(float value) => float.IsNaN(value) ? 0.5f : Math.Clamp(value, 0f, 1f);
}
