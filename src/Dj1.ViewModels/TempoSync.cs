using Dj1.Engine.Decks;
using Dj1.Engine.Fx;
using Dj1.Engine.Mixing;

namespace Dj1.ViewModels;

/// <summary>
/// マスターのデッキと SYNC（F-17、詳細設計書 3.2）。画面の更新（60 回/秒）のたびに <see cref="Update"/> を呼ぶ。
/// <list type="bullet">
/// <item>マスター: 指定がなければ（または曲・拍の線が無くなったら）、再生中で拍の線のある一番番号の小さいデッキにする。</item>
/// <item>SYNC 中のデッキ: テンポをマスターの BPM に合わせ（半分・倍の BPM でも合う）、両方再生中なら拍の位置のずれを 0.5 秒かけて寄せる。</item>
/// <item>エフェクトの拍の長さは、マスターの BPM（なければ 120）を使う。</item>
/// <item>キーの相性: マスターのキー（移調した後）と相性が良いデッキに印を付ける（F-21）。</item>
/// </list>
/// </summary>
public sealed class TempoSync
{
    /// <summary>ジョグで揺らしている間（この % を超える）は拍の位置を寄せない</summary>
    public const double JogHoldPercent = 0.5;

    private readonly IReadOnlyList<DeckSlotViewModel> _decks;
    private readonly DjMixer _mixer;
    private DeckSlotViewModel? _master;

    /// <summary>作成する。</summary>
    /// <param name="decks">デッキ（4 台）</param>
    /// <param name="mixer">ミキサー（エフェクトの BPM を書く）</param>
    public TempoSync(IReadOnlyList<DeckSlotViewModel> decks, DjMixer mixer)
    {
        _decks = decks ?? throw new ArgumentNullException(nameof(decks));
        _mixer = mixer ?? throw new ArgumentNullException(nameof(mixer));
        foreach (var deck in decks)
        {
            deck.MasterRequested += (_, _) => SetMaster(deck);
            deck.SyncChanged += (_, _) => Update();
        }
    }

    /// <summary>今のマスター（無ければ null）</summary>
    public DeckSlotViewModel? Master => _master;

    /// <summary>マスターにする（曲と拍の線があるデッキだけ）。</summary>
    /// <param name="deck">デッキ</param>
    /// <returns>マスターにしたか</returns>
    public bool SetMaster(DeckSlotViewModel deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        if (!CanLead(deck))
        {
            return false;
        }

        ChangeMaster(deck);
        Update();
        return true;
    }

    /// <summary>マスターを確かめ、SYNC 中のデッキをマスターに合わせる。</summary>
    public void Update()
    {
        if (_master is null || !CanLead(_master))
        {
            ChangeMaster(_decks.FirstOrDefault(d => d.IsPlaying && CanLead(d)));
        }

        var master = _master;
        double masterBpm = master is null ? FxCatalog.DefaultBpm : master.Grid!.Bpm * (1 + (master.TempoPercent / 100));
        _mixer.Bpm = masterBpm;
        foreach (var deck in _decks)
        {
            deck.IsKeyCompatible = master is not null && !ReferenceEquals(deck, master)
                && deck.ShiftedKey is { } key && master.ShiftedKey is { } masterKey && BeatMath.KeysCompatible(key, masterKey);
            if (master is null || ReferenceEquals(deck, master) || !deck.IsSyncOn || deck.Grid is null)
            {
                deck.Deck.SyncBendPercent = 0;
                continue;
            }

            Follow(deck, master, masterBpm);
        }
    }

    /// <summary>曲と拍の線があってマスターになれるか</summary>
    private static bool CanLead(DeckSlotViewModel deck) => deck.HasTrack && deck.Grid is not null;

    private static void Follow(DeckSlotViewModel deck, DeckSlotViewModel master, double masterBpm)
    {
        var grid = deck.Grid!;
        double percent = BeatMath.MatchTempoPercent(grid.Bpm, masterBpm);
        deck.ApplySyncTempo(percent, BeatMath.RangeFor(percent));

        bool align = deck.IsPlaying && master.IsPlaying && Math.Abs(deck.Deck.BendPercent) <= JogHoldPercent;
        if (!align)
        {
            deck.Deck.SyncBendPercent = 0;
            return;
        }

        // マスターの位置を、合わせる側の拍の数に直して比べる（倍・半分の BPM でもそろう）
        double ratio = grid.Bpm * (1 + (percent / 100)) / masterBpm;
        double masterBeats = BeatMath.BeatsAt(master.Grid!, master.Deck.PositionSeconds) * ratio;
        double error = BeatMath.PhaseError(masterBeats, BeatMath.BeatsAt(grid, deck.Deck.PositionSeconds));
        deck.Deck.SyncBendPercent = BeatMath.CorrectionPercent(error, grid.BeatSeconds);
    }

    private void ChangeMaster(DeckSlotViewModel? deck)
    {
        _master = deck;
        foreach (var d in _decks)
        {
            d.IsMaster = ReferenceEquals(d, deck);
        }
    }
}
