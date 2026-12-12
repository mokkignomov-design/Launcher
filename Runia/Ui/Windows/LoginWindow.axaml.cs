using Avalonia.Controls;
using Avalonia.Input;
using Runia.ViewModels.Windows;

namespace Runia.Ui.Windows
{
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
            Opened += OnWindowOpened;
        }

        private void OnWindowOpened(object? sender, EventArgs e)
        {
            if (DataContext is LoginWindowViewModel viewModel)
                viewModel.InitializeCommand.Execute(LoginContentHost);
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
    }
}
