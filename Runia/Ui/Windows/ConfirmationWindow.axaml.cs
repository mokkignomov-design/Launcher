using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Runia.Ui.Windows;

public partial class ConfirmationWindow : Window
{
    public ConfirmationWindow()
    {
        InitializeComponent();
    }

    public ConfirmationWindow(string message, string title) : this()
    {
        TitleText.Text = title;
        MessageText.Text = message;
    }

    private void ConfirmClick(object? sender, RoutedEventArgs e) => Close(true);

    private void CancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
