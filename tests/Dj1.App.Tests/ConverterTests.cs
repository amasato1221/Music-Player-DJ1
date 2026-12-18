using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Dj1.App.Converters;
using Dj1.Core.Settings;

namespace Dj1.App.Tests;

/// <summary>変換（テスト仕様書 T-A01〜A06）。</summary>
public class ConverterTests
{
    [Theory]
    [InlineData(ScreenLayout.Standard, "wave", 150, GridUnitType.Pixel)]
    [InlineData(ScreenLayout.Waveform, "wave", 230, GridUnitType.Pixel)]
    [InlineData(ScreenLayout.Library, "wave", 80, GridUnitType.Pixel)]
    [InlineData(ScreenLayout.Standard, "middle", 3, GridUnitType.Star)]
    [InlineData(ScreenLayout.Waveform, "middle", 3, GridUnitType.Star)]
    [InlineData(ScreenLayout.Library, "middle", 2, GridUnitType.Star)]
    [InlineData(ScreenLayout.Standard, "library", 2, GridUnitType.Star)]
    [InlineData(ScreenLayout.Waveform, "library", 1, GridUnitType.Star)]
    [InlineData(ScreenLayout.Library, "library", 4, GridUnitType.Star)]
    public void 並びごとの行の高さ(ScreenLayout layout, string row, double value, GridUnitType unit)
    {
        var h = LayoutRowConverter.RowHeight(layout, row);
        Assert.Equal(value, h.Value);
        Assert.Equal(unit, h.GridUnitType);
    }

    [Theory]
    [InlineData("other")]
    [InlineData(null)]
    public void 知らない行は自動(string? row) => Assert.True(LayoutRowConverter.RowHeight(ScreenLayout.Standard, row).IsAuto);

    [Fact]
    public void 並びでない値は標準として扱う()
    {
        var c = LayoutRowConverter.Instance;
        Assert.Equal(new GridLength(230), c.Convert(ScreenLayout.Waveform, typeof(GridLength), "wave", CultureInfo.InvariantCulture));
        Assert.Equal(new GridLength(150), c.Convert("x", typeof(GridLength), "wave", CultureInfo.InvariantCulture));
        Assert.Throws<NotSupportedException>(() => c.ConvertBack(null, typeof(ScreenLayout), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(1, "#FF3FC5F0")]
    [InlineData(2, "#FFFF9A3C")]
    [InlineData(3, "#FF8FDC5A")]
    [InlineData(4, "#FFD77CF5")]
    public void デッキの色(int number, string color)
    {
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(DeckBrushConverter.Instance.Convert(number, typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Equal(Color.Parse(color), brush.Color);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData("1")]
    public void 範囲外のデッキは灰色(object value) =>
        Assert.Same(Brushes.Gray, DeckBrushConverter.Instance.Convert(value, typeof(IBrush), null, CultureInfo.InvariantCulture));

    [Fact]
    public void 色からは戻せない() =>
        Assert.Throws<NotSupportedException>(() => DeckBrushConverter.Instance.ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(0, "#F25C54")]
    [InlineData(7, "#F27CC8")]
    public void ホットキューの色(int index, string color)
    {
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(CueBrushConverter.Instance.Convert(index, typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Equal(Color.Parse(color), brush.Color);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    [InlineData("1")]
    [InlineData(null)]
    public void 空きと範囲外のホットキューは色なし(object? value) =>
        Assert.Null(CueBrushConverter.Instance.Convert(value, typeof(IBrush), null, CultureInfo.InvariantCulture));

    [Fact]
    public void ホットキューの色からは戻せない() =>
        Assert.Throws<NotSupportedException>(() => CueBrushConverter.Instance.ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture));
}

/// <summary>OS ごとの部品の置き場所（テスト仕様書 T-A31）。</summary>
public class PlatformFactoryTests
{
    [Fact]
    public void Macの一時フォルダはDJ1用() =>
        Assert.Equal(Path.Combine(Path.GetTempPath(), "Music-Player-DJ1"), Dj1.App.Hosting.PlatformFactory.MacTempFolder);
}
