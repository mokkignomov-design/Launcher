using Runia.Localization;
using Runia.ViewModels.Main;
using Xunit;

namespace Runia.Tests.Tests;

[Collection(nameof(AvaloniaHeadlessCollection))]
public class SettingsLocalizationTests
{
    [Fact]
    public void SwitchingLanguageKeepsSkinRenderSelectionStable()
    {
        var viewModel = new SettingsViewModel();
        var originalLanguage = viewModel.SelectedLanguage;
        var originalQuality = Assert.IsType<SkinRenderModeOption>(viewModel.SelectedSkinRenderMode).Quality;

        try
        {
            foreach (var language in viewModel.Languages)
            {
                viewModel.SelectedLanguage = language;
                var selectedMode = Assert.IsType<SkinRenderModeOption>(viewModel.SelectedSkinRenderMode);

                Assert.Equal(originalQuality, selectedMode.Quality);
                Assert.Contains(selectedMode, viewModel.SkinRenderModes);
            }
        }
        finally
        {
            viewModel.SelectedLanguage = originalLanguage;
        }
    }

    [Fact]
    public void ExpandedScreensHaveEnglishAndRussianLabels()
    {
        var localization = LocalizationService.Instance;
        var originalLanguage = localization.CurrentLanguage;
        var labels = new (string Key, string Russian, string English)[]
        {
            ("Profile_Title", "Личный кабинет", "Profile"),
            ("Security_AccountData", "ДАННЫЕ АККАУНТА", "ACCOUNT DETAILS"),
            ("Security_ResetCodeRequired", "Введите код из письма.", "Enter the code from the email."),
            ("Servers_OnlineLabel", "Онлайн:", "Online:"),
            ("Launcher_Started", "ИГРА ЗАПУЩЕНА", "GAME STARTED")
        };

        try
        {
            localization.SetLanguage("en-US");
            foreach (var (key, _, english) in labels)
                Assert.Equal(english, localization.GetString(key));

            localization.SetLanguage("ru-RU");
            foreach (var (key, russian, _) in labels)
                Assert.Equal(russian, localization.GetString(key));
        }
        finally
        {
            localization.SetLanguage(originalLanguage.CultureName);
        }
    }
}
