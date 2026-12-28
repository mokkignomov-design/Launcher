using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Runia.Services.Auth;
using Runia.Services.Common;
using Runia.Services.Core.Infrastructure.Configuration;
using Runia.Services.Core.Infrastructure.Persistence;
using Runia.Services.Core.Launcher;
using Runia.Services.Core.Navigation;
using Runia.Services.Core.Infrastructure.Network;
using Runia.Services.Installers;
using System.IO;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Runia.Services.Core.Infrastructure.Logging;
using Runia.ViewModels.Main;
using Runia.ViewModels.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Runia.Services.Core.Infrastructure.Network.Clients;
using Runia.Localization;
using Velopack;
using Velopack.Sources;

namespace Runia
{
    public partial class App : Application
    {
        public static IServiceProvider Services { get; private set; } = null!;
        private IHost? _host;
        private readonly TaskCompletionSource<bool> _launcherStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Runia.Ui.Windows.UpdateStatusWindow? _updateStatusWindow;

        public override void Initialize()
        {
            LocalizationService.Initialize();
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            base.OnFrameworkInitializationCompleted();
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Exit += (_, _) => StopHost();
            }

            VelopackApp.Build().Run();
            _ = StartAsync();
        }

        private async Task StartAsync()
        {
            _host = Host.CreateDefaultBuilder()
                .ConfigureServices((context, services) =>
                {
                    // --- 1. БАЗОВАЯ ИНФРАСТРУКТУРА ---
                    services.AddSingleton<IAppConfig, DefaultAppConfig>();
                    services.AddSingleton<IDialogService, DialogService>();
                    services.AddSingleton<INavigationService, NavigationService>();
                    services.AddSingleton<Runia.Services.Core.Infrastructure.ILocalDataService, Runia.Services.Core.Infrastructure.LocalDataService>();

                    services.AddSingleton<ITokenStore>(sp =>
                    {
                        var cfg = sp.GetRequiredService<IAppConfig>();
                        var logger = sp.GetRequiredService<ILogger<SecureTokenStore>>();
                        return new SecureTokenStore(cfg.GameRootPath, logger);
                    });

                    services.AddTransient<JwtHandler>();

                    services.AddHttpClient("Api")
                        .ConfigurePrimaryHttpMessageHandler(CreateApiHttpHandler);
                    services.AddHttpClient("SkinClient", (sp, c) =>
                    {
                        var cfg = sp.GetRequiredService<IAppConfig>();
                        c.BaseAddress = new Uri(cfg.ApiBaseUrl);
                        c.Timeout = TimeSpan.FromSeconds(60);
                    })
                    .ConfigurePrimaryHttpMessageHandler(CreateApiHttpHandler)
                    .AddHttpMessageHandler<JwtHandler>();
                    services.AddHttpClient("SkinDownloadClient", (sp, c) =>
                    {
                        var cfg = sp.GetRequiredService<IAppConfig>();
                        c.BaseAddress = new Uri(cfg.ApiBaseUrl);
                        c.Timeout = TimeSpan.FromSeconds(15);
                    })
                    .ConfigurePrimaryHttpMessageHandler(CreateApiHttpHandler);
                    services.AddHttpClient<BaseApiService>((sp, c) =>
                    {
                        var cfg = sp.GetRequiredService<IAppConfig>();
                        c.BaseAddress = new Uri(cfg.ApiBaseUrl);
                        c.Timeout = TimeSpan.FromSeconds(15);
                    })
                    .ConfigurePrimaryHttpMessageHandler(CreateApiHttpHandler)
                    .AddHttpMessageHandler<JwtHandler>();

                    // --- РЕГИСТРАЦИЯ NETWORK КЛИЕНТОВ ---
                    services.AddSingleton<ServerClient>();
                    services.AddSingleton<NewsClient>(sp =>
                    {
                        var apiService = sp.GetRequiredService<BaseApiService>();
                        var localData = sp.GetService<Runia.Services.Core.Infrastructure.ILocalDataService>();
                        return new NewsClient(apiService, localData);
                    });
                    services.AddSingleton<UserClient>(sp =>
                    {
                        var api = sp.GetRequiredService<BaseApiService>();
                        var tokenStore = sp.GetRequiredService<Runia.Services.Core.Infrastructure.Network.ITokenStore>();
                        var auth = sp.GetRequiredService<AuthService>();
                        return new UserClient(api, tokenStore, auth);
                    });
                    services.AddSingleton<SessionClient>(sp =>
                    {
                        var api = sp.GetRequiredService<BaseApiService>();
                        return new SessionClient(api);
                    });
                    services.AddSingleton<AuthClient>();
                    services.AddSingleton<ImageManager>();
                    services.AddSingleton<ISkinService, SkinService>();

                    // --- 2. ОСНОВНЫЕ СЕРВИСЫ ---
                    services.AddSingleton<AuthService>();
                    services.AddSingleton<VersionsManager>();
                    services.AddSingleton<DataManager>();
                    services.AddSingleton<LauncherService>();
                    services.AddSingleton<ModPackManager>();
                    services.AddSingleton<Runia.Services.Installers.JavaManager>();
                    services.AddSingleton<Runia.Services.Installers.ForgeManager>();

                    // --- 3. Вспомогательные регистрации ---
                    services.AddHttpClient("ImageClient", c => c.Timeout = TimeSpan.FromSeconds(30))
                        .ConfigurePrimaryHttpMessageHandler(CreateApiHttpHandler);
                    services.AddSingleton<Runia.Services.Core.Infrastructure.Network.IImageDownloader, Runia.Services.Core.Infrastructure.Network.ImageDownloader>();
                    services.AddSingleton<IImageProvider, ImageProvider>();

                    // Register file logger provider to capture logs into log.txt at app root
                    var logPath = Path.Combine(AppContext.BaseDirectory, "log.txt");
                    var fileLoggerProvider = new FileLoggerProvider(logPath);
                    services.AddSingleton<ILoggerProvider>(sp => fileLoggerProvider);

                    // ViewModels
                    services.AddSingleton<HomeViewModel>();
                    services.AddTransient<NewsDetailsViewModel>();
                    services.AddTransient<LoginWindowViewModel>();
                    services.AddSingleton<MainWindowViewModel>();

                    // Auth flow ViewModels
                    services.AddTransient<Runia.ViewModels.Auth.LoginViewModel>();
                    services.AddTransient<Runia.ViewModels.Auth.RegisterViewModel>();
                    services.AddTransient<Runia.ViewModels.Auth.ForgotPasswordViewModel>();
                    services.AddTransient<Runia.ViewModels.Auth.ResetPasswordViewModel>();
                    services.AddTransient<Runia.ViewModels.Auth.ConfirmEmailViewModel>();

                    // Main ViewModels
                    services.AddTransient<Runia.ViewModels.Main.ServerDetailsViewModel>();
                    services.AddSingleton<Runia.ViewModels.Main.ServerViewModel>();
                    services.AddTransient<Runia.ViewModels.Main.SettingsViewModel>();
                    services.AddTransient<Runia.ViewModels.Main.SidebarViewModel>();
                    services.AddSingleton<Runia.ViewModels.Main.UserViewModel>();
                    services.AddTransient<Runia.ViewModels.Main.SecurityUserViewModel>();
                    services.AddTransient<Runia.ViewModels.Main.PaymentHistoryUserViewModel>();

                    // Pages
                    services.AddSingleton<Runia.Ui.PagesMain.HomePage>();
                    services.AddSingleton<Runia.Ui.PagesMain.ServerPage>();
                    services.AddSingleton<Runia.Ui.PagesMain.SettingsPage>();
                    services.AddSingleton<Runia.Ui.PagesMain.UserPage>();
                    services.AddSingleton<Runia.Ui.PagesMain.NewsDetailsPage>();
                    services.AddSingleton<Runia.Ui.PagesMain.ServerDetailsPage>();
                    services.AddSingleton<Runia.Ui.PagesMain.SideBarPage>();

                    services.AddSingleton<Runia.Ui.PagesUser.LoginPage>();
                    services.AddSingleton<Runia.Ui.PagesUser.ForgotPasswordPage>();
                    services.AddSingleton<Runia.Ui.PagesUser.ConfirmEmailPage>();
                    services.AddSingleton<Runia.Ui.PagesUser.RegisterPage>();
                    services.AddSingleton<Runia.Ui.PagesUser.ResetPasswordPage>();

                    // Windows
                    services.AddTransient<Runia.Ui.Windows.LoginWindow>();
                    services.AddTransient<Runia.Ui.Windows.MainWindow>();
                })
                .Build();

            _host.Start();
            Services = _host.Services;

            Runia.Services.Common.ThemeManager.Initialize();

            // Проверка обновлений идет параллельно запуску лаунчера.
            _ = CheckForUpdatesAsync();

            try
            {
                var auth = Services.GetRequiredService<AuthService>();
                var dialog = Services.GetRequiredService<IDialogService>();

                var loadResult = await auth.LoadAndRefreshTokensAsync().ConfigureAwait(false);
                if (loadResult == AuthResult.Success)
                {
                    var refreshed = await auth.RefreshTokenAsync().ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (refreshed)
                        {
                            dialog.ShowMainWindow();
                        }
                        else if (auth.LastRefreshError is NetworkError.Timeout or NetworkError.NetworkUnavailable)
                        {
                            Debug.WriteLine("[App] Refresh token unavailable due to network failure; keeping the stored session in offline mode.");
                            dialog.ShowMainWindow();
                        }
                        else
                        {
                            dialog.ShowLoginWindow();
                        }
                        MarkLauncherStarted();
                    });
                }
                else
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        dialog.ShowLoginWindow();
                        MarkLauncherStarted();
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[App] Auto-login failed: {ex}");
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var loginWindow = Services.GetRequiredService<Runia.Ui.Windows.LoginWindow>();
                    loginWindow.DataContext = Services.GetRequiredService<LoginWindowViewModel>();
                    loginWindow.Show();
                    MarkLauncherStarted();
                });
            }
        }

        private void MarkLauncherStarted()
        {
            _launcherStarted.TrySetResult(true);
        }

        private void SetUpdateStatus(string? status)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => SetUpdateStatus(status));
                return;
            }

            if (status is null)
            {
                _updateStatusWindow?.Close();
                _updateStatusWindow = null;
                return;
            }

            _updateStatusWindow ??= new Runia.Ui.Windows.UpdateStatusWindow();
            _updateStatusWindow.SetStatus(status);
            if (!_updateStatusWindow.IsVisible)
            {
                _updateStatusWindow.Show();
            }
        }

        /// <summary>
        /// Проверяет обновления в фоне, не задерживая показ окна лаунчера.
        /// </summary>
        private async Task CheckForUpdatesAsync()
        {
            try
            {
                var source = new GithubSource("https://github.com/mokkignomov-design/Launcher", null, false);
                var mgr = new UpdateManager(source);
                if (!mgr.IsInstalled)
                {
                    Debug.WriteLine("[App] Velopack: пропускаем проверку обновлений — приложение запущено вне установленной сборки.");
                    return;
                }

                Debug.WriteLine("[App] Velopack: Проверка обновлений на GitHub...");
                var newVersion = await mgr.CheckForUpdatesAsync();

                if (newVersion is null)
                {
                    Debug.WriteLine("[App] Velopack: Установлена актуальная версия.");
                    return;
                }

                Debug.WriteLine($"[App] Velopack: Найдена новая версия {newVersion.TargetFullRelease.Version}.");
                await _launcherStarted.Task;

                if (!Runia.Properties.Settings.Default.AutoUpdate)
                {
                    var dialogTask = await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        var owner = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
                            .FirstOrDefault(window => window.IsActive);
                        var prompt = new Runia.Ui.Windows.UpdatePromptWindow(newVersion.TargetFullRelease.Version.ToString());
                        return prompt.ShowDialog<bool>(owner!);
                    });
                    var shouldUpdate = dialogTask;

                    if (!shouldUpdate)
                    {
                        Debug.WriteLine("[App] Velopack: Пользователь отложил обновление.");
                        return;
                    }
                }

                SetUpdateStatus("Загружаем обновление...");
                await mgr.DownloadUpdatesAsync(newVersion);

                Debug.WriteLine("[App] Velopack: Обновление скачано. Перезапуск через 3 секунды...");
                SetUpdateStatus("Обновление готово. Лаунчер перезапустится через 3 секунды...");
                await Task.Delay(TimeSpan.FromSeconds(3));
                mgr.ApplyUpdatesAndRestart(newVersion);
            }
            catch (HttpRequestException ex)
            {
                SetUpdateStatus(null);
                Debug.WriteLine($"[App] Velopack: проверка обновлений недоступна из-за ошибки сети: {ex}");
            }
            catch (Exception ex)
            {
                SetUpdateStatus(null);
                Debug.WriteLine($"[App] Velopack Update Error: {ex}");
            }
        }

        private static SocketsHttpHandler CreateApiHttpHandler()
        {
            var useProxy = !string.Equals(
                Environment.GetEnvironmentVariable("RUNIA_API_USE_PROXY"),
                "false",
                StringComparison.OrdinalIgnoreCase);

            Debug.WriteLine($"[API] System proxy {(useProxy ? "enabled" : "disabled; using direct connection")}. Set RUNIA_API_USE_PROXY=false to bypass it.");
            return new SocketsHttpHandler { UseProxy = useProxy };
        }

        private void StopHost()
        {
            if (_host == null)
                return;

            _host.StopAsync().GetAwaiter().GetResult();
            _host.Dispose();
            _host = null;
        }
    }
}