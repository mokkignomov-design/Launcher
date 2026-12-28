using Avalonia.Controls;
using Runia.ViewModels.Main;

namespace Runia.Ui.PagesMain
{
    public partial class UserPage : UserControl
    {
        public UserPage()
        {
            InitializeComponent();
            if (Design.IsDesignMode)
            {
                DataContext = new
                {
                    IsHomeTabSelected = true,
                    IsSecurityTabSelected = false,
                    IsPaymentHistoryTabSelected = false,
                    Username = "Player",
                    PrimaryEmail = "player@example.com",
                    RegDate = "01.01.2026",
                    Balance = "0.00",
                    PlayedHours = 0,
                    Role = "Игрок",
                    Kills = 0,
                    Deaths = 0
                };
            }
        }

        public UserPage(UserViewModel viewModel) : this()
        {
            DataContext = viewModel; // Подвязываем ВьюМодель к интерфейсу
        }

        private void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }
    }
}