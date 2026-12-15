using Dj1.Engine.Signals;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Dj1.Engine.Mixing;

/// <summary>音を出す先。</summary>
public enum OutputTarget
{
    /// <summary>マスター出力（スピーカー）</summary>
    Master,

    /// <summary>ヘッドホン出力（試聴）</summary>
    Cue,
}

/// <summary>
/// DJ エンジン（詳細設計書 3章）。v0.1 では、マスターとヘッドホンの 2 つの出口（バス）と、音の確認用のテスト音だけを持つ。
/// デッキ・チャンネル・クロスフェーダーは v0.2 以降でこのバスの手前に足す。
/// </summary>
public sealed class DjEngine
{
    /// <summary>内部の形式（P1 の共通ミキサーと同じ 48kHz・ステレオ・浮動小数）</summary>
    public static WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    private readonly MixingSampleProvider _master = new(MixFormat) { ReadFully = true };
    private readonly MixingSampleProvider _cue = new(MixFormat) { ReadFully = true };

    /// <summary>マスターの出口（出力装置へ渡す。何も鳴っていなくても無音を返し続ける）</summary>
    public ISampleProvider MasterBus => _master;

    /// <summary>ヘッドホンの出口</summary>
    public ISampleProvider CueBus => _cue;

    /// <summary>
    /// テスト音を鳴らす。
    /// </summary>
    /// <param name="target">出す先</param>
    public TestTone PlayTestTone(OutputTarget target)
    {
        var tone = new TestTone(MixFormat);
        Bus(target).AddMixerInput(tone);
        return tone;
    }

    /// <summary>今その出口で鳴っている音の数（確認用）</summary>
    /// <param name="target">出口</param>
    public int ActiveInputCount(OutputTarget target) => Bus(target).MixerInputs.Count();

    private MixingSampleProvider Bus(OutputTarget target) => target == OutputTarget.Master ? _master : _cue;
}
