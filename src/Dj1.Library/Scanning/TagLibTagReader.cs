using Dj1.Core.Logging;
using MusicSoftware.Core.Logging;

namespace Dj1.Library.Scanning;

/// <summary>
/// TagLibSharp でタグ・長さ・ジャケットを読む（P1 のプレイヤーと同じ部品）。
/// </summary>
public sealed class TagLibTagReader : ITagReader
{
    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    /// <param name="logger">ログ</param>
    public TagLibTagReader(IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger is TaggedLogger ? logger : new TaggedLogger(logger);
    }

    /// <inheritdoc />
    public TrackTags? Read(string path)
    {
        try
        {
            using TagLib.File file = TagLib.File.Create(path);
            return Convert(file.Tag, file.Properties, path);
        }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"曲のタグを読めません（ファイル名で登録します）: {Path.GetFileName(path)}", ex);
            return null;
        }
    }

    /// <summary>TagLibSharp のタグと音声の情報をタグに直す（空の曲名はファイル名、ない値は空・0）。</summary>
    /// <param name="tag">タグ</param>
    /// <param name="properties">音声の情報（形式によっては null）</param>
    /// <param name="path">曲ファイルの場所</param>
    internal static TrackTags Convert(TagLib.Tag tag, TagLib.Properties? properties, string path)
    {
        TagLib.IPicture? picture = tag.Pictures.FirstOrDefault();
        return new TrackTags(
            string.IsNullOrWhiteSpace(tag.Title) ? Path.GetFileNameWithoutExtension(path) : tag.Title.Trim(),
            tag.FirstPerformer?.Trim() ?? string.Empty,
            tag.Album?.Trim() ?? string.Empty,
            tag.FirstGenre?.Trim() ?? string.Empty,
            properties?.Duration.TotalSeconds ?? 0,
            picture?.Data.Data,
            picture?.MimeType);
    }
}
