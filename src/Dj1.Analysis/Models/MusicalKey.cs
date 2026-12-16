using Dj1.Core.Settings;

namespace Dj1.Analysis.Models;

/// <summary>
/// 曲のキー（長調・短調 24 種。詳細設計書 4.3）。
/// </summary>
/// <param name="Tonic">主音の音名（0=C … 11=B）</param>
/// <param name="IsMinor">短調か</param>
public sealed record MusicalKey(int Tonic, bool IsMinor)
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>主音（0〜11 に直した値）</summary>
    public int Tonic { get; } = ((Tonic % 12) + 12) % 12;

    /// <summary>音名の表記（例: "C"、"Am"、"F#m"）。</summary>
    public string Name => Names[Tonic] + (IsMinor ? "m" : string.Empty);

    /// <summary>
    /// 五度圏の番号（1〜12）。同じ番号の長調・短調は平行調で、番号が ±1 のキーは隣り合う（相性が良い）。
    /// C 長調と A 短調が 8 になる並び。
    /// </summary>
    public int CircleNumber
    {
        get
        {
            // 短調は平行調（3 半音上の長調）と同じ番号にする
            int major = IsMinor ? (Tonic + 3) % 12 : Tonic;

            // 5 度上がるごとに番号が 1 増える（C=8、G=9、F=7）
            return ((major * 7 % 12) + 7) % 12 + 1;
        }
    }

    /// <summary>五度圏の表記（例: "8短"、"8長"）。</summary>
    public string Circle => CircleNumber + (IsMinor ? "短" : "長");

    /// <summary>設定の表記で文字にする。</summary>
    /// <param name="notation">表記</param>
    public string Format(KeyNotation notation) => notation == KeyNotation.Circle ? Circle : Name;

    /// <summary>音名の表記（"Am"、"F#m"、"C"。"Db" のようなフラットも可）を読む。読めなければ null。</summary>
    /// <param name="text">文字</param>
    public static MusicalKey? ParseName(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string t = text.Trim();
        bool minor = t.Length > 1 && t.EndsWith('m');
        string root = minor ? t[..^1] : t;
        int index = Array.IndexOf(Names, root);
        if (index < 0 && root.Length == 2 && root[1] == 'b')
        {
            // フラットは 1 つ下の音のシャープと同じ（Db = C#）
            int natural = Array.IndexOf(Names, root[..1]);
            index = natural < 0 ? -1 : (natural + 11) % 12;
        }

        return index < 0 ? null : new MusicalKey(index, minor);
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
