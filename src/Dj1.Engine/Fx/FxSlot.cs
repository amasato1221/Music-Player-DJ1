using MusicSoftware.Audio.Effects;

namespace Dj1.Engine.Fx;

/// <summary>
/// エフェクト 1 つ分の枠（種類とつまみ 1 つ）。かける先ごとに別のエフェクトを持つ（残響などの状態が混ざらないように）。
/// 種類を変えたときは画面のスレッドで新しいエフェクトを作り、配列ごと差し替える（音声スレッドで作らない）。
/// </summary>
public sealed class FxSlot
{
    /// <summary>かける先の数（デッキ 4 台とマスター）</summary>
    public const int TargetCount = 5;

    private volatile IEffect?[] _effects = new IEffect?[TargetCount];
    private volatile FxType _type;
    private volatile float _amount = 0.5f;

    /// <summary>種類（決められた値以外は None）</summary>
    public FxType Type
    {
        get => _type;
        set
        {
            var type = Enum.IsDefined(value) ? value : FxType.None;
            if (type == _type)
            {
                return;
            }

            var effects = new IEffect?[TargetCount];
            for (int i = 0; i < TargetCount; i++)
            {
                var e = FxParameterMap.Create(type);
                e?.Prepare(Mixing.DjEngine.MixFormat.SampleRate, 2);
                effects[i] = e;
            }

            _effects = effects;
            _type = type;
        }
    }

    /// <summary>つまみ（0〜1。NaN は 0）</summary>
    public float Amount
    {
        get => _amount;
        set => _amount = float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
    }

    /// <summary>かける先ごとのエフェクト（確認用）</summary>
    internal IReadOnlyList<IEffect?> Effects => _effects;

    /// <summary>
    /// かける（音声スレッド）。種類が None なら何もしない。
    /// </summary>
    /// <param name="target">かける先の添字（0〜3 = デッキ、4 = マスター）</param>
    /// <param name="samples">ステレオのサンプル</param>
    /// <param name="beatSeconds">拍の長さ（秒）</param>
    internal void Process(int target, Span<float> samples, double beatSeconds)
    {
        var effects = _effects;
        var effect = effects[target];
        if (effect is null)
        {
            return;
        }

        FxParameterMap.Apply(effect, _type, _amount, beatSeconds);
        effect.Process(samples);
    }

    /// <summary>かける先の残響などを消す。</summary>
    /// <param name="target">かける先の添字</param>
    internal void Reset(int target) => _effects[target]?.Reset();
}
