using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Runia.Ui.PagesMain;
using Runia.Ui.PagesUser;
using Runia.Ui.Windows;
using Xunit;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using IOPath = System.IO.Path;

namespace Runia.Tests.Tests;

[Collection(nameof(AvaloniaHeadlessCollection))]
public class HoverEffectsHeadlessTests
{
    private const string ChildProcessVariable = "RUNIA_HOVER_HEADLESS_CHILD";

    [Fact]
    public void RealMouseMovePreservesControlAppearanceExceptAccentButtonHover()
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

        CheckSettingsSlider();
        CheckSettingsToggleSwitch();
        CheckLoginInputsAndButtons();
    }

    private static void CheckSettingsSlider()
    {
        var settings = new SettingsPage { DataContext = new SettingsModel() };
        var window = new MainWindow { Width = 1200, Height = 700, DataContext = new ShellModel() };
        window.FindControl<ContentControl>("MainContentHost")!.Content = settings;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var slider = settings.FindControl<Slider>("MemorySlider")!;
            Assert.True(slider.IsVisible);
            Assert.Single(slider.GetVisualDescendants().OfType<Grid>(), part => part.Name == "SliderContainer");
            Assert.Single(slider.GetVisualDescendants().OfType<RepeatButton>(), part => part.Name == "PART_IncreaseButton");
            Assert.Single(slider.GetVisualDescendants().OfType<RepeatButton>(), part => part.Name == "PART_DecreaseButton");
            Assert.Single(slider.GetVisualDescendants().OfType<Thumb>());
            var partsBefore = CaptureSliderPartBrushes(slider);
            SaveSmokeScreenshot(window, "settings-slider-before.png");

            var pointerEntered = false;
            slider.PointerEntered += (_, _) => pointerEntered = true;
            MoveTo(window, slider);
            Assert.True(pointerEntered, "MouseMove did not raise PointerEntered for the settings slider.");
            var partsAfter = CaptureSliderPartBrushes(slider);
            Assert.Equal(partsBefore, partsAfter);
            SaveSmokeScreenshot(window, "settings-slider-hover.png");

            var field = Assert.Single(settings.GetVisualDescendants().OfType<TextBox>(),
                textBox => textBox.Classes.Contains("ModernTextBox") && !textBox.IsReadOnly);
            MoveAway(window);
            Assert.True(field.Focus());
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var focusBefore = CaptureTextBoxBrushes(field);
            Assert.NotEqual(Describe(field.BorderBrush), focusBefore.Border);
            var fieldEntered = false;
            field.PointerEntered += (_, _) => fieldEntered = true;
            MoveTo(window, field);
            Assert.True(fieldEntered, "MouseMove did not raise PointerEntered for the focused settings field.");
            Assert.Equal(focusBefore, CaptureTextBoxBrushes(field));
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckSettingsToggleSwitch()
    {
        var settings = new SettingsPage { DataContext = new SettingsModel() };
        var window = new MainWindow { Width = 1200, Height = 700, DataContext = new ShellModel() };
        window.FindControl<ContentControl>("MainContentHost")!.Content = settings;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var toggles = settings.GetVisualDescendants().OfType<ToggleSwitch>().ToArray();
            var checkedToggle = toggles.First(toggle => toggle.IsChecked == true);
            var uncheckedToggle = toggles.First(toggle => toggle.IsChecked == false);
            foreach (var toggle in new[] { checkedToggle, uncheckedToggle })
            {
                MoveAway(window);
                var partsBefore = CaptureToggleSwitchBrushes(toggle);
                var pointerEntered = false;
                toggle.PointerEntered += (_, _) => pointerEntered = true;
                MoveTo(window, toggle);
                Assert.True(pointerEntered, "MouseMove did not raise PointerEntered for the settings toggle switch.");
                Assert.Equal(partsBefore, CaptureToggleSwitchBrushes(toggle));
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static BrushSnapshot[] CaptureToggleSwitchBrushes(ToggleSwitch toggle)
    {
        var outerBorder = Assert.Single(toggle.GetVisualDescendants().OfType<Border>(), part => part.Name == "OuterBorder");
        var knobBounds = Assert.Single(toggle.GetVisualDescendants().OfType<Border>(), part => part.Name == "SwitchKnobBounds");
        var switchArea = Assert.Single(toggle.GetVisualDescendants().OfType<Grid>(), part => part.Name == "SwitchAreaGrid");
        var knobOff = Assert.Single(toggle.GetVisualDescendants().OfType<Ellipse>(), part => part.Name == "SwitchKnobOff");
        var knobOn = Assert.Single(toggle.GetVisualDescendants().OfType<Ellipse>(), part => part.Name == "SwitchKnobOn");

        return
        [
            new BrushSnapshot("OuterBorder", Describe(outerBorder.Background), Describe(outerBorder.BorderBrush), null),
            new BrushSnapshot("SwitchKnobBounds", Describe(knobBounds.Background), Describe(knobBounds.BorderBrush), null),
            new BrushSnapshot("SwitchAreaGrid", Describe(switchArea.Background), null, null),
            new BrushSnapshot("SwitchKnobOff", null, null, Describe(knobOff.Fill)),
            new BrushSnapshot("SwitchKnobOn", null, null, Describe(knobOn.Fill))
        ];
    }

    private static BrushSnapshot[] CaptureSliderPartBrushes(Slider slider) =>
    [
        .. slider.GetVisualDescendants()
            .OfType<Control>()
            .Select(control => (Control: control, Brushes: CaptureBrushes(control)))
            .Where(item => item.Brushes != default)
            .Select(item => new BrushSnapshot(
                $"{item.Control.GetType().Name}#{item.Control.Name}",
                item.Brushes.Background,
                item.Brushes.Border,
                item.Brushes.Foreground))
    ];

    private static void CheckLoginInputsAndButtons()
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

            var textBoxes = window.GetVisualDescendants().OfType<TextBox>().ToArray();
            var username = Assert.Single(textBoxes, textBox => textBox.Name == "UsernameText");
            var password = Assert.Single(textBoxes, textBox => textBox.Name == "PasswordBox");
            MoveAway(window);
            var usernameBefore = CaptureTextBoxBrushes(username);
            var passwordBefore = CaptureTextBoxBrushes(password);
            SaveSmokeScreenshot(window, "login-inputs-before.png");

            CheckTextBoxHover(window, username, usernameBefore);
            SaveSmokeScreenshot(window, "login-username-hover.png");
            CheckTextBoxHover(window, password, passwordBefore);
            SaveSmokeScreenshot(window, "login-password-hover.png");

            var rememberMe = Assert.Single(window.GetVisualDescendants().OfType<CheckBox>());
            foreach (var isChecked in new[] { true, false })
            {
                rememberMe.IsChecked = isChecked;
                Dispatcher.UIThread.RunJobs();
                MoveAway(window);
                var checkBoxBefore = CaptureVisualTreeBrushes(rememberMe);
                if (isChecked)
                    SaveSmokeScreenshot(window, "login-checkbox-before.png");
                var checkBoxEntered = false;
                rememberMe.PointerEntered += (_, _) => checkBoxEntered = true;
                MoveTo(window, rememberMe);
                Assert.True(checkBoxEntered, "MouseMove did not raise PointerEntered for the login checkbox.");
                var checkBoxAfter = CaptureVisualTreeBrushes(rememberMe);
                var changedParts = checkBoxBefore.Zip(checkBoxAfter)
                    .Where(pair => pair.First != pair.Second)
                    .Select(pair => $"{pair.First.Name}: {pair.First.Background}/{pair.First.Border}/{pair.First.Foreground} -> {pair.Second.Background}/{pair.Second.Border}/{pair.Second.Foreground}")
                    .ToArray();
                Assert.True(changedParts.Length == 0,
                    $"Login checkbox hover changed template brushes (IsChecked={isChecked}). Changes: {string.Join("; ", changedParts)}");
                if (isChecked)
                    SaveSmokeScreenshot(window, "login-checkbox-hover.png");
            }

            var buttons = window.GetVisualDescendants().OfType<Button>()
                .Where(button => button is not CheckBox)
                .ToArray();
            var primary = Assert.Single(buttons, button => button.Classes.Contains("LoginPrimaryButton"));
            MoveAway(window);
            var primaryBefore = CaptureButtonPresenter(primary);
            SaveSmokeScreenshot(window, "login-buttons-before.png");
            var primaryEntered = false;
            primary.PointerEntered += (_, _) => primaryEntered = true;
            MoveTo(window, primary);
            Assert.True(primaryEntered, "MouseMove did not raise PointerEntered for the login action button.");
            var primaryAfter = CaptureButtonPresenter(primary);
            Assert.NotEqual(primaryBefore.Background, primaryAfter.Background);
            Assert.True(Luminance(primaryAfter.Background) < Luminance(primaryBefore.Background),
                $"Login accent should darken on hover: {primaryBefore.Background} -> {primaryAfter.Background}.");
            SaveSmokeScreenshot(window, "login-primary-button-hover.png");

            foreach (var button in buttons.Where(button => !ReferenceEquals(button, primary)))
            {
                MoveAway(window);
                var before = CaptureButtonPresenter(button);
                var pointerEntered = false;
                button.PointerEntered += (_, _) => pointerEntered = true;
                MoveTo(window, button);
                Assert.True(pointerEntered, $"MouseMove did not raise PointerEntered for {button.Classes}.");
                Assert.Equal(before, CaptureButtonPresenter(button));
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckTextBoxHover(Window window, TextBox textBox, BrushSnapshot before)
    {
        var pointerEntered = false;
        textBox.PointerEntered += (_, _) => pointerEntered = true;
        MoveTo(window, textBox);
        Assert.True(pointerEntered, $"MouseMove did not raise PointerEntered for login field {textBox.Name}.");
        Assert.Equal(before, CaptureTextBoxBrushes(textBox));
    }

    private static BrushSnapshot CaptureTextBoxBrushes(TextBox textBox)
    {
        var part = Assert.Single(textBox.GetVisualDescendants().OfType<Border>(), border => border.Name == "PART_BorderElement");
        return new BrushSnapshot(
            $"TextBox#{textBox.Name}",
            Describe(part.Background),
            Describe(part.BorderBrush),
            Describe(textBox.Foreground));
    }

    private static BrushSnapshot CaptureButtonPresenter(Button button)
    {
        var presenter = Assert.Single(button.GetVisualDescendants().OfType<ContentPresenter>(), part => part.Name == "PART_ContentPresenter");
        return new BrushSnapshot(
            $"Button#{button.Name ?? button.GetType().Name}",
            Describe(presenter.Background),
            Describe(presenter.BorderBrush),
            Describe(presenter.Foreground));
    }

    private static BrushSnapshot[] CaptureVisualTreeBrushes(Control root) =>
    [
        .. root.GetVisualDescendants()
            .OfType<Control>()
            .Prepend(root)
            .Select(control =>
            {
                var brushes = CaptureBrushes(control);
                return brushes with { Name = $"{control.GetType().Name}#{control.Name}" };
            })
    ];

    private static BrushSnapshot CaptureBrushes(Control control)
    {
        return control switch
        {
            Border border => new BrushSnapshot(string.Empty, Describe(border.Background), Describe(border.BorderBrush), null),
            Panel panel => new BrushSnapshot(string.Empty, Describe(panel.Background), null, null),
            TemplatedControl templated => new BrushSnapshot(string.Empty, Describe(templated.Background), Describe(templated.BorderBrush), Describe(templated.Foreground)),
            TextBlock text => new BrushSnapshot(string.Empty, null, null, Describe(text.Foreground)),
            _ => default
        };
    }

    private static string? Describe(IBrush? brush) => brush switch
    {
        null => null,
        ISolidColorBrush solid => solid.Color.ToString(),
        _ => brush.ToString()
    };

    private static double Luminance(string? colorText)
    {
        if (!Color.TryParse(colorText, out var color))
            throw new InvalidOperationException($"Expected a solid color brush, received '{colorText}'.");

        return 0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B;
    }

    private static void MoveTo(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
    }

    private static void MoveAway(Window window)
    {
        window.MouseMove(new Point(1, 1), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void SaveSmokeScreenshot(Window window, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("RUNIA_SMOKE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        Directory.CreateDirectory(directory);
        var size = window.Bounds.Size;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)),
            new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(IOPath.Combine(directory, fileName));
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
        startInfo.ArgumentList.Add(typeof(HoverEffectsHeadlessTests).Assembly.Location);
        startInfo.ArgumentList.Add("-class");
        startInfo.ArgumentList.Add(typeof(HoverEffectsHeadlessTests).FullName!);
        startInfo.Environment[ChildProcessVariable] = "1";
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start headless hover test process.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException("Headless hover test process did not finish in time.");
        }

        var standardOutput = output.GetAwaiter().GetResult();
        Assert.True(process.ExitCode == 0, $"Headless hover test failed:\n{standardOutput}\n{error.GetAwaiter().GetResult()}");
        Assert.Contains("Total: 1", standardOutput);
    }

    private readonly record struct BrushSnapshot(string Name, string? Background, string? Border, string? Foreground);

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Avalonia bindings resolve these members from the test DataContext instance.")]
    private sealed class ShellModel
    {
        public bool IsLaunching => false;
        public string CurrentStatus => string.Empty;
        public string CurrentFileName => string.Empty;
        public ICommand MinimizeCommand { get; } = new TestCommand();
        public ICommand CloseCommand { get; } = new TestCommand();
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Avalonia bindings resolve these members from the test DataContext instance.")]
    private sealed class LoginModel
    {
        public string Username => "fake.user";
        public string Password => "fake-password";
        public bool RememberMe { get; set; } = true;
        public bool IsLoading => false;
        public ICommand LoginCommand { get; } = new TestCommand();
        public ICommand ForgotPasswordCommand { get; } = new TestCommand();
        public ICommand RegisterCommand { get; } = new TestCommand();
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Avalonia bindings resolve these members from the test DataContext instance.")]
    private sealed class SettingsModel
    {
        public string ThemeModeText => "Тёмная тема";
        public string ThemeHintText => "Тестовая палитра";
        public bool IsDarkMode => true;
        public string[] ThemePalettes => ["Тёмная"];
        public string SelectedThemePalette => "Тёмная";
        public string SkinRenderHint => "Тестовый рендер";
        public string[] SkinRenderModes => ["OpenGL"];
        public string SkinRenderMode => "OpenGL";
        public bool EnableSkinSsaa => false;
        public bool EnableSkinFxaa => false;
        public bool IsFullscreen => false;
        public string JvmArgs => "-Xmx4G";
        public string GamePath => @"C:\Games\Runia";
        public ICommand BrowsePathCommand { get; } = new TestCommand();
        public bool AutoUpdate => true;
        public string LatestVersion => "1.8.2";
        public bool IsCheckingUpdates => false;
        public ICommand CheckForUpdatesCommand { get; } = new TestCommand();
        public int RamAmount => 8;
        public bool ShowConsole => false;
        public bool AutoClose => false;
    }

    private sealed class TestCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) { }
    }
}
