using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Runia.Ui.Windows
{
    public partial class UpdatePromptWindow : Window
    {
        public UpdatePromptWindow()
        {
            InitializeComponent();
        }

        public UpdatePromptWindow(string version) : this()
        {
            VersionText.Text = $"Версия {version}";
        }

        private void UpdateClick(object? sender, RoutedEventArgs e) => Close(true);
    }
}
