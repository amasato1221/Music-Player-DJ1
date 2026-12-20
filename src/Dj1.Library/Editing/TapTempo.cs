using Dj1.Library.Models;

namespace Dj1.Library.Editing;

/// <summary>
/// TAP（ボタンを拍に合わせて叩いた間隔）から BPM を出す（F-47、曲の情報の画面が使う）。
/// - 前に叩いてから 2 秒より空いたら数え直す
/// - 直近の 8 回分の間隔の平均から出す（叩き始めの揺れを薄める）
/// - 2 回叩くまでは出さない。30〜300 の外なら出さない
/// </summary>
public sealed class TapTempo
{
    /// <summary>この時間より空いたら数え直す</summary>
    public static readonly TimeSpan ResetAfter = TimeSpan.FromSeconds(2);

    /// <summary>平均に使う間隔の数</summary>
    public const int MaxIntervals = 8;

    private readonly TimeProvider _time;
    private readonly List<DateTimeOffset> _taps = [];

    /// <summary>作成する。</summary>
    /// <param name="time">時刻（null なら本物の時刻。テストで差し替える）</param>
    public TapTempo(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    /// <summary>今の数え始めから叩いた回数</summary>
    public int Count => _taps.Count;

    /// <summary>今の BPM（小数 2 桁。まだ出せなければ null）</summary>
    public double? Bpm { get; private set; }

    /// <summary>1 回叩く。</summary>
    /// <returns>今の BPM（まだ出せなければ null）</returns>
    public double? Tap()
    {
        DateTimeOffset now = _time.GetUtcNow();
        if (_taps.Count > 0 && (now - _taps[^1] > ResetAfter || now < _taps[^1]))
        {
            // 間が空いた（時計が戻った場合も）ので数え直す
            Reset();
        }

        _taps.Add(now);
        if (_taps.Count > MaxIntervals + 1)
        {
            _taps.RemoveAt(0);
        }

        Bpm = null;
        if (_taps.Count >= 2)
        {
            double average = (_taps[^1] - _taps[0]).TotalSeconds / (_taps.Count - 1);
            double bpm = average > 0 ? Math.Round(60.0 / average, 2, MidpointRounding.AwayFromZero) : 0;
            Bpm = TrackInfo.IsValidBpm(bpm) ? bpm : null;
        }

        return Bpm;
    }

    /// <summary>数え直す。</summary>
    public void Reset()
    {
        _taps.Clear();
        Bpm = null;
    }
}
