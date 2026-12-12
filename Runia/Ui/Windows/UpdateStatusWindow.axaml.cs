using Avalonia.Controls;
using Avalonia;

namespace Runia.Ui.Windows
{
    public partial class UpdateStatusWindow : Window
    {
        public UpdateStatusWindow()
        {
            InitializeComponent();
            var screen = Screens.Primary;
            if (screen is not null)
            {
                var scale = screen.Scaling;
                Position = new PixelPoint(
                    screen.WorkingArea.Right - (int)(Width * scale) - (int)(20 * scale),
                    screen.WorkingArea.Bottom - (int)(Height * scale) - (int)(20 * scale));
            }
        }

        public void SetStatus(string status) => StatusText.Text = status;
    }
}
