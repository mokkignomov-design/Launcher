using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Runia.Ui.Pages.Controls
{
    /// <summary>
    /// Логика взаимодействия для NotificationOverlay.xaml
    /// </summary>
    public partial class NotificationOverlay : UserControl
    {
        private readonly DispatcherTimer _spinnerTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        private double _spinnerAngle;
        private bool _isAttached;

        public NotificationOverlay()
        {
            InitializeComponent();
            _spinnerTimer.Tick += OnSpinnerTick;
            LoadingVisualRoot.PropertyChanged += OnLoadingVisualPropertyChanged;
            AttachedToVisualTree += (_, _) =>
            {
                _isAttached = true;
                UpdateSpinnerTimer();
            };
            DetachedFromVisualTree += (_, _) =>
            {
                _isAttached = false;
                _spinnerTimer.Stop();
            };
        }

        private void OnLoadingVisualPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.IsVisibleProperty)
                UpdateSpinnerTimer();
        }

        private void UpdateSpinnerTimer()
        {
            if (_isAttached && LoadingVisualRoot.IsVisible)
                _spinnerTimer.Start();
            else
                _spinnerTimer.Stop();
        }

        private void OnSpinnerTick(object? sender, EventArgs e)
        {
            _spinnerAngle = (_spinnerAngle + 12) % 360;
            if (SpinnerArc.RenderTransform is RotateTransform rotation)
                rotation.Angle = _spinnerAngle;
        }
    }
}
