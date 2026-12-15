namespace Dj1.Engine.Mixing;

/// <summary>
/// マスターの音割れ防止（詳細設計書 3.4）。上限（-0.3dBFS）を超えそうな瞬間にすぐ下げ（先読みなし・即時）、
/// その後はゆっくり（約 150ms）戻す。出力が上限を超えることはない。ステレオは両方に同じ倍率を掛ける。
/// </summary>
public sealed class PeakLimiter
{
    /// <summary>上限（dBFS）</summary>
    public const float CeilingDb = -0.3f;

    /// <summary>戻る速さ（ミリ秒）</summary>
    public const float ReleaseMs = 150f;

    /// <summary>上限（倍率）</summary>
    public static readonly float Ceiling = MathF.Pow(10f, CeilingDb / 20f);

    private readonly float _releaseCoef;
    private float _gain = 1f;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    public PeakLimiter(int sampleRate)
    {
        _releaseCoef = MathF.Exp(-1f / (ReleaseMs * 0.001f * sampleRate));
    }

    /// <summary>今掛けている倍率（1 = 下げていない）</summary>
    public float CurrentGain => _gain;

    /// <summary>前に読んでから一番下げた量（1 - 倍率。0 = 下げていない）。画面の「リミッター動作中」表示用</summary>
    public PeakHolder Reduction { get; } = new();

    /// <summary>ステレオのサンプル列にその場でかける。</summary>
    /// <param name="samples">L・R が交互に並んだサンプル</param>
    public void Process(Span<float> samples)
    {
        float minGain = 1f;
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            float peak = MathF.Max(MathF.Abs(samples[i]), MathF.Abs(samples[i + 1]));
            float needed = peak > Ceiling ? Ceiling / peak : 1f;
            // 下げるのはすぐ、戻すのはゆっくり
            _gain = needed < _gain ? needed : needed - (needed - _gain) * _releaseCoef;
            samples[i] *= _gain;
            samples[i + 1] *= _gain;
            minGain = MathF.Min(minGain, _gain);
        }

        // 下げた量を振幅の形（1 - 倍率）で残す
        Reduction.Offer(1f - minGain);
    }

    /// <summary>倍率を 1 に戻す。</summary>
    public void Reset() => _gain = 1f;
}
