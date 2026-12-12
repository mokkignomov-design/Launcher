using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace Runia.Services.Common
{
    public static class ThemeManager
    {
        public static void ApplyTheme(string themeName)
        {
            if (themeName is not ("Dark" or "Light"))
                throw new ArgumentOutOfRangeException(nameof(themeName), themeName, "Theme must be Dark or Light.");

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

            app.RequestedThemeVariant = themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            dictionaries.Insert(Math.Min(insertionIndex, dictionaries.Count), new ResourceInclude(new Uri("avares://Runia/"))
            {
                Source = new Uri($"avares://Runia/assets/Resources/{themeName}Theme.axaml")
            });

            Properties.Settings.Default.LastTheme = themeName;
            Properties.Settings.Default.Save();
        }

        public static void Initialize()
        {
            var lastTheme = Properties.Settings.Default.LastTheme;
            ApplyTheme(string.IsNullOrWhiteSpace(lastTheme) ? "Dark" : lastTheme);
        }

        private static bool IsThemeDictionary(Uri? source)
        {
            var path = source?.OriginalString;
            return path?.EndsWith("DarkTheme.axaml", StringComparison.OrdinalIgnoreCase) == true ||
                   path?.EndsWith("LightTheme.axaml", StringComparison.OrdinalIgnoreCase) == true;
        }
    }
}