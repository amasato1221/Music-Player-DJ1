using Dj1.Engine.Decks;
using Dj1.Engine.Signals;
using MusicSoftware.Audio.Platform;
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
/// DJ エンジン（詳細設計書 3章）。マスターとヘッドホンの 2 つの出口（バス）に、ミキサー（v0.4）と音の確認用のテスト音をつなぐ。
/// デッキはミキサーのチャンネルの <see cref="ChannelStrip.Source"/> へつなぐ。
/// </summary>
public sealed class DjEngine
{
    /// <summary>内部の形式（P1 の共通ミキサーと同じ 48kHz・ステレオ・浮動小数）</summary>
    public static WaveFormat MixFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    private readonly MixingSampleProvider _master = new(MixFormat) { ReadFully = true };
    private readonly MixingSampleProvider _cue = new(MixFormat) { ReadFully = true };

    /// <summary>作成する（ミキサーを 2 つの出口につなぐ）。曲の読み込みは WAV・AIFF だけ（テスト用）。</summary>
    public DjEngine()
        : this(new PlatformTrackDecoder(BasicAudioFileReaders.Instance))
    {
    }

    /// <summary>作成する（デッキ 1〜4 をミキサーのチャンネル 1〜4 に、ミキサーを 2 つの出口につなぐ）。</summary>
    /// <param name="decoder">デッキの曲の読み込み</param>
    public DjEngine(ITrackDecoder decoder)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        Mixer = new DjMixer();
        Decks = [.. Enumerable.Range(1, DjMixer.ChannelCount).Select(n => new DeckPlayer(n, decoder))];
        for (int i = 0; i < Decks.Count; i++)
        {
            Mixer.Channels[i].Source = Decks[i];
        }

        _master.AddMixerInput(Mixer.MasterOutput);
        _cue.AddMixerInput(Mixer.CueOutput);
    }

    /// <summary>デッキ 1〜4（デッキ n はミキサーのチャンネル n につながっている）</summary>
    public IReadOnlyList<DeckPlayer> Decks { get; }

    /// <summary>ミキサー（チャンネル 1〜4・クロスフェーダー・マスター・試聴）</summary>
    public DjMixer Mixer { get; }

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

    /// <summary>今その出口で鳴っているテスト音の数（確認用。常につながっているミキサーは数えない）</summary>
    /// <param name="target">出口</param>
    public int ActiveInputCount(OutputTarget target) => Bus(target).MixerInputs.Count() - 1;

    private MixingSampleProvider Bus(OutputTarget target) => target == OutputTarget.Master ? _master : _cue;
}
