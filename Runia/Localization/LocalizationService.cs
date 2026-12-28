using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace Runia.Localization;

public sealed record LanguageOption(string CultureName, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class LocalizationService : INotifyPropertyChanged
{
    private static readonly ResourceManager s_resources = new("Runia.Localization.Strings", typeof(LocalizationService).Assembly);
    private static readonly LanguageOption[] s_languages =
    [
        new("ru-RU", "Русский"),
        new("en-US", "English")
    ];

    private CultureInfo _culture;

    public static LocalizationService Instance { get; } = new();
    public static IReadOnlyList<LanguageOption> Languages { get; } = Array.AsReadOnly(s_languages);

    public event PropertyChangedEventHandler? PropertyChanged;

    public int LanguageVersion { get; private set; }
    public LanguageOption CurrentLanguage => s_languages.Single(language => language.CultureName == _culture.Name);

    private LocalizationService()
    {
        var savedCultureName = Runia.Properties.Settings.Default.Language;
        var language = s_languages.FirstOrDefault(option => option.CultureName == savedCultureName) ?? s_languages[0];
        _culture = CultureInfo.GetCultureInfo(language.CultureName);
        ApplyCulture();
    }

    public static void Initialize() => _ = Instance;

    public string GetString(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return s_resources.GetString(key, _culture)
            ?? throw new InvalidOperationException($"Localization resource '{key}' is missing for culture '{_culture.Name}'.");
    }

    public string Format(string key, params object?[] arguments) =>
        string.Format(_culture, GetString(key), arguments);

    public void SetLanguage(string cultureName)
    {
        var language = s_languages.FirstOrDefault(option => option.CultureName == cultureName)
            ?? throw new ArgumentOutOfRangeException(nameof(cultureName), cultureName, "Unsupported language.");
        var culture = CultureInfo.GetCultureInfo(language.CultureName);
        if (_culture.Name == culture.Name)
            return;

        Runia.Properties.Settings.Default.Language = language.CultureName;
        Runia.Properties.Settings.Default.Save();
        _culture = culture;
        ApplyCulture();
        LanguageVersion++;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LanguageVersion)));
    }

    private void ApplyCulture()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _culture;
        CultureInfo.DefaultThreadCurrentCulture = _culture;
        CultureInfo.DefaultThreadCurrentUICulture = _culture;
    }
}
