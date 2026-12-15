namespace Dj1.Engine.Mixing;

/// <summary>
/// メーター用の「前に読んでからの一番大きい値」を、音声スレッドと画面のスレッドの間でロックなしに受け渡す。
/// 音声スレッドが Offer で書き、画面が Take で読んで 0 に戻す。
/// </summary>
public sealed class PeakHolder
{
    private int _bits;

    /// <summary>置き換えの直前に呼ぶ処理（確認用。ほかのスレッドが割り込んだときの動きを再現する）</summary>
    internal Action? BeforeExchange { get; set; }

    /// <summary>値を出す（今の値より大きいときだけ置き換える。負の値・NaN は無視）。</summary>
    /// <param name="peak">振幅（0 以上）</param>
    public void Offer(float peak)
    {
        if (!(peak > 0f))
        {
            return;
        }

        int next = BitConverter.SingleToInt32Bits(peak);
        int current = Volatile.Read(ref _bits);
        // 正の float はビット列の大小と値の大小が一致する
        while (next > current)
        {
            BeforeExchange?.Invoke();
            int seen = Interlocked.CompareExchange(ref _bits, next, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    /// <summary>前に読んでからの一番大きい値を返し、0 に戻す。</summary>
    public float Take() => BitConverter.Int32BitsToSingle(Interlocked.Exchange(ref _bits, 0));
}
