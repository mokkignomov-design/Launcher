using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Runia.Ui.PagesMain
{
    public partial class HomePage : UserControl
    {
        private const double NewsCardStep = 336;
        private readonly DispatcherTimer _scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
        private double _targetOffset;
        private DateTime _lastWheelInput;
        private bool _snapPending;
        private bool _animationActive;

        public HomePage()
        {
            InitializeComponent();
            _scrollTimer.Tick += ScrollTimer_Tick;
        }

        private void NewsScrollViewer_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            if (sender is not ScrollViewer scrollViewer)
                return;

            var maxOffset = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
            if (!_animationActive)
                _targetOffset = scrollViewer.Offset.X;

            _targetOffset = Math.Clamp(_targetOffset + -e.Delta.Y * NewsCardStep, 0, maxOffset);
            _lastWheelInput = DateTime.UtcNow;
            _snapPending = true;
            _animationActive = true;
            _scrollTimer.Start();
            e.Handled = true;
        }

        private void ScrollTimer_Tick(object? sender, EventArgs e)
        {
            var scrollViewer = NewsScrollViewer;
            var maxOffset = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
            _targetOffset = Math.Clamp(_targetOffset, 0, maxOffset);

            if (_snapPending && DateTime.UtcNow - _lastWheelInput >= TimeSpan.FromMilliseconds(180))
            {
                _targetOffset = Math.Clamp(Math.Round(scrollViewer.Offset.X / NewsCardStep) * NewsCardStep, 0, maxOffset);
                _snapPending = false;
            }

            var currentOffset = scrollViewer.Offset.X;
            var nextOffset = currentOffset + (_targetOffset - currentOffset) * 0.24;
            if (Math.Abs(_targetOffset - nextOffset) < 0.5)
            {
                scrollViewer.Offset = new Vector(_targetOffset, scrollViewer.Offset.Y);
                _scrollTimer.Stop();
                _animationActive = false;
                return;
            }

            scrollViewer.Offset = new Vector(nextOffset, scrollViewer.Offset.Y);
        }
    }
}