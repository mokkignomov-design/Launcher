using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Runia.Ui.Windows
{
    public partial class MessageWindow : Window
    {
        public MessageWindow()
        {
            InitializeComponent();
        }

        public MessageWindow(string message, string title) : this()
        {
            MessageTxt.Text = message;
            TitleTxt.Text = title;
        }

        private void CloseClick(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(Close);
    }
}