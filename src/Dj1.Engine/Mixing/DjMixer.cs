using NAudio.Wave;

namespace Dj1.Engine.Mixing;

/// <summary>
/// ミキサー（詳細設計書 3.3・3.4）。4 本のチャンネル → クロスフェーダー → マスター音量 → リミッター → マスター、
/// と、試聴ボタンがオンのチャンネル（フェーダー手前）とマスターを混ぜた試聴（ヘッドホン）を、1 回の読み出しで同時に作る。
/// マスター出力が <see cref="MasterOutput"/> を読むたびに動き、試聴は <see cref="CueOutput"/> から取り出す。
/// </summary>
public sealed class DjMixer
{
    /// <summary>チャンネルの数</summary>
    public const int ChannelCount = 4;

    /// <summary>試聴のバッファの長さ（ミリ秒）</summary>
    public const int CueCapacityMs = 500;

    /// <summary>試聴の遅れの既定（ミリ秒）</summary>
    public const int DefaultCueLatencyMs = 60;

    private readonly PeakLimiter _limiter;
    private readonly CueRingBuffer _cueRing;
    private volatile float _masterVolume = 1f;
    private volatile float _cueMix;
    private volatile float _headphoneVolume = 0.8f;
    private float _appliedMaster = -1f;
    private float[] _master = [];
    private float[] _cue = [];
    private float[] _channel = [];

    /// <summary>作成する。</summary>
    public DjMixer()
    {
        int rate = DjEngine.MixFormat.SampleRate;
        Channels = Enumerable.Range(1, ChannelCount).Select(n => new ChannelStrip(n, rate)).ToArray();
        _limiter = new PeakLimiter(rate);
        _cueRing = new CueRingBuffer(rate * CueCapacityMs / 1000, rate * DefaultCueLatencyMs / 1000);
        MasterOutput = new MasterProvider(this);
    }

    /// <summary>チャンネル 1〜4（添字 0〜3）</summary>
    public IReadOnlyList<ChannelStrip> Channels { get; }

    /// <summary>クロスフェーダー</summary>
    public Crossfader Crossfader { get; } = new();

    /// <summary>マスター音量（0〜1、2 乗のカーブ。NaN は 0）</summary>
    public float MasterVolume
    {
        get => _masterVolume;
        set => _masterVolume = Clamp01(value);
    }

    /// <summary>試聴とマスターの混ぜ具合（0 = 試聴だけ、1 = マスターだけ。NaN は 0）</summary>
    public float CueMix
    {
        get => _cueMix;
        set => _cueMix = Clamp01(value);
    }

    /// <summary>ヘッドホン音量（0〜1、2 乗のカーブ。NaN は 0）</summary>
    public float HeadphoneVolume
    {
        get => _headphoneVolume;
        set => _headphoneVolume = Clamp01(value);
    }

    /// <summary>マスターのメーター（左、リミッターの後、前に読んでからの最大の振幅）</summary>
    public PeakHolder MasterMeterLeft { get; } = new();

    /// <summary>マスターのメーター（右）</summary>
    public PeakHolder MasterMeterRight { get; } = new();

    /// <summary>リミッターが下げた量（1 - 倍率）</summary>
    public PeakHolder LimiterReduction => _limiter.Reduction;

    /// <summary>マスターの音（マスター出力の装置が読む）</summary>
    public ISampleProvider MasterOutput { get; }

    /// <summary>試聴の音（ヘッドホン出力の装置が読む）</summary>
    public ISampleProvider CueOutput => _cueRing;

    /// <summary>試聴の遅れの上限（ミリ秒、1〜CueCapacityMs）。出力のバッファに合わせて変える</summary>
    public int CueLatencyMs
    {
        get => _cueRing.MaxLatencyFrames * 1000 / DjEngine.MixFormat.SampleRate;
        set => _cueRing.MaxLatencyFrames = Math.Clamp(value, 1, CueCapacityMs) * DjEngine.MixFormat.SampleRate / 1000;
    }

    /// <summary>試聴のバッファ（確認用）</summary>
    internal CueRingBuffer CueRing => _cueRing;

    /// <summary>
    /// マスターと試聴を作る（音声スレッド。マスター出力の読み出しから呼ばれる）。
    /// </summary>
    /// <param name="master">マスターを書く先</param>
    internal void Render(Span<float> master)
    {
        int length = master.Length & ~1;
        EnsureBuffers(length);
        var mix = _master.AsSpan(0, length);
        var cue = _cue.AsSpan(0, length);
        var channel = _channel.AsSpan(0, length);
        mix.Clear();
        cue.Clear();
        bool anyCue = false;

        foreach (var strip in Channels)
        {
            if (!strip.ReadPreFader(channel))
            {
                continue;
            }

            if (strip.CueOn)
            {
                anyCue = true;
                for (int i = 0; i < length; i++)
                {
                    cue[i] += channel[i];
                }
            }

            strip.AddPostFader(channel, Crossfader, mix);
        }

        float masterGain = MixerCurves.FaderToAmplitude(_masterVolume);
        ChannelStrip.Ramp(mix, _appliedMaster < 0f ? masterGain : _appliedMaster, masterGain);
        _appliedMaster = masterGain;
        _limiter.Process(mix);
        MeasureMaster(mix);

        MixCue(cue, mix, anyCue);
        _cueRing.Write(cue);

        mix.CopyTo(master);
        master[length..].Clear();
    }

    /// <summary>試聴 = 試聴の和 ×（1 - 混ぜ具合）＋ マスター × 混ぜ具合、にヘッドホン音量を掛ける。</summary>
    private void MixCue(Span<float> cue, ReadOnlySpan<float> master, bool anyCue)
    {
        float mix = _cueMix;
        float phones = MixerCurves.FaderToAmplitude(_headphoneVolume);
        float cueGain = anyCue ? (1f - mix) * phones : 0f;
        float masterGain = mix * phones;
        for (int i = 0; i < cue.Length; i++)
        {
            cue[i] = Math.Clamp((cue[i] * cueGain) + (master[i] * masterGain), -1f, 1f);
        }
    }

    private void MeasureMaster(ReadOnlySpan<float> mix)
    {
        float left = 0f;
        float right = 0f;
        for (int i = 0; i + 1 < mix.Length; i += 2)
        {
            left = MathF.Max(left, MathF.Abs(mix[i]));
            right = MathF.Max(right, MathF.Abs(mix[i + 1]));
        }

        MasterMeterLeft.Offer(left);
        MasterMeterRight.Offer(right);
    }

    private void EnsureBuffers(int length)
    {
        if (_master.Length < length)
        {
            _master = new float[length];
            _cue = new float[length];
            _channel = new float[length];
        }
    }

    private static float Clamp01(float value) => float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);

    /// <summary>マスター出力の装置が読む口。</summary>
    private sealed class MasterProvider(DjMixer mixer) : ISampleProvider
    {
        public WaveFormat WaveFormat => DjEngine.MixFormat;

        public int Read(Span<float> buffer)
        {
            mixer.Render(buffer);
            return buffer.Length;
        }
    }
}
