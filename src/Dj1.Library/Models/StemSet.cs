namespace Dj1.Library.Models;

/// <summary>
/// 1 曲のパート（ステム）の組（stems.json、詳細設計書 5.1 の STEM_SET、v0.7）。
/// パートのファイルは DJ1 が作ったもの（stems/&lt;曲ID&gt;/）か、P1 のパート分離の結果のフォルダのものを指す。
/// </summary>
public sealed class StemSet
{
    /// <summary>曲の ID（1 曲に 1 組）</summary>
    public string TrackId { get; set; } = string.Empty;

    /// <summary>パートのファイルがあるフォルダ</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>パート（<see cref="StemPartKinds.All"/> の順。ボーカルが無い曲はボーカルを含まない）</summary>
    public List<StemPart> Parts { get; set; } = [];

    /// <summary>作った元（<see cref="StemCreators"/>）</summary>
    public string CreatedBy { get; set; } = StemCreators.Dj1;

    /// <summary>作った・取り込んだ日時</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>パートの種類から探す（無ければ null）。</summary>
    /// <param name="kind">種類（<see cref="StemPartKinds"/>）</param>
    public StemPart? Find(string kind) => Parts.FirstOrDefault(p => p.Kind == kind);

    /// <summary>すべてのファイルの場所</summary>
    public IEnumerable<string> AllFiles => Parts.SelectMany(p => p.Files);
}

/// <summary>
/// パート 1 つ。P1 の 6 パートの結果ではギター・ピアノを「その他」に足すため、1 つのパートに複数のファイルが入ることがある。
/// </summary>
public sealed class StemPart
{
    /// <summary>種類（<see cref="StemPartKinds"/>）</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>ファイル（2 つ以上なら足し合わせて 1 つのパートとして鳴らす）</summary>
    public List<string> Files { get; set; } = [];
}

/// <summary>パートの種類（デッキの並びの順：ボーカル・ドラム・ベース・その他）。</summary>
public static class StemPartKinds
{
    /// <summary>ボーカル</summary>
    public const string Vocals = "vocals";

    /// <summary>ドラム</summary>
    public const string Drums = "drums";

    /// <summary>ベース</summary>
    public const string Bass = "bass";

    /// <summary>その他</summary>
    public const string Other = "other";

    /// <summary>すべて（デッキのパート欄の並び）</summary>
    public static IReadOnlyList<string> All { get; } = [Vocals, Drums, Bass, Other];

    /// <summary>表示名（知らない種類はそのまま返す）。</summary>
    /// <param name="kind">種類</param>
    public static string DisplayName(string kind) => kind switch
    {
        Vocals => "ボーカル",
        Drums => "ドラム",
        Bass => "ベース",
        Other => "その他",
        _ => kind,
    };

    /// <summary>並びの番号（知らない種類は -1）。</summary>
    /// <param name="kind">種類</param>
    public static int IndexOf(string kind)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] == kind)
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>パートを作った元。</summary>
public static class StemCreators
{
    /// <summary>DJ1 が作った（F-52）</summary>
    public const string Dj1 = "dj1";

    /// <summary>P1 のパート分離の結果を取り込んだ（L-03）</summary>
    public const string P1 = "p1";
}
