using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Runia.Domain.Models;
using Runia.Ui.PagesMain;
using Runia.Ui.PagesUser;
using Runia.Ui.Windows;
using Xunit;

namespace Runia.Tests.Tests;

[Collection(nameof(AvaloniaHeadlessCollection))]
public class HomeSocialIconsHeadlessTests
{
    private const string ChildProcessVariable = "RUNIA_SOCIAL_ICONS_HEADLESS_CHILD";
    private static readonly string[] Themes =
    [
        "Dark", "Light", "DeepDiveDark", "DeepDiveLight",
        "SakuraMistDark", "SakuraMistLight", "CitrusDreamDark", "CitrusDreamLight"
    ];

    [Fact]
    public void SocialIconsAreVectorVisibleAcrossPalettesAndRenderAtRequestedDpi()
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

        var page = new HomePage { DataContext = new HomeModel() };
        var window = new MainWindow { Width = 1200, Height = 700, DataContext = new ShellModel() };
        window.FindControl<ContentControl>("MainContentHost")!.Content = page;
        window.FindControl<ContentControl>("SidebarHost")!.Content = new SideBarPage
        {
            DataContext = new SidebarModel()
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var icons = GetSocialIcons(page);
            Assert.Equal(2, icons.Length);
            Assert.Equal(28, icons[0].Bounds.Width);
            Assert.Equal(28, icons[0].Bounds.Height);
            Assert.Equal(28, icons[1].Bounds.Width);
            Assert.Equal(28, icons[1].Bounds.Height);
            Assert.All(icons, icon => Assert.NotNull(icon.Data));

            CheckSocialCommands(page);
            Assert.Equal(new PixelSize(1200, 700), SaveSmokeScreenshot(window, "home-icons.png", 1.0));
            Assert.Equal(new PixelSize(1800, 1050), SaveSmokeScreenshot(window, "home-icons-150.png", 1.5));
            AssertContrastAcrossPalettes(page, icons);
        }
        finally
        {
            window.Close();
        }
    }

    private static PathIcon[] GetSocialIcons(HomePage page) =>
    [
        .. page.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => AutomationProperties.GetName(button) is "Discord" or "Telegram")
            .Select(button => Assert.Single(button.GetVisualDescendants().OfType<PathIcon>()))
    ];

    private static void CheckSocialCommands(HomePage page)
    {
        foreach (var (name, url) in new[]
        {
            ("Discord", "https://discord.gg/vvcC7hDUTH"),
            ("Telegram", "https://t.me/Runia_MC")
        })
        {
            var button = Assert.Single(page.GetVisualDescendants().OfType<Button>(),
                item => AutomationProperties.GetName(item) == name);
            Assert.Equal(url, button.CommandParameter);
            Assert.True(button.Command!.CanExecute(button.CommandParameter));
            button.Command.Execute(button.CommandParameter);
            Assert.Equal(url, ((HomeModel)page.DataContext!).LastUrl);
        }
    }

    private static void AssertContrastAcrossPalettes(HomePage page, PathIcon[] icons)
    {
        var dictionaries = Application.Current!.Resources.MergedDictionaries;
        var card = Assert.Single(page.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("ModernCard"));

        foreach (var theme in Themes)
        {
            var include = new ResourceInclude(new Uri("avares://Runia/"))
            {
                Source = new Uri($"avares://Runia/assets/Resources/{theme}Theme.axaml")
            };
            dictionaries.Add(include);
            try
            {
                Dispatcher.UIThread.RunJobs();
                var background = GetColor(card.Background);
                foreach (var icon in icons)
                {
                    var foreground = GetColor(icon.Foreground);
                    Assert.True(Contrast(foreground, background) >= 3,
                        $"Icon contrast is below 3:1 in {theme}: {foreground} on {background}.");
                }
            }
            finally
            {
                dictionaries.Remove(include);
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    private static Color GetColor(IBrush? brush)
    {
        return Assert.IsType<ISolidColorBrush>(brush, exactMatch: false).Color;
    }

    private static double Contrast(Color first, Color second)
    {
        static double Linear(byte value)
        {
            var component = value / 255d;
            return component <= 0.04045 ? component / 12.92 : Math.Pow((component + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color color) =>
            0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        var firstLuminance = Luminance(first);
        var secondLuminance = Luminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05) /
               (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }

    private static PixelSize SaveSmokeScreenshot(Window window, string fileName, double scale)
    {
        var directory = Environment.GetEnvironmentVariable("RUNIA_SMOKE_DIR");
        var size = window.Bounds.Size;
        var originalBackground = window.Background;
        try
        {
            window.Background = window.GetVisualDescendants().OfType<Border>()
                .First(border => border.ClipToBounds && border.CornerRadius.TopLeft > 0)
                .Background;
            using var bitmap = new RenderTargetBitmap(
                new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)),
                new Vector(96 * scale, 96 * scale));
            bitmap.Render(window);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                bitmap.Save(Path.Combine(directory, fileName));
            }
            return bitmap.PixelSize;
        }
        finally
        {
            window.Background = originalBackground;
        }
    }

    private static void RunIsolated()
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(typeof(HomeSocialIconsHeadlessTests).Assembly.Location);
        startInfo.ArgumentList.Add("-class");
        startInfo.ArgumentList.Add(typeof(HomeSocialIconsHeadlessTests).FullName!);
        startInfo.Environment[ChildProcessVariable] = "1";
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the social icon test process.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("The social icon headless test did not finish in time.");
        }

        var standardOutput = output.GetAwaiter().GetResult();
        Assert.True(process.ExitCode == 0, $"Social icon headless test failed:\n{standardOutput}\n{error.GetAwaiter().GetResult()}");
        Assert.Contains("Total: 1", standardOutput);
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Avalonia bindings resolve these members from the test DataContext instance.")]
    private sealed class ShellModel
    {
        public bool IsLaunching => false;
        public string CurrentStatus => string.Empty;
        public string CurrentFileName => string.Empty;
        public ICommand MinimizeCommand { get; } = new TestCommand(_ => { });
        public ICommand CloseCommand { get; } = new TestCommand(_ => { });
    }

    private sealed class HomeModel
    {
        public ObservableCollection<NewsItem> NewsItems { get; } =
        [
            new NewsItem { Title = "Станция на побережье", Description = "Новые идеи для совместной игры." },
            new NewsItem { Title = "Обновление мира", Description = "Исследуйте новые места вместе с Runia." }
        ];
        public NewsItem? LastNews { get; private set; }
        public string? LastUrl { get; private set; }
        public ICommand ViewNewsDetailsCommand { get; }
        public ICommand OpenUrlCommand { get; }

        public HomeModel()
        {
            ViewNewsDetailsCommand = new TestCommand(value => LastNews = (NewsItem?)value);
            OpenUrlCommand = new TestCommand(value => LastUrl = (string?)value);
        }
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Avalonia bindings resolve these members from the test DataContext instance.")]
    private sealed class SidebarModel
    {
        public bool IsHomeSelected => true;
        public bool IsProfileSelected => false;
        public bool IsServersSelected => false;
        public bool IsSettingsSelected => false;
        public ICommand GoProfileCommand { get; } = new TestCommand(_ => { });
        public ICommand GoHomeCommand { get; } = new TestCommand(_ => { });
        public ICommand GoServersCommand { get; } = new TestCommand(_ => { });
        public ICommand GoSettingsCommand { get; } = new TestCommand(_ => { });
        public ICommand LogoutCommand { get; } = new TestCommand(_ => { });
    }

    private sealed class TestCommand(Action<object?> action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action(parameter);
    }
}
