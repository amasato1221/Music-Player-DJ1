using Dj1.Library.Models;
using MusicSoftware.Audio.Separation;

namespace Dj1.P1Link.Stems;

/// <summary>
/// P1 のパートの種類（StemKind）を DJ1 の 4 パート（ボーカル・ドラム・ベース・その他）に直す。
/// P1 の 6 パート版のギター・ピアノは「その他」に足す（詳細設計書 6.2 L-03）。
/// </summary>
public static class StemParts
{
    /// <summary>P1 の種類を DJ1 の種類にする。</summary>
    /// <param name="kind">P1 の種類</param>
    public static string ToPartKind(StemKind kind) => kind switch
    {
        StemKind.Vocals => StemPartKinds.Vocals,
        StemKind.Drums => StemPartKinds.Drums,
        StemKind.Bass => StemPartKinds.Bass,
        _ => StemPartKinds.Other,   // その他・ギター・ピアノ
    };

    /// <summary>
    /// P1 のファイルの一覧から、DJ1 のパートの一覧を作る（並びはボーカル・ドラム・ベース・その他。無いパートは入れない。
    /// 「その他」はその他・ギター・ピアノの順にファイルを並べる）。
    /// </summary>
    /// <param name="files">P1 のパートとファイル</param>
    public static List<StemPart> Build(IEnumerable<(StemKind Kind, string Path)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var ordered = files.OrderBy(f => (int)f.Kind).ToList();
        var parts = new List<StemPart>();
        foreach (string kind in StemPartKinds.All)
        {
            var paths = ordered.Where(f => ToPartKind(f.Kind) == kind).Select(f => f.Path).ToList();
            if (paths.Count > 0)
            {
                parts.Add(new StemPart { Kind = kind, Files = paths });
            }
        }

        return parts;
    }
}
