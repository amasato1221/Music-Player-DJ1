namespace Dj1.Engine.Decks;

/// <summary>
/// メモリに展開した 1 曲分のパート（F-22、詳細設計書 3.2）。48kHz・ステレオ・16bit 整数（左右交互）で持ち、
/// 浮動小数の半分のメモリで済ませる（6 分の曲の 4 パートで約 0.28GB。2026-12-19 本人了承）。
/// パートの並びはボーカル・ドラム・ベース・その他（<see cref="PartCount"/> 個。無いパートは null）。作った後は中身を変えない。
/// </summary>
public sealed class StemAudio
{
    /// <summary>パートの数（ボーカル・ドラム・ベース・その他）</summary>
    public const int PartCount = 4;

    private const float ToFloat = 1f / 32768f;

    private readonly short[]?[] _parts;

    private StemAudio(short[]?[] parts, int frameCount)
    {
        _parts = parts;
        FrameCount = frameCount;
    }

    /// <summary>フレーム数（一番長いパートに合わせる。短いパートの終わりから先は無音）</summary>
    public int FrameCount { get; }

    /// <summary>パートがあるか。</summary>
    /// <param name="part">パートの番号（0〜3）</param>
    public bool HasPart(int part) => part is >= 0 and < PartCount && _parts[part] is not null;

    /// <summary>
    /// パートごとのファイルを読んで作る。1 つのパートに複数のファイルがあれば足し合わせる（P1 の 6 パートのギター・ピアノ）。
    /// 1 パートずつ浮動小数で読み、すぐ 16bit にする（メモリの山を小さくする）。足して ±1 を超えた分は端に収める。
    /// </summary>
    /// <param name="parts">パートごとのファイル（<see cref="PartCount"/> 個。無いパートは null か空）</param>
    /// <param name="decode">ファイルを 48kHz・ステレオで読む処理</param>
    /// <exception cref="TrackLoadException">パートが 1 つも無い</exception>
    public static StemAudio Build(IReadOnlyList<IReadOnlyList<string>?> parts, Func<string, TrackAudio> decode)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(decode);
        if (parts.Count != PartCount)
        {
            throw new ArgumentException($"パートは {PartCount} 個で渡してください。", nameof(parts));
        }

        var built = new short[]?[PartCount];
        int frames = 0;
        for (int p = 0; p < PartCount; p++)
        {
            var files = parts[p];
            if (files is null || files.Count == 0)
            {
                continue;
            }

            float[] sum = [];
            foreach (string file in files)
            {
                float[] samples = decode(file).Samples;
                if (samples.Length > sum.Length)
                {
                    Array.Resize(ref sum, samples.Length);
                }

                for (int i = 0; i < samples.Length; i++)
                {
                    sum[i] += samples[i];
                }
            }

            var shorts = new short[sum.Length];
            for (int i = 0; i < sum.Length; i++)
            {
                shorts[i] = (short)Math.Round(Math.Clamp(sum[i], -1f, 32767f / 32768f) * 32768f);
            }

            built[p] = shorts;
            frames = Math.Max(frames, shorts.Length / TrackAudio.Channels);
        }

        if (frames == 0)
        {
            throw new TrackLoadException("パートが入っていません");
        }

        return new StemAudio(built, frames);
    }

    /// <summary>
    /// 1 フレーム・1 チャンネルの音を、パートごとの音量を掛けて足して返す。
    /// </summary>
    /// <param name="frame">フレーム（0 以上 FrameCount 未満）</param>
    /// <param name="channel">チャンネル（0=左、1=右）</param>
    /// <param name="gains">パートごとの音量（<see cref="PartCount"/> 個）</param>
    public float Sample(int frame, int channel, ReadOnlySpan<float> gains)
    {
        int index = (frame * TrackAudio.Channels) + channel;
        float v = 0f;
        for (int p = 0; p < PartCount; p++)
        {
            var part = _parts[p];
            if (part is not null && index < part.Length)
            {
                v += part[index] * ToFloat * gains[p];
            }
        }

        return v;
    }
}
