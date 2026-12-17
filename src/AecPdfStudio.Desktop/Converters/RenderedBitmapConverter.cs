using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Desktop.Converters;

/// <summary>
/// Converts a pure-Core RenderedPageBitmap (BGRA32) into a frozen WPF BitmapSource.
/// </summary>
public sealed class RenderedBitmapConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not RenderedPageBitmap bmp || bmp.Width <= 0 || bmp.Height <= 0)
        {
            return null;
        }

        var source = BitmapSource.Create(
            bmp.Width,
            bmp.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            bmp.BgraPixels,
            bmp.Stride);

        source.Freeze();
        return source;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}
