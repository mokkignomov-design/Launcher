using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System.Collections.Generic;
using System.Linq;

namespace Runia.Services.Common
{
    public static class ThemeManager
    {
        private static readonly Dictionary<string, string> ThemeFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Light"] = "LightTheme.axaml",
            ["Dark"] = "DarkTheme.axaml",
            ["DeepDiveLight"] = "DeepDiveLightTheme.axaml",
            ["DeepDiveDark"] = "DeepDiveDarkTheme.axaml",
            ["SakuraMistLight"] = "SakuraMistLightTheme.axaml",
            ["SakuraMistDark"] = "SakuraMistDarkTheme.axaml",
            ["CitrusDreamLight"] = "CitrusDreamLightTheme.axaml",
            ["CitrusDreamDark"] = "CitrusDreamDarkTheme.axaml"
        };

        public static string[] PaletteNames => ["Runia", "Deep Dive", "Sakura Mist", "Citrus Dream"];

        public static string GetPaletteName(string? themeName)
        {
            if (themeName?.StartsWith("DeepDive", StringComparison.OrdinalIgnoreCase) == true)
                return "Deep Dive";
            if (themeName?.StartsWith("SakuraMist", StringComparison.OrdinalIgnoreCase) == true)
                return "Sakura Mist";
            if (themeName?.StartsWith("CitrusDream", StringComparison.OrdinalIgnoreCase) == true)
                return "Citrus Dream";

            return "Runia";
        }

        public static bool IsDarkTheme(string? themeName) =>
            string.IsNullOrWhiteSpace(themeName)
            || themeName.EndsWith("Dark", StringComparison.OrdinalIgnoreCase);

        public static string GetThemeName(string paletteName, bool isDark)
        {
            var suffix = isDark ? "Dark" : "Light";
            return paletteName switch
            {
                "Runia" => suffix,
                "Deep Dive" => $"DeepDive{suffix}",
                "Sakura Mist" => $"SakuraMist{suffix}",
                "Citrus Dream" => $"CitrusDream{suffix}",
                _ => throw new ArgumentOutOfRangeException(nameof(paletteName), paletteName, "Unknown theme palette.")
            };
        }

        public static void ApplyTheme(string themeName)
        {
            if (!ThemeFiles.TryGetValue(themeName, out var themeFile))
                throw new ArgumentOutOfRangeException(nameof(themeName), themeName, "Unknown theme.");

            var app = Application.Current ?? throw new InvalidOperationException("Avalonia application is not initialized.");
            var dictionaries = app.Resources.MergedDictionaries;
            var insertionIndex = dictionaries.Count;

            for (var index = dictionaries.Count - 1; index >= 0; index--)
            {
                if (dictionaries[index] is not ResourceInclude include ||
                    !IsThemeDictionary(include.Source))
                {
                    continue;
                }

                insertionIndex = index;
                dictionaries.RemoveAt(index);
            }

            var isDark = IsDarkTheme(themeName);
            app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
            ApplyFluentAccents(app, GetPaletteName(themeName));
            dictionaries.Insert(Math.Min(insertionIndex, dictionaries.Count), new ResourceInclude(new Uri("avares://Runia/"))
            {
                Source = new Uri($"avares://Runia/assets/Resources/{themeFile}")
            });

            Properties.Settings.Default.LastTheme = themeName;
            Properties.Settings.Default.Save();
        }

        public static void Initialize()
        {
            var lastTheme = Properties.Settings.Default.LastTheme;
            if (string.IsNullOrWhiteSpace(lastTheme) || !ThemeFiles.ContainsKey(lastTheme))
                lastTheme = "Dark";

            ApplyTheme(lastTheme);
        }

        private static void ApplyFluentAccents(Application app, string paletteName)
        {
            var fluentTheme = app.Styles.OfType<FluentTheme>().FirstOrDefault();
            if (fluentTheme is null)
                return;

            var (lightAccent, darkAccent) = paletteName switch
            {
                "Deep Dive" => ("#0EA5E9", "#38BDF8"),
                "Sakura Mist" => ("#FB7185", "#F9A8D4"),
                "Citrus Dream" => ("#FF7A1A", "#FFB300"),
                _ => ("#DA9EA8", "#E4BCD6")
            };

            if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Light, out var lightPalette))
            {
                lightPalette.Accent = Color.Parse(lightAccent);
            }

            if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Dark, out var darkPalette))
            {
                darkPalette.Accent = Color.Parse(darkAccent);
            }
        }

        private static bool IsThemeDictionary(Uri? source)
        {
            var path = source?.OriginalString;
            return ThemeFiles.Values.Any(file => path?.EndsWith(file, StringComparison.OrdinalIgnoreCase) == true);
        }
    }
}