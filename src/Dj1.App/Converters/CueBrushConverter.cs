using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Dj1.App.Converters;

/// <summary>ホットキューの色の番号（0〜7）から色を返す。-1（空き・メモリーキュー）は null（ボタンは元の色、印は白）。</summary>
public sealed class CueBrushConverter : IValueConverter
{
    /// <summary>共有のインスタンス</summary>
    public static CueBrushConverter Instance { get; } = new();

    /// <summary>ホットキュー A〜H の色</summary>
    public static IReadOnlyList<IBrush> CueBrushes { get; } =
    [
        new ImmutableSolidColorBrush(Color.Parse("#F25C54")),
        new ImmutableSolidColorBrush(Color.Parse("#F7A541")),
        new ImmutableSolidColorBrush(Color.Parse("#F2D649")),
        new ImmutableSolidColorBrush(Color.Parse("#6BD46B")),
        new ImmutableSolidColorBrush(Color.Parse("#3FC5F0")),
        new ImmutableSolidColorBrush(Color.Parse("#5C7CF2")),
        new ImmutableSolidColorBrush(Color.Parse("#B77CF5")),
        new ImmutableSolidColorBrush(Color.Parse("#F27CC8")),
    ];

    /// <summary>色の番号の色（範囲外は null）。</summary>
    /// <param name="index">色の番号</param>
    public static IBrush? For(int index) => index is >= 0 and <= 7 ? CueBrushes[index] : null;

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        For(value is int index ? index : -1);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("色から番号には戻せません。");
}
