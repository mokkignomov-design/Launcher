using Avalonia.Controls;

namespace Runia.Ui.PagesMain
{
    public partial class SideBarPage : UserControl
    {
        public SideBarPage()
        {
            InitializeComponent();
            PointerEntered += (_, _) => SetExpanded(true);
            PointerExited += (_, _) => SetExpanded(false);
            SetExpanded(false);
        }

        private void SetExpanded(bool expanded)
        {
            SidebarBorder.Width = expanded ? 230 : 70;
            UniaTextBlock.Width = expanded ? 80 : 0;
            UniaTextBlock.Opacity = expanded ? 1 : 0;

            var labelOpacity = expanded ? 1 : 0;
            ProfileLabel.Opacity = labelOpacity;
            HomeLabel.Opacity = labelOpacity;
            ServersLabel.Opacity = labelOpacity;
            SettingsLabel.Opacity = labelOpacity;
            LogoutLabel.Opacity = labelOpacity;
        }
    }
}
