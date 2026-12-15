namespace Dj1.Engine.Fx;

/// <summary>
/// エフェクトの系統 1 つ（FX1・FX2。詳細設計書 3.5）。3 つの枠を直列にかけ、濃さ（Dry/Wet）で元の音と混ぜる。
/// 拍の長さはマスターのテンポから秒に直してディレイの時間やゆれの速さに使う。かける先はデッキ 1〜4・マスター（複数可）。
/// </summary>
public sealed class FxUnit
{
    /// <summary>枠の数</summary>
    public const int SlotCount = 3;

    private readonly float[][] _wet = new float[FxSlot.TargetCount][];
    private readonly bool[] _wasActive = new bool[FxSlot.TargetCount];
    private volatile bool _on;
    private volatile float _dryWet = 0.5f;
    private volatile int _beatIndex = FxCatalog.DefaultBeatIndex;
    private volatile FxTarget _targets;

    /// <summary>作成する（枠はすべて「なし」、オフ、かける先なし）。</summary>
    /// <param name="number">系統の番号（1 か 2）</param>
    public FxUnit(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 2);
        Number = number;
        Slots = [new FxSlot(), new FxSlot(), new FxSlot()];
        for (int i = 0; i < _wet.Length; i++)
        {
            _wet[i] = [];
        }
    }

    /// <summary>系統の番号（1 か 2）</summary>
    public int Number { get; }

    /// <summary>3 つの枠（この順に直列にかける）</summary>
    public IReadOnlyList<FxSlot> Slots { get; }

    /// <summary>オンか</summary>
    public bool On
    {
        get => _on;
        set => _on = value;
    }

    /// <summary>濃さ（0 = 元の音だけ、1 = エフェクトの音だけ。NaN は 0）</summary>
    public float DryWet
    {
        get => _dryWet;
        set => _dryWet = float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
    }

    /// <summary>拍の長さの添字（FxCatalog.Beats の位置。範囲外は端に寄せる）</summary>
    public int BeatIndex
    {
        get => _beatIndex;
        set => _beatIndex = Math.Clamp(value, 0, FxCatalog.Beats.Count - 1);
    }

    /// <summary>拍の長さ（拍）</summary>
    public double Beats => FxCatalog.Beats[_beatIndex];

    /// <summary>かける先（決められた組み合わせ以外のビットは落とす）</summary>
    public FxTarget Targets
    {
        get => _targets;
        set => _targets = value & (FxTarget.Deck1 | FxTarget.Deck2 | FxTarget.Deck3 | FxTarget.Deck4 | FxTarget.Master);
    }

    /// <summary>
    /// かける先を 1 つ入れたり外したりする。
    /// </summary>
    /// <param name="target">かける先（1 つ）</param>
    public void ToggleTarget(FxTarget target) => Targets = (Targets & target) != 0 ? Targets & ~target : Targets | target;

    /// <summary>
    /// かける（音声スレッド）。オフかかける先に含まれないときは何もしない。
    /// オンになった最初の回は、前に残った残響を消してから始める。
    /// </summary>
    /// <param name="target">かける先の添字（0〜3 = デッキ、4 = マスター）</param>
    /// <param name="samples">ステレオのサンプル（その場で書き換える）</param>
    /// <param name="bpm">マスターのテンポ</param>
    internal void Process(int target, Span<float> samples, double bpm)
    {
        var flag = (FxTarget)(1 << target);
        bool active = _on && (_targets & flag) != 0;
        bool wasActive = _wasActive[target];
        _wasActive[target] = active;
        if (!active)
        {
            return;
        }

        if (!wasActive)
        {
            foreach (var slot in Slots)
            {
                slot.Reset(target);
            }
        }

        if (_wet[target].Length < samples.Length)
        {
            _wet[target] = new float[samples.Length];
        }

        var wet = _wet[target].AsSpan(0, samples.Length);
        samples.CopyTo(wet);
        double beatSeconds = FxCatalog.BeatSeconds(Beats, bpm);
        foreach (var slot in Slots)
        {
            slot.Process(target, wet, beatSeconds);
        }

        float mix = _dryWet;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (samples[i] * (1f - mix)) + (wet[i] * mix);
        }
    }
}
