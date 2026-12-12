using System;

namespace Runia.Services.Common;

public enum SkinRenderQuality
{
    Performance,
    Detailed
}

public static class SkinRenderSettings
{
    public const string PerformanceLabel = "Производительный";
    public const string DetailedLabel = "Детальный";

    private static SkinRenderQuality _current = ReadSavedQuality();

    public static event EventHandler? QualityChanged;

    public static SkinRenderQuality Current => _current;

    public static string CurrentLabel => GetLabel(_current);

    public static string GetLabel(SkinRenderQuality quality) => quality switch
    {
        SkinRenderQuality.Performance => PerformanceLabel,
        SkinRenderQuality.Detailed => DetailedLabel,
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, "Unknown skin rendering quality.")
    };

    public static SkinRenderQuality ParseLabel(string label) => label switch
    {
        PerformanceLabel => SkinRenderQuality.Performance,
        DetailedLabel => SkinRenderQuality.Detailed,
        _ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown skin rendering quality.")
    };

    public static void Set(SkinRenderQuality quality)
    {
        if (!Enum.IsDefined(quality))
            throw new ArgumentOutOfRangeException(nameof(quality), quality, "Unknown skin rendering quality.");

        if (_current == quality)
            return;

        _current = quality;
        Runia.Properties.Settings.Default.SkinRenderMode = quality.ToString();
        Runia.Properties.Settings.Default.Save();
        QualityChanged?.Invoke(null, EventArgs.Empty);
    }

    private static SkinRenderQuality ReadSavedQuality() =>
        Enum.TryParse(Runia.Properties.Settings.Default.SkinRenderMode, out SkinRenderQuality quality) && Enum.IsDefined(quality)
            ? quality
            : SkinRenderQuality.Detailed;
}
