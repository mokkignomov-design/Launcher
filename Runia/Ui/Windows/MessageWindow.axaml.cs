using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Runia.Ui.Windows
{
    public partial class MessageWindow : Window
    {
        public MessageWindow(string message, string title)
        {
            InitializeComponent();
            MessageTxt.Text = message;
            TitleTxt.Text = title.ToUpperInvariant();
        }

        private void CloseClick(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(Close);
    }
}