using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Dj1.Core.Settings;

namespace Dj1.App.Converters;

/// <summary>
/// 画面の並び（標準・波形大・ライブラリ大）から、メイン画面の行の高さを決める（画面遷移図 3.1）。
/// 変換の引数は行の名前（"wave" 拡大波形、"middle" デッキとミキサー、"library" ライブラリ）。
/// </summary>
public sealed class LayoutRowConverter : IValueConverter
{
    /// <summary>共有のインスタンス</summary>
    public static LayoutRowConverter Instance { get; } = new();

    /// <summary>
    /// 行の高さを決める。
    /// </summary>
    /// <param name="layout">画面の並び</param>
    /// <param name="row">行の名前</param>
    public static GridLength RowHeight(ScreenLayout layout, string? row) => (layout, row) switch
    {
        (ScreenLayout.Waveform, "wave") => new GridLength(230),
        (ScreenLayout.Library, "wave") => new GridLength(80),
        (_, "wave") => new GridLength(150),
        (ScreenLayout.Library, "middle") => new GridLength(2, GridUnitType.Star),
        (_, "middle") => new GridLength(3, GridUnitType.Star),
        (ScreenLayout.Waveform, "library") => new GridLength(1, GridUnitType.Star),
        (ScreenLayout.Library, "library") => new GridLength(4, GridUnitType.Star),
        (_, "library") => new GridLength(2, GridUnitType.Star),
        _ => GridLength.Auto,
    };

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        RowHeight(value is ScreenLayout layout ? layout : ScreenLayout.Standard, parameter as string);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("行の高さから並びには戻せません。");
}
