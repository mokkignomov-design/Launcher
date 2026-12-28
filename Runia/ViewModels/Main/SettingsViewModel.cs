using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runia.Services.Common;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Runia.ViewModels.Main
{
    /// <summary>
    /// SettingsViewModel управляет настройками приложения и проверкой обновлений.
    /// </summary>
    public partial class SettingsViewModel(IDialogService dialog) : ObservableObject
    {
        private readonly IDialogService _dialog = dialog;
        private static readonly string UpdaterPath = Path.Combine(AppContext.BaseDirectory, "Updater.exe");
        private const string GitHubApiUrl = "https://api.github.com/repos/mokkignomov-design/Launcher/releases/latest";

        [ObservableProperty] private bool isDarkMode = ThemeManager.IsDarkTheme(Runia.Properties.Settings.Default.LastTheme);
        private string _selectedThemePalette = ThemeManager.GetPaletteName(Runia.Properties.Settings.Default.LastTheme);
        public string SelectedThemePalette
        {
            get => _selectedThemePalette;
            set
            {
                if (SetProperty(ref _selectedThemePalette, value))
                {
                    ApplySelectedTheme();
                    OnPropertyChanged(nameof(ThemeHintText));
                }
            }
        }
        [ObservableProperty] private string skinRenderMode = SkinRenderSettings.CurrentLabel;
        [ObservableProperty] private bool enableSkinFxaa = SkinRenderSettings.EnableFxaa;
        [ObservableProperty] private bool enableSkinSsaa = SkinRenderSettings.EnableSsaa;
        [ObservableProperty] private bool showConsole = Runia.Properties.Settings.Default.ShowConsole;
        public string[] SkinRenderModes { get; } = [SkinRenderSettings.PerformanceLabel, SkinRenderSettings.DetailedLabel, SkinRenderSettings.GpuLabel];
        public string[] ThemePalettes { get; } = ThemeManager.PaletteNames;
        public static string SkinRenderHint => SkinRenderSettings.Current switch
        {
            SkinRenderQuality.Performance => "Снижает нагрузку на процессор",
            SkinRenderQuality.Gpu => "Аппаратный OpenGL-рендеринг с CPU fallback",
            _ => "Более чёткая модель, выше нагрузка на процессор"
        };
        [ObservableProperty] private bool isFullscreen = Runia.Properties.Settings.Default.IsFullscreen;
        [ObservableProperty] private bool autoClose = Runia.Properties.Settings.Default.AutoCloseLauncher;
        [ObservableProperty] private int ramAmount = Runia.Properties.Settings.Default.RamAmount;
        [ObservableProperty] private string jvmArgs = Runia.Properties.Settings.Default.JvmArguments;
        [ObservableProperty] private string gamePath = Runia.Properties.Settings.Default.GameRootPath;

        // Версия и обновления
        [ObservableProperty] private string currentVersion = GetVersion();
        [ObservableProperty] private string latestVersion = "Не проверено";
        [ObservableProperty] private bool isCheckingUpdates = false;
        [ObservableProperty] private bool updateAvailable = false;
        [ObservableProperty] private bool autoUpdate = Runia.Properties.Settings.Default.AutoUpdate;

        public SettingsViewModel() : this(null!) { }

        partial void OnIsDarkModeChanged(bool value)
        {
            ApplySelectedTheme();
            OnPropertyChanged(nameof(ThemeModeText));
            OnPropertyChanged(nameof(ThemeHintText));
        }

        partial void OnEnableSkinFxaaChanged(bool value) => SkinRenderSettings.SetFxaa(value);
        partial void OnEnableSkinSsaaChanged(bool value) => SkinRenderSettings.SetSsaa(value);

        partial void OnSkinRenderModeChanged(string value)
        {
            SkinRenderSettings.Set(SkinRenderSettings.ParseLabel(value));
            OnPropertyChanged(nameof(SkinRenderHint));
        }

        partial void OnShowConsoleChanged(bool value) { Runia.Properties.Settings.Default.ShowConsole = value; Save(); }
        partial void OnIsFullscreenChanged(bool value) { Runia.Properties.Settings.Default.IsFullscreen = value; Save(); }
        partial void OnAutoCloseChanged(bool value) { Runia.Properties.Settings.Default.AutoCloseLauncher = value; Save(); }
        partial void OnRamAmountChanged(int value) { Runia.Properties.Settings.Default.RamAmount = value; Save(); }
        partial void OnJvmArgsChanged(string value) { Runia.Properties.Settings.Default.JvmArguments = value; Save(); }
        partial void OnAutoUpdateChanged(bool value)
        {
            Runia.Properties.Settings.Default.AutoUpdate = value;
            Save();
        }

        public string ThemeModeText => IsDarkMode ? "Тёмная тема" : "Светлая тема";
        public string ThemeHintText => $"Палитра: {SelectedThemePalette}";

        private void ApplySelectedTheme() =>
            ThemeManager.ApplyTheme(ThemeManager.GetThemeName(SelectedThemePalette, IsDarkMode));

        [RelayCommand]
        private async Task BrowsePath()
        {
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                ?? throw new InvalidOperationException("The launcher window is not available.");
            var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Выберите папку для файлов игры",
                AllowMultiple = false
            });

            if (folders.Count == 0)
                return;

            GamePath = folders[0].Path.LocalPath;
            Runia.Properties.Settings.Default.GameRootPath = GamePath;
            Save();
        }

        /// <summary>
        /// Проверяет обновления на GitHub
        /// </summary>
        [RelayCommand]
        private async Task CheckForUpdates()
        {
            IsCheckingUpdates = true;
            LatestVersion = "Проверка...";
            try
            {
                using var httpClient = new HttpClient();
                httpClient.DefaultRequestHeaders.Add("User-Agent", "Runia-Launcher");

                var response = await httpClient.GetAsync(GitHubApiUrl);
                if (!response.IsSuccessStatusCode)
                {
                    LatestVersion = "Ошибка проверки";
                    return;
                }

                var content = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(content);
                var root = doc.RootElement;

                var tagName = root.GetProperty("tag_name").GetString();
                var version = tagName?.TrimStart('v') ?? "неизвестно";

                LatestVersion = version;
                UpdateAvailable = CompareVersions(CurrentVersion, version) < 0;
            }
            catch (Exception ex)
            {
                LatestVersion = "Ошибка: " + ex.Message;
            }
            finally
            {
                IsCheckingUpdates = false;
            }
        }

        /// <summary>
        /// Запускает апдейтер для обновления лаунчера
        /// </summary>
        [RelayCommand]
        private async Task UpdateLauncher()
        {
            if (!File.Exists(UpdaterPath))
            {
                _dialog.ShowError("Updater.exe не найден!", "Ошибка обновления");
                return;
            }

            try
            {
                var processInfo = new ProcessStartInfo
                {
                    FileName = UpdaterPath,
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    Arguments = "apply"
                };

                Process.Start(processInfo);

                await Task.Delay(1000);
                (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
            }
            catch (Exception ex)
            {
                _dialog.ShowError($"Ошибка при запуске обновления: {ex.Message}", "Ошибка");
            }
        }

        private static string GetVersion()
        {
            try
            {
                var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return version?.ToString(3) ?? "1.0.0";
            }
            catch
            {
                return "1.0.0";
            }
        }

        private static int CompareVersions(string v1, string v2)
        {
            var parts1 = v1.Split('.').Select(p => int.TryParse(p, out var result) ? result : 0).ToArray();
            var parts2 = v2.Split('.').Select(p => int.TryParse(p, out var result) ? result : 0).ToArray();

            for (int i = 0; i < Math.Max(parts1.Length, parts2.Length); i++)
            {
                int p1 = i < parts1.Length ? parts1[i] : 0;
                int p2 = i < parts2.Length ? parts2[i] : 0;

                if (p1 < p2) return -1;
                if (p1 > p2) return 1;
            }

            return 0;
        }

        private static void Save() => Runia.Properties.Settings.Default.Save();
    }
}
