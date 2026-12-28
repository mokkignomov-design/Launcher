using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Runia.Domain.Models;
using Runia.Services.Common;
using Runia.Services.Core.Navigation;
using Runia.Ui.Pages.Controls;
using Runia.Ui.Pages.Profile;
using Runia.Ui.PagesMain;
using Xunit;

namespace Runia.Tests.Tests;

[CollectionDefinition(nameof(AvaloniaHeadlessCollection), DisableParallelization = true)]
public class AvaloniaHeadlessCollection;

[Collection(nameof(AvaloniaHeadlessCollection))]
public class HomePageHeadlessTests
{
    [Fact]
    public void HomePage_ResizesScrollsAndReleasesImages()
    {
        if (Environment.GetEnvironmentVariable("RUNIA_HEADLESS_TEST_CHILD") != "1")
        {
            RunIsolated();
            return;
        }

        AppBuilder.Configure<TestApp>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        foreach (var width in new[] { 902d, 1102d, 1502d })
        foreach (var count in new[] { 0, 1, 3, 10 })
            CheckLayout(width, count);

        CheckSidebar();
        CheckOtherPages();
        CheckNavigationLifetime();
        var detachedPage = CreateDetachedScrollingPage();
        WaitForAnimation();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(detachedPage.IsAlive);

        var converter = new ImageSourceValueConverter();
        var path = Path.Combine(Path.GetTempPath(), $"Runia-image-{Guid.NewGuid():N}.png");
        try
        {
            using (var asset = AssetLoader.Open(new Uri("avares://Runia/assets/Icons/nav-news.png")))
            using (var file = File.Create(path))
                asset.CopyTo(file);

            var reference = CreateImage(converter, path);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(reference.IsAlive);
            CheckCacheLimit(converter, path);
        }
        finally
        {
            File.Delete(path);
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
        startInfo.ArgumentList.Add(typeof(HomePageHeadlessTests).Assembly.Location);
        startInfo.ArgumentList.Add("-class");
        startInfo.ArgumentList.Add(typeof(HomePageHeadlessTests).FullName!);
        startInfo.Environment["RUNIA_HEADLESS_TEST_CHILD"] = "1";
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start headless test process.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("Headless test process did not finish in time.");
        }
        var standardOutput = output.GetAwaiter().GetResult();
        Assert.True(process.ExitCode == 0, $"Headless test failed:\n{standardOutput}\n{error.GetAwaiter().GetResult()}");
        Assert.Contains("Total: 1", standardOutput);
    }

    private static void CheckNavigationLifetime()
    {
        using var services = new ServiceCollection()
            .AddSingleton<FirstPage>()
            .AddSingleton<SecondPage>()
            .BuildServiceProvider();
        var servicesProperty = typeof(App).GetProperty(nameof(App.Services))!;
        var previousServices = servicesProperty.GetValue(null);
        servicesProperty.SetValue(null, services);
        try
        {
            var navigation = new NavigationService();
            navigation.RegisterMapping<FirstModel, FirstPage>();
            navigation.RegisterMapping<SecondModel, SecondPage>();
            var host = new ContentControl();
            navigation.SetHost(host);
            var references = NavigateAndClear(navigation, host);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.All(references, reference => Assert.False(reference.IsAlive));
            Assert.Null(services.GetRequiredService<FirstPage>().DataContext);
            Assert.Null(services.GetRequiredService<SecondPage>().DataContext);
            Assert.Null(host.Content);
            GC.KeepAlive(services);
        }
        finally
        {
            servicesProperty.SetValue(null, previousServices);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateDetachedScrollingPage()
    {
        var page = new HomePage { DataContext = new HomeModel(10) };
        var window = new Window { Width = 1102, Height = 568, Content = page };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var scroll = page.FindControl<ScrollViewer>("NewsScrollViewer")!;
        scroll.Offset = new Vector(HomePage.NewsSlotWidth / 2, 0);
        window.Content = null;
        window.Close();
        return new WeakReference(page);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] NavigateAndClear(NavigationService navigation, ContentControl host)
    {
        var first = new FirstModel();
        var second = new SecondModel();
        navigation.NavigateTo(first);
        Assert.Same(first, Assert.IsType<FirstPage>(host.Content).DataContext);
        navigation.NavigateTo(second);
        Assert.Same(second, Assert.IsType<SecondPage>(host.Content).DataContext);
        navigation.SetHost(null);
        return [new WeakReference(first), new WeakReference(second)];
    }

    private static void CheckCacheLimit(ImageSourceValueConverter converter, string sourcePath)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-images-{Guid.NewGuid():N}");
        var paths = Enumerable.Range(0, 130).Select(i => Path.Combine(directory, $"{i}.png")).ToArray();
        var images = new List<Bitmap>();
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var path in paths)
            {
                File.Copy(sourcePath, path);
                images.Add(Assert.IsType<Bitmap>(converter.Convert(path, typeof(IImage), null, CultureInfo.InvariantCulture)));
            }

            var cache = (Dictionary<string, WeakReference<IImage>>)typeof(ImageSourceValueConverter)
                .GetField("s_images", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            Assert.InRange(cache.Count, 1, 128);
            Assert.All(images, image => Assert.Equal(96, image.PixelSize.Width));
        }
        finally
        {
            foreach (var image in images)
                image.Dispose();
            foreach (var path in paths)
                File.Delete(path);
            Directory.Delete(directory);
        }
    }

    private static void CheckSidebar()
    {
        var model = new SidebarModel();
        var page = new SideBarPage { DataContext = model };
        var window = new Window { Width = 260, Height = 700, Content = page };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var sidebar = page.FindControl<Border>("SidebarBorder")!;
            var names = new[] { "Profile", "Home", "Servers", "Settings" };
            var buttons = names.Select(name => page.FindControl<RadioButton>(name + "Radio")!).ToArray();
            var labels = names.Select(name => page.FindControl<TextBlock>(name + "Label")!).ToArray();
            Assert.Equal(70, sidebar.Width);
            Assert.All(labels, label => Assert.Equal(0, label.Opacity));

            var allButtons = buttons.Cast<Button>().Append(page.FindControl<Button>("LogoutRadio")!).ToArray();
            for (var index = 0; index < allButtons.Length; index++)
            {
                var button = allButtons[index];
                var icon = button.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("NavIconStyle"));
                Assert.Equal(24, icon.Bounds.Width);
                Assert.Equal(24, icon.Bounds.Height);
                var bitmap = Assert.IsType<Bitmap>(Assert.IsType<ImageBrush>(icon.OpacityMask).Source);
                Assert.Equal(new PixelSize(96, 96), bitmap.PixelSize);
                Assert.NotNull(button.Command);
                button.Command.Execute(null);
                Assert.Equal(index + 1, model.CommandCalls);
            }

            window.MouseMove(new Point(250, 690), RawInputModifiers.None);
            window.MouseMove(new Point(30, 180), RawInputModifiers.None);
            WaitForAnimation();
            Assert.Equal(230, sidebar.Width);
            Assert.All(labels, label => Assert.Equal(1, label.Opacity));

            var dictionaries = Application.Current!.Resources.MergedDictionaries;
            foreach (var theme in new[] { "Dark", "Light", "DeepDiveDark", "DeepDiveLight", "SakuraMistDark", "SakuraMistLight", "CitrusDreamDark", "CitrusDreamLight" })
            {
                var resources = new ResourceInclude(new Uri("avares://Runia/"))
                {
                    Source = new Uri($"avares://Runia/assets/Resources/{theme}Theme.axaml")
                };
                dictionaries.Add(resources);
                try
                {
                    for (var index = 0; index < buttons.Length; index++)
                    {
                        var button = buttons[index];
                        var label = labels[index];
                        button.IsChecked = true;
                        Dispatcher.UIThread.RunJobs();
                        Assert.True(new[] { model.IsProfileSelected, model.IsHomeSelected, model.IsServersSelected, model.IsSettingsSelected }[index]);
                        Color selected = Assert.IsType<ISolidColorBrush>(button.Foreground, exactMatch: false).Color;
                        var background = Assert.IsType<ISolidColorBrush>(button.Background, exactMatch: false).Color;
                        Assert.Equal(selected, Assert.IsType<ISolidColorBrush>(label.Foreground, exactMatch: false).Color);
                        Assert.Equal(FontWeight.SemiBold, label.FontWeight);
                        var icon = button.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("NavIconStyle"));
                        Assert.Equal(selected, Assert.IsType<ISolidColorBrush>(icon.Background, exactMatch: false).Color);
                        Assert.True(Contrast(selected, background) >= 4.5, $"Insufficient contrast in {theme}");
                        var other = buttons.First(b => b != button);
                        Assert.NotEqual(selected, Assert.IsType<ISolidColorBrush>(other.Foreground, exactMatch: false).Color);
                    }
                }
                finally
                {
                    dictionaries.Remove(resources);
                }
            }

            window.MouseMove(new Point(250, 690), RawInputModifiers.None);
            WaitForAnimation();
            Assert.Equal(70, sidebar.Width);
            Assert.All(labels, label => Assert.Equal(0, label.Opacity));
        }
        finally
        {
            window.Close();
        }
    }

    private static double Contrast(Color first, Color second)
    {
        static double Linear(byte value)
        {
            var component = value / 255d;
            return component <= 0.04045 ? component / 12.92 : Math.Pow((component + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static void CheckLayout(double width, int count)
    {
        var model = new HomeModel(count);
        var page = new HomePage { DataContext = model };
        var window = new Window { Width = width, Height = 568, Content = page };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var scroll = page.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "NewsScrollViewer");
            var items = page.GetVisualDescendants().OfType<ItemsControl>().Single(c => ReferenceEquals(c.ItemsSource, model.NewsItems));
            var cards = items.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("NewsCardStyle")).ToArray();
            Assert.Equal(count, cards.Length);
            Assert.Null(page.FindControl<TextBlock>("LatestNewsTitle"));
            var welcome = page.FindControl<TextBlock>("WelcomeTitle")!;
            var welcomeRight = welcome.TranslatePoint(default, page)!.Value.X + welcome.Bounds.Width;
            Assert.True(welcomeRight < page.Bounds.Width - 16, $"Welcome title exceeds available width {width}");
            Assert.NotNull(page.FindControl<TextBlock>("CommunityTitle"));
            Assert.Contains(page.GetVisualDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == "Discord");
            Assert.Contains(page.GetVisualDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == "Telegram");
            var newsArea = page.FindControl<Border>("NewsArea")!;
            Assert.Null(page.FindControl<ScrollViewer>("HomePageScroll"));
            Assert.Equal(ScrollBarVisibility.Disabled, scroll.VerticalScrollBarVisibility);
            var newsSection = page.FindControl<StackPanel>("NewsSection")!;
            var sectionTop = newsSection.TranslatePoint(default, page)!.Value.Y;
            var sectionBottom = sectionTop + newsSection.Bounds.Height;
            var welcomeCard = page.FindControl<Border>("WelcomeCard")!;
            var welcomeBottom = welcomeCard.TranslatePoint(default, page)!.Value.Y + welcomeCard.Bounds.Height;
            Assert.True(sectionTop > welcomeBottom, "The news area should remain below the welcome card with whitespace between them.");
            Assert.InRange(page.Bounds.Height - sectionBottom, 0, 24);
            Assert.Null(page.FindControl<TextBlock>("NewsCount"));
            Assert.Equal(ScrollBarVisibility.Visible, scroll.HorizontalScrollBarVisibility);
            Assert.True(scroll.AllowAutoHide);
            var scrollbar = scroll.GetVisualDescendants().OfType<ScrollBar>()
                .Single(bar => bar.Name == "PART_HorizontalScrollBar");
            Assert.True(scrollbar.IsVisible);
            Assert.True(scrollbar.AllowAutoHide);
            Assert.False(scrollbar.IsExpanded);
            Assert.Equal(8, scrollbar.Height);
            var thumb = Assert.Single(scrollbar.GetVisualDescendants().OfType<Thumb>());
            Assert.Equal(4, thumb.Height);
            Assert.Equal(2, thumb.CornerRadius.TopLeft);
            Assert.Equal(336, HomePage.NewsSlotWidth);
            Assert.All(cards, card =>
            {
                Assert.Equal(320, card.Bounds.Width);
                Assert.Equal(360, card.Bounds.Height);
            });
            if (cards.Length > 1)
            {
                var first = cards[0].TranslatePoint(default, scroll)!.Value.X;
                var second = cards[1].TranslatePoint(default, scroll)!.Value.X;
                Assert.InRange(second - first - cards[0].Bounds.Width, 15.5, 16.5);
            }
            var siteButton = page.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == "Сайт Runia");
            Assert.Equal("https://runia.su/", siteButton.CommandParameter);
            Assert.True(siteButton.Command!.CanExecute(siteButton.CommandParameter));
            siteButton.Command.Execute(siteButton.CommandParameter);
            Assert.Equal(siteButton.CommandParameter, model.LastUrl);

            if (count > 0)
            {
                var button = cards[0].GetVisualDescendants().OfType<Button>().Single();
                Assert.NotNull(button.Command);
                Assert.True(button.Command.CanExecute(button.CommandParameter));
                button.Command.Execute(button.CommandParameter);
                Assert.Same(model.NewsItems[0], model.LastNews);
            }

            if (count == 10)
            {
                var max = scroll.Extent.Width - scroll.Viewport.Width;
                Assert.True(max > 0);
                Assert.InRange(Math.Abs(max / HomePage.NewsSlotWidth - Math.Round(max / HomePage.NewsSlotWidth)), 0, 0.01);
                for (var index = 0; index <= (int)Math.Round(max / HomePage.NewsSlotWidth); index++)
                {
                    scroll.Offset = new Vector(index * HomePage.NewsSlotWidth, 0);
                    window.UpdateLayout();
                    AssertWholeVisibleCards(cards, scroll);
                }

                if (width == 1102)
                    CheckScrollInteractions(window, scroll, scrollbar, cards);
            }

            foreach (var name in new[] { "Discord", "Telegram" })
            {
                var button = page.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);
                Assert.Equal(48, button.Bounds.Width);
                Assert.Equal(48, button.Bounds.Height);
                Assert.NotNull(button.Command);
                Assert.True(button.Command.CanExecute(button.CommandParameter));
                button.Command.Execute(button.CommandParameter);
                Assert.Equal(button.CommandParameter, model.LastUrl);
                var icon = Assert.Single(button.GetVisualDescendants().OfType<PathIcon>());
                Assert.Equal(28, icon.Bounds.Width);
                Assert.Equal(28, icon.Bounds.Height);
                Assert.NotNull(icon.Data);
                Assert.IsType<IBrush>(icon.Foreground, exactMatch: false);
            }

            if (count == 0)
            {
                model.NewsItems.Add(new NewsItem { Title = "Added news" });
                window.UpdateLayout();
                Assert.Single(items.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("NewsCardStyle"));
                model.NewsItems.Clear();
                window.UpdateLayout();
                Assert.DoesNotContain(items.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("NewsCardStyle"));
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOtherPages()
    {
        var settings = new SettingsPage
        {
            DataContext = new
            {
                ThemeModeText = "Тёмная тема",
                ThemeHintText = "Оформление лаунчера",
                IsDarkMode = true,
                ThemePalettes = new[] { "Amber", "Graphite" },
                SelectedThemePalette = "Amber",
                SkinRenderHint = "Режим рендеринга",
                SkinRenderModes = new[] { "OpenGL", "Software" },
                SkinRenderMode = "OpenGL",
                EnableSkinSsaa = false,
                EnableSkinFxaa = false,
                IsFullscreen = false,
                JvmArgs = "-Xmx4G -XX:+UseG1GC",
                GamePath = @"C:\Games\Runia",
                AutoUpdate = true,
                LatestVersion = "1.8.2",
                IsCheckingUpdates = false,
                RamAmount = 8,
                ShowConsole = false,
                AutoClose = false
            }
        };
        var window = new Window { Width = 1000, Height = 520, Content = settings };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var scroll = settings.FindControl<ScrollViewer>("SettingsScroll")!;
            var gamePath = settings.FindControl<TextBox>("GamePathInput")!;
            var scrollContent = Assert.IsType<Border>(scroll.Content);
            Assert.Equal(32, scrollContent.Padding.Bottom);
            var columns = Assert.IsType<Grid>(scrollContent.Child);
            var leftColumn = Assert.Single(columns.Children.OfType<StackPanel>(), panel => Grid.GetColumn(panel) == 0);
            var rightColumn = Assert.Single(columns.Children.OfType<StackPanel>(), panel => Grid.GetColumn(panel) == 2);
            Assert.Contains(leftColumn.GetVisualAncestors(), ancestor => ReferenceEquals(ancestor, scroll));
            Assert.Contains(rightColumn.GetVisualAncestors(), ancestor => ReferenceEquals(ancestor, scroll));
            SaveSmokeScreenshot(window, "settings-start.png");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height);
            window.UpdateLayout();
            var bottom = gamePath.TranslatePoint(default, scroll)!.Value.Y + gamePath.Bounds.Height;
            Assert.True(bottom <= scroll.Viewport.Height - 31, $"Missing bottom inset: {bottom}/{scroll.Viewport.Height}");
            SaveSmokeScreenshot(window, "settings-end.png");
            Assert.True(scroll.Bounds.Right <= settings.Bounds.Width - 24);

            var profileModel = new ProfileModel();
            var profile = new UserPage { DataContext = profileModel };
            window.Content = profile;
            window.UpdateLayout();
            var skinCard = profile.FindControl<Border>("SkinCard")!;
            var stats = profile.FindControl<Border>("ProfileStats")!;
            Assert.Equal(320, skinCard.MinHeight);
            Assert.Equal(520, skinCard.MaxHeight);
            Assert.InRange(skinCard.Bounds.Height, 320, 520);
            var statsBottom = stats.TranslatePoint(default, profile)!.Value.Y + stats.Bounds.Height;
            var skinBottom = skinCard.TranslatePoint(default, profile)!.Value.Y + skinCard.Bounds.Height;
            Assert.InRange(skinBottom - statsBottom, -100, 100);
            var changeSkin = profile.FindControl<Button>("ChangeSkinButton")!;
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, changeSkin.HorizontalContentAlignment);
            Assert.True(changeSkin.Command!.CanExecute(null));
            changeSkin.Command.Execute(null);
            Assert.True(profileModel.SkinCommandCalled);
            var viewer = Assert.Single(profile.GetVisualDescendants().OfType<SkinViewer>());
            using var skin = new WriteableBitmap(new PixelSize(64, 64), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            viewer.SkinSource = skin;
            window.UpdateLayout();
            Assert.DoesNotContain(viewer.GetVisualDescendants().OfType<TextBlock>(), text =>
                text.Text?.Contains("OpenGL", StringComparison.OrdinalIgnoreCase) == true ||
                text.Text?.Contains("fallback", StringComparison.OrdinalIgnoreCase) == true ||
                text.Text?.Contains("мс", StringComparison.OrdinalIgnoreCase) == true);
            viewer.SkinSource = null;
            var tabs = profile.GetVisualDescendants().OfType<ComboBox>().Single(box => box.ItemCount == 3);
            tabs.SelectedIndex = 1;
            Assert.True(Assert.Single(profile.GetVisualDescendants().OfType<SecurityUserPage>()).IsVisible);
            tabs.SelectedIndex = 2;
            Assert.True(Assert.Single(profile.GetVisualDescendants().OfType<PaymentHistoryUserPage>()).IsVisible);
            tabs.SelectedIndex = 0;
            Assert.Equal(0, profileModel.SelectedTabIndex);

            var serversModel = new ServersModel();
            var servers = new ServerPage { DataContext = serversModel };
            window.Content = servers;
            window.UpdateLayout();
            var heading = Assert.Single(servers.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Серверы");
            Assert.Equal(28, heading.FontSize);
            Assert.Equal(FontWeight.Bold, heading.FontWeight);
            Assert.Equal(16, heading.Margin.Bottom);
            var wrapPanel = Assert.Single(servers.GetVisualDescendants().OfType<WrapPanel>());
            Assert.Equal(Avalonia.Layout.Orientation.Horizontal, wrapPanel.Orientation);
            var cards = servers.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("ServerCardStyle"))
                .ToArray();
            Assert.Equal(3, cards.Length);
            Assert.All(cards, card => Assert.Equal(340, card.Bounds.Width));
            var firstCardOrigin = cards[0].TranslatePoint(default, wrapPanel)!.Value;
            var secondCardOrigin = cards[1].TranslatePoint(default, wrapPanel)!.Value;
            Assert.InRange(Math.Abs(secondCardOrigin.Y - firstCardOrigin.Y), 0, 1);
            Assert.InRange(Math.Abs(secondCardOrigin.X - firstCardOrigin.X - cards[0].Bounds.Width - 24), 0, 1);
            SaveSmokeScreenshot(window, "servers.png");
            var card = cards[0];
            var online = Assert.Single(card.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.StartsWith("Онлайн:") == true);
            var play = Assert.Single(card.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Играть"));
            var onlineBottom = online.TranslatePoint(default, card)!.Value.Y + online.Bounds.Height;
            var playTop = play.TranslatePoint(default, card)!.Value.Y;
            Assert.InRange(playTop - onlineBottom, 10, 14);
            var playPoint = play.TranslatePoint(new Point(play.Bounds.Width / 2, play.Bounds.Height / 2), window)!.Value;
            window.MouseMove(playPoint, RawInputModifiers.None);
            window.MouseDown(playPoint, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(playPoint, MouseButton.Left, RawInputModifiers.None);
            Assert.Same(serversModel.Servers[0], serversModel.Joined);
            var cardPoint = card.TranslatePoint(new Point(30, 30), window)!.Value;
            window.MouseMove(cardPoint, RawInputModifiers.None);
            window.MouseDown(cardPoint, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(cardPoint, MouseButton.Left, RawInputModifiers.None);
            Assert.Same(serversModel.Servers[0], serversModel.Selected);
        }
        finally
        {
            window.Close();
        }
    }

    private static void SaveSmokeScreenshot(Control control, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("RUNIA_SMOKE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        Directory.CreateDirectory(directory);
        var size = control.Bounds.Size;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)),
            new Vector(96, 96));
        bitmap.Render(control);
        bitmap.Save(Path.Combine(directory, fileName));
    }

    private static void AssertWholeVisibleCards(Border[] cards, ScrollViewer scroll)
    {
        foreach (var card in cards)
        {
            var left = card.TranslatePoint(default, scroll)!.Value.X;
            var right = left + card.Bounds.Width;
            if (right > 0.5 && left < scroll.Viewport.Width - 0.5)
            {
                Assert.True(left >= -0.5, $"Card clipped on left: {left}");
                Assert.True(right <= scroll.Viewport.Width + 0.5, $"Card clipped on right: {right}/{scroll.Viewport.Width}");
            }
        }
    }

    private static void CheckScrollInteractions(Window window, ScrollViewer scroll, ScrollBar scrollbar, Border[] cards)
    {
        scroll.Offset = default;
        window.UpdateLayout();
        var wheelPoint = scroll.TranslatePoint(new Point(120, 120), window)!.Value;
        window.MouseMove(wheelPoint, RawInputModifiers.None);
        window.MouseDown(wheelPoint, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(0, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(0, 0), MouseButton.Left, RawInputModifiers.LeftMouseButton);
        window.MouseMove(wheelPoint, RawInputModifiers.None);
        window.MouseWheel(wheelPoint, new Vector(0, -1), RawInputModifiers.None);
        Thread.Sleep(250);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.X > HomePage.NewsSlotWidth * 0.9, $"Animation did not catch up after a delayed frame: {scroll.Offset.X}");
        WaitForAnimation();
        window.UpdateLayout();
        Assert.InRange(scroll.Offset.X, HomePage.NewsSlotWidth - 1, HomePage.NewsSlotWidth + 1);
        AssertWholeVisibleCards(cards, scroll);

        window.MouseWheel(wheelPoint, new Vector(0, -1), RawInputModifiers.None);
        window.MouseWheel(wheelPoint, new Vector(0, -1), RawInputModifiers.None);
        WaitForAnimation();
        Assert.InRange(scroll.Offset.X, 3 * HomePage.NewsSlotWidth - 1, 3 * HomePage.NewsSlotWidth + 1);
        window.MouseWheel(wheelPoint, new Vector(0, 1), RawInputModifiers.None);
        window.MouseWheel(wheelPoint, new Vector(0, 1), RawInputModifiers.None);
        WaitForAnimation();
        Assert.InRange(scroll.Offset.X, HomePage.NewsSlotWidth - 1, HomePage.NewsSlotWidth + 1);

        var thumb = Assert.Single(scrollbar.GetVisualDescendants().OfType<Thumb>());
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        var end = new Point(start.X + 100, start.Y);
        var before = scroll.Offset.X;
        window.MouseMove(start, RawInputModifiers.None);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        var draggingOffset = scroll.Offset.X;
        WaitForAnimation();
        Assert.InRange(Math.Abs(scroll.Offset.X - draggingOffset), 0, 0.5);
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        WaitForAnimation();
        window.UpdateLayout();
        Assert.True(scroll.Offset.X > before, $"Scrollbar did not move: {before} -> {scroll.Offset.X}");
        Assert.InRange(Math.Abs(scroll.Offset.X / HomePage.NewsSlotWidth - Math.Round(scroll.Offset.X / HomePage.NewsSlotWidth)), 0, 0.01);
        AssertWholeVisibleCards(cards, scroll);

        var firstVisibleIndex = Math.Round(scroll.Offset.X / HomePage.NewsSlotWidth);
        window.Width = 902;
        window.UpdateLayout();
        WaitForAnimation();
        window.UpdateLayout();
        var lastIndex = Math.Round((scroll.Extent.Width - scroll.Viewport.Width) / HomePage.NewsSlotWidth);
        Assert.Equal(Math.Min(firstVisibleIndex, lastIndex), Math.Round(scroll.Offset.X / HomePage.NewsSlotWidth));
        Assert.InRange(Math.Abs(scroll.Offset.X / HomePage.NewsSlotWidth - Math.Round(scroll.Offset.X / HomePage.NewsSlotWidth)), 0, 0.01);
        AssertWholeVisibleCards(cards, scroll);

        start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        end = new Point(start.X + scrollbar.Bounds.Width, start.Y);
        window.MouseMove(start, RawInputModifiers.None);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        WaitForAnimation();
        window.UpdateLayout();
        Assert.InRange(Math.Abs(scroll.Offset.X - (scroll.Extent.Width - scroll.Viewport.Width)), 0, 0.5);
        AssertWholeVisibleCards(cards, scroll);
    }

    private static void WaitForAnimation()
    {
        var frame = new DispatcherFrame();
        DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.PushFrame(frame);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateImage(ImageSourceValueConverter converter, string path)
    {
        var image = converter.Convert(path, typeof(IImage), null, CultureInfo.InvariantCulture);
        Assert.NotNull(image);
        Assert.Same(image, converter.Convert(path, typeof(IImage), null, CultureInfo.InvariantCulture));
        return new WeakReference(image);
    }

    public class TestApp : App
    {
        public override void OnFrameworkInitializationCompleted() { }
    }

    private sealed class FirstModel;
    private sealed class SecondModel;
    private sealed class FirstPage : UserControl;
    private sealed class SecondPage : UserControl;

    private sealed class SidebarModel
    {
        public bool IsProfileSelected { get; set; }
        public bool IsHomeSelected { get; set; }
        public bool IsServersSelected { get; set; }
        public bool IsSettingsSelected { get; set; }
        public int CommandCalls { get; private set; }
        public ICommand GoProfileCommand => new TestCommand(_ => CommandCalls++);
        public ICommand GoHomeCommand => new TestCommand(_ => CommandCalls++);
        public ICommand GoServersCommand => new TestCommand(_ => CommandCalls++);
        public ICommand GoSettingsCommand => new TestCommand(_ => CommandCalls++);
        public ICommand LogoutCommand => new TestCommand(_ => CommandCalls++);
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
        public bool SkinCommandCalled { get; private set; }
        public ICommand LoadSkinCommand => new TestCommand(_ => SkinCommandCalled = true);
    }

    private sealed class ServersModel
    {
        public ObservableCollection<ServerPack> Servers { get; } =
        [
            new ServerPack { Title = "Зимняя база", ShortDesc = "Кооперативное строительство и исследование заснеженных биомов.", Online = 42 },
            new ServerPack { Title = "Тихая долина", ShortDesc = "Небольшой сервер для спокойного выживания с друзьями.", Online = 18 },
            new ServerPack { Title = "Медные острова", ShortDesc = "Приключения, новые структуры и общие задания.", Online = 7 }
        ];
        public ServerPack? Selected { get; private set; }
        public ServerPack? Joined { get; private set; }
        public ICommand SelectServerCommand => new TestCommand(value => Selected = (ServerPack?)value);
        public ICommand JoinServerCommand => new TestCommand(value => Joined = (ServerPack?)value);
    }

    private sealed class HomeModel
    {
        public ObservableCollection<NewsItem> NewsItems { get; }
        public NewsItem? LastNews { get; private set; }
        public string? LastUrl { get; private set; }
        public ICommand ViewNewsDetailsCommand { get; }
        public ICommand OpenUrlCommand { get; }

        public HomeModel(int count)
        {
            NewsItems = new ObservableCollection<NewsItem>(Enumerable.Range(0, count)
                .Select(i => new NewsItem { Title = $"News {i}", Description = "Description" }));
            ViewNewsDetailsCommand = new TestCommand(value => LastNews = (NewsItem?)value);
            OpenUrlCommand = new TestCommand(value => LastUrl = (string?)value);
        }
    }

    private sealed class TestCommand(Action<object?> action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action(parameter);
    }
}
