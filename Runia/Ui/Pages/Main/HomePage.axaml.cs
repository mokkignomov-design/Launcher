using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Diagnostics;

namespace Runia.Ui.PagesMain
{
    public partial class HomePage : UserControl
    {
        private const double CardSlotWidth = 336;
        private double _targetOffset;
        private long _lastInput;
        private long _lastFrame;
        private int _animationGeneration;
        private Action<TimeSpan>? _frameCallback;
        private bool _framePending;
        private bool _snapping;
        private bool _pointerDown;
        private bool _settingOffset;
        private bool _attached;

        public static double NewsSlotWidth => CardSlotWidth;

        public HomePage()
        {
            InitializeComponent();
            NewsScrollViewer.PropertyChanged += NewsScrollViewer_PropertyChanged;
            NewsScrollViewer.AddHandler(PointerPressedEvent, NewsPointerPressed, RoutingStrategies.Tunnel, true);
            NewsScrollViewer.AddHandler(PointerReleasedEvent, NewsPointerReleased, RoutingStrategies.Tunnel, true);
            NewsScrollViewer.AddHandler(PointerCaptureLostEvent, NewsPointerCaptureLost, RoutingStrategies.Bubble, true);
            AttachedToVisualTree += (_, _) =>
            {
                _attached = true;
                var generation = ++_animationGeneration;
                _frameCallback = _ => AnimateScroll(generation);
            };
            DetachedFromVisualTree += (_, _) =>
            {
                _attached = false;
                _animationGeneration++;
                _frameCallback = null;
                _framePending = false;
                _snapping = false;
                _pointerDown = false;
            };
        }

        private void NewsArea_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            var width = e.NewSize.Width;
            if (width <= 0 || !double.IsFinite(width)) return;

            var visibleCards = Math.Max(1, (int)Math.Floor(width / CardSlotWidth));
            var index = Math.Round(NewsScrollViewer.Offset.X / NewsSlotWidth);
            NewsScrollViewer.Width = Math.Min(width, CardSlotWidth * visibleCards);
            if (NewsScrollViewer.Offset.X > 0)
                StartSnapping(index * CardSlotWidth);
        }

        private void NewsScrollViewer_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            var delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
            if (delta == 0) return;

            var maximum = Math.Max(0, NewsScrollViewer.Extent.Width - NewsScrollViewer.Viewport.Width);
            var current = _snapping ? _targetOffset : NewsScrollViewer.Offset.X;
            var target = Math.Clamp(current - delta * NewsSlotWidth, 0, maximum);
            if (Math.Abs(target - current) < 0.01) return;

            StartSnapping(target);
            e.Handled = true;
        }

        private void NewsScrollViewer_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == ScrollViewer.OffsetProperty && !_settingOffset && !_pointerDown)
                StartSnapping(NewsScrollViewer.Offset.X);
        }

        private void NewsPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is not Visual source ||
                !(source is Thumb || source.GetVisualAncestors().OfType<Thumb>().Any()))
                return;

            _pointerDown = true;
            _snapping = false;
        }

        private void NewsPointerReleased(object? sender, PointerReleasedEventArgs e) => EndPointerInteraction();

        private void NewsPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndPointerInteraction();

        private void EndPointerInteraction()
        {
            if (!_pointerDown) return;
            _pointerDown = false;
            StartSnapping(NewsScrollViewer.Offset.X);
        }

        private void StartSnapping(double target)
        {
            if (!_attached) return;
            _targetOffset = target;
            _lastInput = Stopwatch.GetTimestamp();
            if (!_snapping)
                _lastFrame = _lastInput;
            _snapping = true;
            RequestScrollFrame();
        }

        private void RequestScrollFrame()
        {
            if (_framePending || _frameCallback is null) return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null) return;
            _framePending = true;
            topLevel.RequestAnimationFrame(_frameCallback);
        }

        private void AnimateScroll(int generation)
        {
            if (generation != _animationGeneration) return;
            _framePending = false;
            if (!_attached || !_snapping || _pointerDown) return;

            var maximum = Math.Max(0, NewsScrollViewer.Extent.Width - NewsScrollViewer.Viewport.Width);
            var target = Math.Clamp(_targetOffset, 0, maximum);
            var now = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(_lastFrame, now).TotalSeconds;
            _lastFrame = now;
            var settledInput = Stopwatch.GetElapsedTime(_lastInput, now) >= TimeSpan.FromMilliseconds(120);
            if (settledInput)
                target = Math.Clamp(Math.Round(target / NewsSlotWidth) * NewsSlotWidth, 0, maximum);

            var current = NewsScrollViewer.Offset.X;
            var next = current + (target - current) * (1 - Math.Exp(-18 * elapsed));
            if (Math.Abs(target - next) < 0.5)
                next = target;

            _settingOffset = true;
            try
            {
                NewsScrollViewer.Offset = new Vector(next, NewsScrollViewer.Offset.Y);
            }
            finally
            {
                _settingOffset = false;
            }

            if (settledInput && Math.Abs(target - next) < 0.01)
                _snapping = false;
            else
                RequestScrollFrame();
        }
    }
}
