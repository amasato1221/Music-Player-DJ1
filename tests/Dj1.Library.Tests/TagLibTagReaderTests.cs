using Dj1.Core.Logging;
using Dj1.Library.Scanning;

namespace Dj1.Library.Tests;

public sealed class TagLibTagReaderTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly RecordingLogger _log = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void タグとジャケットと長さを読む()
    {
        string path = AudioFiles.WriteWav(_dir.File("song.wav"), 2.0);
        using (TagLib.File f = TagLib.File.Create(path))
        {
            f.Tag.Title = " 夜明け ";
            f.Tag.Performers = ["アーティスト"];
            f.Tag.Album = "アルバム";
            f.Tag.Genres = ["House"];
            f.Tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector([1, 2, 3])) { MimeType = "image/png" }];
            f.Save();
        }

        TrackTags t = new TagLibTagReader(_log).Read(path)!;

        Assert.Equal("夜明け", t.Title);
        Assert.Equal("アーティスト", t.Artist);
        Assert.Equal("アルバム", t.Album);
        Assert.Equal("House", t.Genre);
        Assert.Equal(2.0, t.DurationSec, 2);
        Assert.Equal(new byte[] { 1, 2, 3 }, t.Artwork);
        Assert.Equal("image/png", t.ArtworkMimeType);
    }

    [Fact]
    public void タグがなければ曲名はファイル名で他は空()
    {
        string path = AudioFiles.WriteWav(_dir.File("名前.wav"), 1.0);

        TrackTags t = new TagLibTagReader(_log).Read(path)!;

        Assert.Equal("名前", t.Title);
        Assert.Equal(string.Empty, t.Artist);
        Assert.Equal(string.Empty, t.Album);
        Assert.Equal(string.Empty, t.Genre);
        Assert.Null(t.Artwork);
        Assert.Null(t.ArtworkMimeType);
    }

    [Theory]
    [InlineData("broken.wav")]   // 壊れている
    [InlineData("text.xyz")]     // 対応していない
    public void 読めなければnullで印付きの警告(string name)
    {
        string path = _dir.Touch(name);

        Assert.Null(new TagLibTagReader(_log).Read(path));
        Assert.StartsWith(Dj1Log.Tag, Assert.Single(_log.Warns), StringComparison.Ordinal);
    }

    [Fact]
    public void ファイルがなければnull()
    {
        Assert.Null(new TagLibTagReader(new TaggedLogger(_log)).Read(_dir.File("none.wav")));
    }

    [Fact]
    public void 音声の情報がない形式は長さ0()
    {
        var tag = new TagLib.Id3v2.Tag { Title = "曲" };
        TrackTags t = TagLibTagReader.Convert(tag, null, "a.mp3");
        Assert.Equal(0, t.DurationSec);
        Assert.Equal("曲", t.Title);
    }

    [Fact]
    public void ファイル名だけのタグ()
    {
        TrackTags t = TrackTags.FromFileName(Path.Combine("x", "曲.mp3"));
        Assert.Equal(new TrackTags("曲", "", "", "", 0), t);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => new TagLibTagReader(null!));
    }
}
