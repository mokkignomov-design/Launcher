using System;

namespace Runia.Services.Common;

public enum SkinRenderQuality
{
    Performance,
    Detailed,
    Gpu
}

public static class SkinRenderSettings
{
    public const string PerformanceLabel = "Производительный";
    public const string DetailedLabel = "Детальный";
    public const string GpuLabel = "Аппаратный (OpenGL)";

    private static SkinRenderQuality _current = ReadSavedQuality();
    private static bool _enableFxaa = Runia.Properties.Settings.Default.EnableSkinFxaa;
    private static bool _enableSsaa = Runia.Properties.Settings.Default.EnableSkinSsaa;

    public static event EventHandler? QualityChanged;

    public static SkinRenderQuality Current => _current;
    public static bool EnableFxaa => _enableFxaa;
    public static bool EnableSsaa => _enableSsaa;

    public static string CurrentLabel => GetLabel(_current);

    public static string GetLabel(SkinRenderQuality quality) => quality switch
    {
        SkinRenderQuality.Performance => PerformanceLabel,
        SkinRenderQuality.Detailed => DetailedLabel,
        SkinRenderQuality.Gpu => GpuLabel,
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, "Unknown skin rendering quality.")
    };

    public static SkinRenderQuality ParseLabel(string label) => label switch
    {
        PerformanceLabel => SkinRenderQuality.Performance,
        DetailedLabel => SkinRenderQuality.Detailed,
        GpuLabel => SkinRenderQuality.Gpu,
        _ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown skin rendering quality.")
    };

    public static void SetFxaa(bool enabled)
    {
        if (_enableFxaa == enabled)
            return;

        _enableFxaa = enabled;
        Runia.Properties.Settings.Default.EnableSkinFxaa = enabled;
        Runia.Properties.Settings.Default.Save();
        QualityChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void SetSsaa(bool enabled)
    {
        if (_enableSsaa == enabled)
            return;

        _enableSsaa = enabled;
        Runia.Properties.Settings.Default.EnableSkinSsaa = enabled;
        Runia.Properties.Settings.Default.Save();
        QualityChanged?.Invoke(null, EventArgs.Empty);
    }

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
