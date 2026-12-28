using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Runia.Domain.Models;
using Runia.Ui.Pages.Profile;
using Runia.Ui.PagesMain;
using Runia.Ui.PagesUser;
using Runia.Ui.Pages.Controls;
using Runia.Ui.Windows;
using Runia.ViewModels.Main;
using Xunit;

namespace Runia.Tests.Tests;

[Collection(nameof(AvaloniaHeadlessCollection))]
public class LoginAndLoadingOverlayHeadlessTests
{
    private const string ChildProcessVariable = "RUNIA_LOGIN_OVERLAY_HEADLESS_CHILD";

    [Fact]
    public void LoginContentIsCenteredAndLoadingOverlayAvoidsButtonsAcrossViews()
    {
        if (Environment.GetEnvironmentVariable(ChildProcessVariable) != "1")
        {
            RunIsolated();
            return;
        }

        AppBuilder.Configure<HomePageHeadlessTests.TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        CheckLoginButtonAlignment();
        CheckOverlayAcrossViews();
    }

    private static void CheckLoginButtonAlignment()
    {
        var window = new LoginWindow { Width = 860, Height = 520, DataContext = new ShellModel() };
        try
        {
            window.FindControl<ContentControl>("LoginContentHost")!.Content = new LoginPage
            {
                DataContext = new LoginModel()
            };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                control => control.Classes.Contains("LoginPrimaryButton"));
            var label = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Войти в аккаунт");
            Assert.Equal(HorizontalAlignment.Center, button.HorizontalContentAlignment);
            Assert.Equal(VerticalAlignment.Center, button.VerticalContentAlignment);

            var buttonOrigin = button.TranslatePoint(default, window)!.Value;
            var labelOrigin = label.TranslatePoint(default, window)!.Value;
            Assert.InRange(Math.Abs(labelOrigin.X + label.Bounds.Width / 2 - buttonOrigin.X - button.Bounds.Width / 2), 0, 0.5);
            Assert.InRange(Math.Abs(labelOrigin.Y + label.Bounds.Height / 2 - buttonOrigin.Y - button.Bounds.Height / 2), 0, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOverlayAcrossViews()
    {
        var window = new MainWindow { Width = 1200, Height = 700, DataContext = new ShellModel() };
        try
        {
            var contentHost = window.FindControl<ContentControl>("MainContentHost")!;
            window.FindControl<ContentControl>("SidebarHost")!.Content = new SideBarPage
            {
                DataContext = new SidebarModel()
            };
            contentHost.Content = new HomePage { DataContext = new HomeModel() };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            CheckOverlay(window, "home");
            contentHost.Content = new ServerPage { DataContext = new ServerModel() };
            CheckOverlay(window, "servers");
            contentHost.Content = new SettingsPage { DataContext = new SettingsModel() };
            CheckOverlay(window, "settings");

            var profileModel = new ProfileModel();
            var profile = new UserPage { DataContext = profileModel };
            contentHost.Content = profile;
            CheckOverlay(window, "profile-home");

            var tabs = profile.GetVisualDescendants().OfType<ComboBox>().Single(comboBox => comboBox.ItemCount == 3);
            var securityPage = Assert.Single(profile.GetVisualDescendants().OfType<SecurityUserPage>());
            var paymentPage = Assert.Single(profile.GetVisualDescendants().OfType<PaymentHistoryUserPage>());
            tabs.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(securityPage.IsVisible);
            CheckOverlay(window, "profile-security");

            tabs.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(paymentPage.IsVisible);
            CheckOverlay(window, "profile-payments");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOverlay(Window window, string viewName)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var overlay = Assert.Single(window.GetVisualDescendants().OfType<NotificationOverlay>());
        Assert.True(overlay.FindControl<Grid>("LoadingVisualRoot")!.IsVisible, $"Loading overlay was not visible on {viewName}.");
        Assert.False(overlay.IsHitTestVisible, $"Loading overlay intercepted input on {viewName}.");

        var toast = Assert.Single(overlay.GetVisualDescendants().OfType<Border>());
        var toastRect = GetVisibleBounds(toast, window);
        Assert.InRange(Math.Abs(window.Bounds.Width - 24 - toastRect.Right), 0, 1);
        Assert.InRange(Math.Abs(window.Bounds.Height - 24 - toastRect.Bottom), 0, 1);

        var overlappingButtons = window.GetVisualDescendants().OfType<Button>()
            .Where(IsVisibleInTree)
            .Where(button => Intersects(toastRect, GetVisibleBounds(button, window)))
            .ToArray();
        var visibleOverlappingButtons = overlappingButtons.Where(button => GetEffectiveOpacity(button) > 0.01).ToArray();
        Assert.True(visibleOverlappingButtons.Length == 0,
            $"Loading overlay overlaps visible buttons on {viewName}: {string.Join(", ", visibleOverlappingButtons.Select(button => button.Name ?? button.Content?.ToString() ?? button.GetType().Name))}.");
    }

    private static bool IsVisibleInTree(Control control) =>
        control.IsVisible && !control.GetVisualAncestors().OfType<Control>().Any(ancestor => !ancestor.IsVisible);

    private static double GetEffectiveOpacity(Control control) =>
        control.GetVisualAncestors().OfType<Control>().Aggregate(control.Opacity, (opacity, ancestor) => opacity * ancestor.Opacity);

    private static Rect GetVisibleBounds(Control control, Window window)
    {
        var origin = control.TranslatePoint(default, window)!.Value;
        var bounds = new Rect(origin, control.Bounds.Size);
        foreach (var ancestor in control.GetVisualAncestors().OfType<Control>().Where(control => control.ClipToBounds))
        {
            var ancestorOrigin = ancestor.TranslatePoint(default, window)!.Value;
            bounds = Intersect(bounds, new Rect(ancestorOrigin, ancestor.Bounds.Size));
        }

        return Intersect(bounds, new Rect(0, 0, window.Bounds.Width, window.Bounds.Height));
    }

    private static Rect Intersect(Rect first, Rect second)
    {
        var left = Math.Max(first.Left, second.Left);
        var top = Math.Max(first.Top, second.Top);
        var right = Math.Min(first.Right, second.Right);
        var bottom = Math.Min(first.Bottom, second.Bottom);
        return right <= left || bottom <= top ? default : new Rect(left, top, right - left, bottom - top);
    }

    private static bool Intersects(Rect first, Rect second) =>
        first.Width > 0 && first.Height > 0 && second.Width > 0 && second.Height > 0 &&
        first.Left < second.Right && first.Right > second.Left &&
        first.Top < second.Bottom && first.Bottom > second.Top;

    private static void RunIsolated()
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(typeof(LoginAndLoadingOverlayHeadlessTests).Assembly.Location);
        startInfo.ArgumentList.Add("-class");
        startInfo.ArgumentList.Add(typeof(LoginAndLoadingOverlayHeadlessTests).FullName!);
        startInfo.Environment[ChildProcessVariable] = "1";
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start headless test process.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("Headless UI test process did not finish in time.");
        }

        var standardOutput = output.GetAwaiter().GetResult();
        Assert.True(process.ExitCode == 0, $"Headless UI test failed:\n{standardOutput}\n{error.GetAwaiter().GetResult()}");
        Assert.Contains("Total: 1", standardOutput);
    }

    private sealed class ShellModel
    {
        public bool IsLaunching { get; } = true;
        public string CurrentStatus { get; } = "Загрузка…";
        public string CurrentFileName { get; } = "Подготовка тестовой сессии";
        public ICommand MinimizeCommand { get; } = new TestCommand();
        public ICommand CloseCommand { get; } = new TestCommand();
    }

    private sealed class LoginModel
    {
        public string Username { get; } = "smoke.user";
        public string Password { get; } = "fake-password";
        public bool RememberMe { get; } = true;
        public bool IsLoading { get; }
        public ICommand LoginCommand { get; } = new TestCommand();
        public ICommand ForgotPasswordCommand { get; } = new TestCommand();
        public ICommand RegisterCommand { get; } = new TestCommand();
    }

    private sealed class SidebarModel
    {
        public bool IsProfileSelected { get; } = true;
        public bool IsHomeSelected { get; }
        public bool IsServersSelected { get; }
        public bool IsSettingsSelected { get; }
        public ICommand GoProfileCommand { get; } = new TestCommand();
        public ICommand GoHomeCommand { get; } = new TestCommand();
        public ICommand GoServersCommand { get; } = new TestCommand();
        public ICommand GoSettingsCommand { get; } = new TestCommand();
        public ICommand LogoutCommand { get; } = new TestCommand();
    }

    private sealed class HomeModel
    {
        public ObservableCollection<NewsItem> NewsItems { get; } =
        [
            new() { Title = "Снежное убежище", Description = "Подборка идей для уютной базы.", Date = DateTimeOffset.UtcNow },
            new() { Title = "Новости Runia", Description = "Новые задания и места для исследования.", Date = DateTimeOffset.UtcNow.AddDays(-2) }
        ];
        public ICommand ViewNewsDetailsCommand { get; } = new TestCommand();
        public ICommand OpenUrlCommand { get; } = new TestCommand();
    }

    private sealed class ServerModel
    {
        public ObservableCollection<ServerPack> Servers { get; } =
        [
            new() { Title = "Лесной мир", ShortDesc = "Выживание с друзьями и задания.", Online = 42 },
            new() { Title = "Технический сезон", ShortDesc = "Автоматизация и исследования.", Online = 18 }
        ];
        public ICommand SelectServerCommand { get; } = new TestCommand();
        public ICommand JoinServerCommand { get; } = new TestCommand();
    }

    private sealed class SettingsModel
    {
        public string ThemeModeText { get; } = "Тёмная тема";
        public string ThemeHintText { get; } = "Палитра: DeepDive";
        public bool IsDarkMode { get; } = true;
        public string[] ThemePalettes { get; } = ["Default", "DeepDive", "SakuraMist", "CitrusDream"];
        public string SelectedThemePalette { get; } = "DeepDive";
        public string[] SkinRenderModes { get; } = ["Производительность", "Детализация", "GPU"];
        public string SkinRenderMode { get; } = "Детализация";
        public string SkinRenderHint { get; } = "Чёткая модель с умеренной нагрузкой";
        public bool EnableSkinSsaa { get; }
        public bool EnableSkinFxaa { get; }
        public bool IsFullscreen { get; }
        public string JvmArgs { get; } = "-Xmx4G -XX:+UseG1GC";
        public string GamePath { get; } = @"C:\Games\Runia-Smoke";
        public ICommand BrowsePathCommand { get; } = new TestCommand();
        public bool AutoUpdate { get; } = true;
        public string LatestVersion { get; } = "1.0.6";
        public bool IsCheckingUpdates { get; }
        public ICommand CheckForUpdatesCommand { get; } = new TestCommand();
        public int RamAmount { get; } = 6;
        public bool ShowConsole { get; }
        public bool AutoClose { get; }
    }

    private sealed class ProfileModel : INotifyPropertyChanged
    {
        private int _selectedTabIndex;
        public event PropertyChangedEventHandler? PropertyChanged;
        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set
            {
                if (_selectedTabIndex == value) return;
                _selectedTabIndex = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }
        }
        public bool IsHomeTabSelected => SelectedTabIndex == 0;
        public bool IsSecurityTabSelected => SelectedTabIndex == 1;
        public bool IsPaymentHistoryTabSelected => SelectedTabIndex == 2;
        public string Username { get; } = "SmokePlayer";
        public string PrimaryEmail { get; } = "smoke@example.test";
        public string RegDate { get; } = "28.12.2025";
        public string Balance { get; } = "250";
        public int PlayedHours { get; } = 128;
        public string Role { get; } = "Исследователь";
        public int Kills { get; } = 42;
        public int Deaths { get; } = 9;
        public string? ProfileLoadError { get; }
        public bool HasProfileLoadError { get; }
        public bool IsLoadingProfile { get; }
        public Bitmap? SkinSource { get; }
        public ICommand LoadSkinCommand { get; } = new TestCommand();
        public string OriginalEmailDisplay { get; } = "s***@example.test";
        public bool IsSessionCountAvailable { get; } = true;
        public int ActiveSessions { get; } = 2;
        public string SessionsError { get; } = string.Empty;
        public ObservableCollection<SessionInfo> Sessions { get; } =
        [
            new() { SessionId = 1, DeviceName = "Домашний компьютер", Location = "Европа", LastActive = "Сейчас", IsCurrent = true },
            new() { SessionId = 2, DeviceName = "Ноутбук", Location = "Европа", LastActive = "Вчера" }
        ];
        public bool IsLoadingSessions { get; }
        public ICommand LogoutAllDevicesCommand { get; } = new TestCommand();
        public ICommand LogoutDeviceCommand { get; } = new TestCommand();
        public ICommand StartEmailChangeCommand { get; } = new TestCommand();
        public bool IsEmailChangeFormOpen { get; }
        public bool IsPasswordResetEmailStep { get; } = true;
        public string ResetEmail { get; } = "smoke@example.test";
        public bool HasAccountError { get; }
        public bool HasEmailChangeError { get; }
        public bool HasEmailChangeMessage { get; }
        public bool HasPasswordResetError { get; }
        public bool HasPasswordResetMessage { get; }
        public bool IsPasswordResetBusy { get; }
        public ICommand RequestResetCodeCommand { get; } = new TestCommand();
    }

    private sealed class TestCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) { }
    }
}
