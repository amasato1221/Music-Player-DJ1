using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Dj1.App.Converters;

/// <summary>
/// ジャケット画像の場所を画像にする（なければ・読めなければ null）。小さく表示するので 64 ピクセル幅に縮めて読む。
/// </summary>
public sealed class ArtworkConverter : IValueConverter
{
    /// <summary>共有のインスタンス</summary>
    public static readonly ArtworkConverter Instance = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, 64);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
