using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Runia.ViewModels.Windows;

namespace Runia.Ui.Windows
{
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
            MainBorder.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
            Opened += OnWindowOpened;
        }

        private void OnWindowOpened(object? sender, EventArgs e)
        {
            if (DataContext is LoginWindowViewModel viewModel)
                viewModel.InitializeCommand.Execute(LoginContentHost);
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
                || IsInteractiveSource(e.Source as Control))
                return;

            BeginMoveDrag(e);
            e.Handled = true;
        }

        private static bool IsInteractiveSource(Control? source)
        {
            for (StyledElement? current = source; current is not null; current = current.Parent)
            {
                if (current is Button or TextBox or ComboBox or CheckBox or RadioButton or Slider or ToggleSwitch)
                    return true;
            }

            return false;
        }
    }
}
