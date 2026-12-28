using Avalonia.Controls;
using Runia.ViewModels.Main;

namespace Runia.Ui.PagesMain
{
    public partial class SettingsPage : UserControl
    {
        public SettingsPage()
        {
            InitializeComponent();
        }

        public SettingsPage(SettingsViewModel viewModel) : this()
        {
            DataContext = viewModel;
        }
    }
}