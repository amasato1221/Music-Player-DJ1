using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Dj1.App.Converters;

/// <summary>デッキ番号（1〜4）から、そのデッキの色を返す（モック画面と同じ色）。</summary>
public sealed class DeckBrushConverter : IValueConverter
{
    /// <summary>共有のインスタンス</summary>
    public static DeckBrushConverter Instance { get; } = new();

    /// <summary>デッキ 1〜4 の色</summary>
    public static IReadOnlyList<IBrush> DeckBrushes { get; } =
    [
        new ImmutableSolidColorBrush(Color.Parse("#3FC5F0")),
        new ImmutableSolidColorBrush(Color.Parse("#FF9A3C")),
        new ImmutableSolidColorBrush(Color.Parse("#8FDC5A")),
        new ImmutableSolidColorBrush(Color.Parse("#D77CF5")),
    ];

    /// <summary>
    /// デッキの色を返す（範囲外は灰色）。
    /// </summary>
    /// <param name="number">デッキ番号</param>
    public static IBrush For(int number) => number is >= 1 and <= 4 ? DeckBrushes[number - 1] : Brushes.Gray;

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        For(value is int number ? number : 0);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("色からデッキ番号には戻せません。");
}
