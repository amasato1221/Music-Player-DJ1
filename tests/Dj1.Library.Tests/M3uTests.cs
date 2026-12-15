using System.Text;
using Dj1.Library.Playlists;

namespace Dj1.Library.Tests;

public sealed class M3uTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void P1の形を読む_相対パスとfileのURLと絶対パス()
    {
        string abs = _dir.File("abs", "c.mp3");
        string fileUrl = new Uri(_dir.File("url", "d.mp3")).AbsoluteUri;
        string text = "﻿#EXTM3U\r\n#EXTINF:215,アーティスト - 曲A\r\nsub/a.mp3\r\n\r\n# ただのコメント\r\nb.wav\r\n"
            + $"#EXTINF:abc,曲C\r\n{abs}\r\n#EXTINF:30\r\n{fileUrl}\r\n#EXTINF:10,ネット\r\nhttp://example.com/x.mp3\r\n://壊れたURL\r\nlast.mp3";

        var list = M3uReader.Parse(text, _dir.Path);

        Assert.Equal(5, list.Count);
        Assert.Equal(new M3uEntry(Path.Combine(_dir.Path, "sub", "a.mp3"), "アーティスト - 曲A", 215), list[0]);
        Assert.Equal(new M3uEntry(Path.Combine(_dir.Path, "b.wav"), null, -1), list[1]);
        Assert.Equal(new M3uEntry(abs, "曲C", -1), list[2]);              // 秒が数でない
        Assert.Equal(new M3uEntry(_dir.File("url", "d.mp3"), null, 30), list[3]); // コンマがない
        // http の曲は飛ばし、その #EXTINF は次の曲に持ち越さない
        Assert.Equal(new M3uEntry(Path.Combine(_dir.Path, "last.mp3"), null, -1), list[4]);
    }

    [Fact]
    public void 空のEXTINFの名前はnull()
    {
        var list = M3uReader.Parse("#EXTINF:5,\na.mp3\n", _dir.Path);
        Assert.Null(Assert.Single(list).Title);
    }

    [Fact]
    public void 書くと絶対パスで_読み直すと同じ()
    {
        string a = _dir.File("曲 A.mp3");
        string b = _dir.File("b.wav");
        string path = _dir.File("out", "list.m3u8");

        M3uWriter.WriteFile(path, [new M3uEntry(a, "X - 曲A", 215), new M3uEntry(b, null, 0)]);

        byte[] bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB);   // BOM なし
        string text = Encoding.UTF8.GetString(bytes);
        Assert.Equal($"#EXTM3U\r\n#EXTINF:215,X - 曲A\r\n{a}\r\n#EXTINF:-1,b\r\n{b}\r\n", text);
        Assert.False(File.Exists(path + ".tmp"));
        var back = M3uReader.ReadFile(path);
        Assert.Equal([a, b], back.Select(e => e.Path));
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => M3uReader.Parse(null!, "x"));
        Assert.Throws<ArgumentNullException>(() => M3uReader.Parse("", null!));
        Assert.Throws<ArgumentNullException>(() => M3uWriter.Serialize(null!));
    }
}
