namespace Dj1.Engine.Recording;

/// <summary>ある時点のデッキの様子（曲目の記録に使う）。</summary>
/// <param name="Deck">デッキの番号（1〜4）</param>
/// <param name="TrackPath">載っている曲の場所（載っていなければ null）。曲が替わったかをこれで見分ける</param>
/// <param name="Title">曲名</param>
/// <param name="Artist">アーティスト（不明なら空）</param>
/// <param name="Audible">マスターに鳴っているか（再生中で、チャンネルの音量とクロスフェーダーで消えていない）</param>
public sealed record DeckPlayState(int Deck, string? TrackPath, string Title, string Artist, bool Audible);

/// <summary>曲目の 1 行。</summary>
/// <param name="Start">録音の中で初めて鳴った時刻</param>
/// <param name="Title">曲名</param>
/// <param name="Artist">アーティスト</param>
/// <param name="TrackPath">曲の場所</param>
/// <param name="Deck">鳴らしたデッキ</param>
/// <param name="AudibleTime">鳴っていた時間の合計</param>
public sealed record TracklistEntry(TimeSpan Start, string Title, string Artist, string TrackPath, int Deck, TimeSpan AudibleTime);

/// <summary>
/// 録音中に鳴った曲の記録（詳細設計書 3.6）。画面の更新ごとに <see cref="Update"/> で全デッキの様子を渡すと、
/// 前回からの時間を「前回鳴っていたデッキ」に足す。デッキに載せて合計 <see cref="MinimumAudible"/> 以上鳴った曲だけを曲目にする。
/// 同じデッキで曲が替わったら別の行にする（同じ曲を載せ直しても別の行）。UI スレッドから使う。
/// </summary>
public sealed class TracklistBuilder
{
    /// <summary>曲目に入れる、鳴っていた時間の下限</summary>
    public static readonly TimeSpan MinimumAudible = TimeSpan.FromSeconds(30);

    private readonly Dictionary<int, Slot> _current = [];
    private readonly List<Slot> _finished = [];
    private TimeSpan _lastAt;
    private bool _hasLast;

    /// <summary>
    /// デッキの様子を渡す。
    /// </summary>
    /// <param name="at">録音の時刻（<see cref="MixRecorder.Elapsed"/>。前回より前なら時間は足さない）</param>
    /// <param name="decks">全デッキの様子</param>
    public void Update(TimeSpan at, IEnumerable<DeckPlayState> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        TimeSpan delta = _hasLast && at > _lastAt ? at - _lastAt : TimeSpan.Zero;
        foreach (var deck in decks)
        {
            _current.TryGetValue(deck.Deck, out var slot);
            if (slot is not null && slot.WasAudible)
            {
                slot.Audible += delta;
            }

            if (slot is not null && !string.Equals(slot.TrackPath, deck.TrackPath, StringComparison.Ordinal))
            {
                _finished.Add(slot);
                _current.Remove(deck.Deck);
                slot = null;
            }

            if (deck.TrackPath is null)
            {
                continue;
            }

            if (slot is null)
            {
                slot = new Slot(deck.Deck, deck.TrackPath, deck.Title, deck.Artist);
                _current[deck.Deck] = slot;
            }

            slot.Start ??= deck.Audible ? at : null;
            slot.WasAudible = deck.Audible;
        }

        _lastAt = at;
        _hasLast = true;
    }

    /// <summary>
    /// 曲目（合計 <see cref="MinimumAudible"/> 以上鳴った曲を、初めて鳴った時刻の順。同じ時刻ならデッキの番号の順）。
    /// </summary>
    public IReadOnlyList<TracklistEntry> Entries() =>
        [.. _finished.Concat(_current.Values)
            .Where(s => s.Start is not null && s.Audible >= MinimumAudible)
            .OrderBy(s => s.Start)
            .ThenBy(s => s.Deck)
            .Select(s => new TracklistEntry(s.Start!.Value, s.Title, s.Artist, s.TrackPath, s.Deck, s.Audible))];

    private sealed class Slot(int deck, string trackPath, string title, string artist)
    {
        public int Deck { get; } = deck;

        public string TrackPath { get; } = trackPath;

        public string Title { get; } = title;

        public string Artist { get; } = artist;

        public TimeSpan? Start { get; set; }

        public TimeSpan Audible { get; set; }

        public bool WasAudible { get; set; }
    }
}
