using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Globalization;

namespace Runia.Services.Common;

public sealed class ImageSourceValueConverter : IValueConverter
{
    private const int MaxCacheEntries = 128;
    private static readonly Dictionary<string, WeakReference<IImage>> s_images = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_lock = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string source || string.IsNullOrWhiteSpace(source))
            return null;

        lock (s_lock)
        {
            if (s_images.TryGetValue(source, out var cached) && cached.TryGetTarget(out var existing))
                return existing;

            try
            {
                IImage image;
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

                if (s_images.Count >= MaxCacheEntries && !s_images.ContainsKey(source))
                {
                    foreach (var key in s_images.Where(entry => !entry.Value.TryGetTarget(out _)).Select(entry => entry.Key).ToArray())
                        s_images.Remove(key);
                    if (s_images.Count >= MaxCacheEntries)
                        s_images.Remove(s_images.Keys.First());
                }

                s_images[source] = new WeakReference<IImage>(image);
                return image;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[ImageSourceValueConverter] Could not load '{source}': {ex}");
                return null;
            }
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Image source conversion is one-way.");
}
