using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Collections.Concurrent;
using System.Globalization;

namespace Runia.Services.Common;

public sealed class ImageSourceValueConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, IImage> s_images = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string source || string.IsNullOrWhiteSpace(source))
            return null;

        if (s_images.TryGetValue(source, out var cached))
            return cached;

        try
        {
            IImage? image;
            if (File.Exists(source))
            {
                image = new Bitmap(source);
            }
            else if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "avares")
            {
                using var stream = AssetLoader.Open(uri);
                image = new Bitmap(stream);
            }
            else
            {
                return null;
            }

            return s_images.GetOrAdd(source, image);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[ImageSourceValueConverter] Could not load '{source}': {ex}");
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Image source conversion is one-way.");
}
