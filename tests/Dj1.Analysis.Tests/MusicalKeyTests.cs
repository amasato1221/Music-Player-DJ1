using Dj1.Analysis.Models;
using Dj1.Core.Settings;

namespace Dj1.Analysis.Tests;

/// <summary>キーの表記（テスト仕様書 T-A01〜A06）。</summary>
public class MusicalKeyTests
{
    [Theory]
    [InlineData(0, false, "C")]
    [InlineData(1, false, "C#")]
    [InlineData(9, true, "Am")]
    [InlineData(6, true, "F#m")]
    [InlineData(11, false, "B")]
    public void T_A01_音名の表記(int tonic, bool minor, string expected)
    {
        Assert.Equal(expected, new MusicalKey(tonic, minor).Name);
        Assert.Equal(expected, new MusicalKey(tonic, minor).ToString());
    }

    [Theory]
    [InlineData(-1, 11)]
    [InlineData(12, 0)]
    [InlineData(25, 1)]
    public void T_A02_主音は0から11に直す(int tonic, int expected)
    {
        Assert.Equal(expected, new MusicalKey(tonic, false).Tonic);
        Assert.Equal(new MusicalKey(expected, false), new MusicalKey(tonic, false));
    }

    [Theory]
    [InlineData(0, false, 8, "8長")]
    [InlineData(9, true, 8, "8短")]
    [InlineData(7, false, 9, "9長")]
    [InlineData(4, true, 9, "9短")]
    [InlineData(5, false, 7, "7長")]
    [InlineData(11, false, 1, "1長")]
    [InlineData(4, false, 12, "12長")]
    [InlineData(6, true, 11, "11短")]
    public void T_A03_五度圏の番号(int tonic, bool minor, int number, string circle)
    {
        var key = new MusicalKey(tonic, minor);
        Assert.Equal(number, key.CircleNumber);
        Assert.Equal(circle, key.Circle);
    }

    [Fact]
    public void T_A03_五度圏の番号は12種で重ならず長短で同じ並び()
    {
        var majors = Enumerable.Range(0, 12).Select(t => new MusicalKey(t, false).CircleNumber).ToHashSet();
        var minors = Enumerable.Range(0, 12).Select(t => new MusicalKey(t, true).CircleNumber).ToHashSet();
        Assert.Equal(12, majors.Count);
        Assert.Equal(majors, minors);
        Assert.All(majors, n => Assert.InRange(n, 1, 12));
    }

    [Theory]
    [InlineData(KeyNotation.Name, "Am")]
    [InlineData(KeyNotation.Circle, "8短")]
    public void T_A04_設定の表記で文字にする(KeyNotation notation, string expected)
    {
        Assert.Equal(expected, new MusicalKey(9, true).Format(notation));
    }

    [Theory]
    [InlineData("Am", 9, true)]
    [InlineData(" C ", 0, false)]
    [InlineData("F#m", 6, true)]
    [InlineData("Db", 1, false)]
    [InlineData("Bbm", 10, true)]
    [InlineData("Cb", 11, false)]
    public void T_A05_音名を読む(string text, int tonic, bool minor)
    {
        Assert.Equal(new MusicalKey(tonic, minor), MusicalKey.ParseName(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("m")]
    [InlineData("H")]
    [InlineData("Hb")]
    [InlineData("Cx")]
    [InlineData("Dbb")]
    public void T_A06_読めない音名はnull(string? text)
    {
        Assert.Null(MusicalKey.ParseName(text));
    }
}
