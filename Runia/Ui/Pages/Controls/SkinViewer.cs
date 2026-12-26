using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Runia.Services.Common;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Runia.Ui.Pages.Controls;

public sealed class SkinViewer : UserControl
{
    private static readonly TimeSpan TargetFrameInterval = TimeSpan.FromSeconds(1d / 60);
    private const double KeyboardRotationStep = 10;

    public static readonly StyledProperty<Bitmap?> SkinSourceProperty =
        AvaloniaProperty.Register<SkinViewer, Bitmap?>(nameof(SkinSource));
    public static readonly StyledProperty<bool> AutoRotateProperty =
        AvaloniaProperty.Register<SkinViewer, bool>(nameof(AutoRotate), true);
    public static readonly StyledProperty<double> RotationSpeedProperty =
        AvaloniaProperty.Register<SkinViewer, double>(nameof(RotationSpeed), 25);
    public static readonly StyledProperty<TimeSpan> AutoRotateDelayProperty =
        AvaloniaProperty.Register<SkinViewer, TimeSpan>(nameof(AutoRotateDelay), TimeSpan.FromSeconds(4));
    public static readonly StyledProperty<double> MaximumVerticalAngleProperty =
        AvaloniaProperty.Register<SkinViewer, double>(nameof(MaximumVerticalAngle), 70);
    public static readonly StyledProperty<double> MouseSensitivityProperty =
        AvaloniaProperty.Register<SkinViewer, double>(nameof(MouseSensitivity), 1);

    private readonly ManagedSkinRenderer _renderer = new();
    private readonly GpuSkinViewerControl _gpuView = new();
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _placeholder = new()
    {
        Text = "Скин не загружен",
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        Foreground = Brushes.Gray
    };
    private readonly TextBlock _status = new()
    {
        FontSize = 10,
        Foreground = Brushes.White
    };
    private readonly DispatcherTimer _timer = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private WriteableBitmap? _frame;
    private byte[] _framePixels = [];
    private byte[] _skinPixels = [];
    private double _angleX;
    private double _angleY;
    private TimeSpan _lastFrameTime;
    private TimeSpan _lastInteractionTime;
    private Point _lastPointerPosition;
    private bool _isDragging;
    private bool _hasPendingDragFrame;
    private bool _hasSkin;

    public Bitmap? SkinSource
    {
        get => GetValue(SkinSourceProperty);
        set => SetValue(SkinSourceProperty, value);
    }

    public bool AutoRotate
    {
        get => GetValue(AutoRotateProperty);
        set => SetValue(AutoRotateProperty, value);
    }

    public double RotationSpeed
    {
        get => GetValue(RotationSpeedProperty);
        set => SetValue(RotationSpeedProperty, Math.Max(0, value));
    }

    public TimeSpan AutoRotateDelay
    {
        get => GetValue(AutoRotateDelayProperty);
        set => SetValue(AutoRotateDelayProperty, value < TimeSpan.Zero ? TimeSpan.Zero : value);
    }

    public double MaximumVerticalAngle
    {
        get => GetValue(MaximumVerticalAngleProperty);
        set => SetValue(MaximumVerticalAngleProperty, Math.Clamp(value, 0, 90));
    }

    public double MouseSensitivity
    {
        get => GetValue(MouseSensitivityProperty);
        set => SetValue(MouseSensitivityProperty, Math.Max(0, value));
    }

    public SkinViewer()
    {
        Focusable = true;
        ToolTip.SetTip(this, "Перетаскивайте модель мышью; стрелки вращают, Home сбрасывает угол.");

        var root = new Grid { Background = Brushes.Transparent };
        root.Children.Add(_image);
        _gpuView.IsVisible = false;
        _gpuView.GpuReady += OnGpuReady;
        root.Children.Add(_gpuView);
        root.Children.Add(_placeholder);

        var statusBadge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(190, 25, 25, 25)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(10),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Child = _status
        };
        root.Children.Add(statusBadge);
        Content = root;

        UpdateRenderProfile();
        _timer.Tick += OnTimerTick;
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SkinSourceProperty)
            LoadSkinPixels();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SkinRenderSettings.QualityChanged += OnQualityChanged;
        UpdateRenderProfile();
        _lastFrameTime = _clock.Elapsed;
        _lastInteractionTime = _clock.Elapsed;
        _timer.Start();
        RenderFrame();
    }

    private void OnGpuReady(object? sender, EventArgs e) => Dispatcher.UIThread.Post(RenderFrame);

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        _isDragging = false;
        _hasPendingDragFrame = false;
        SkinRenderSettings.QualityChanged -= OnQualityChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            _gpuView.Width = Bounds.Width;
            _gpuView.Height = Bounds.Height;
        }
        _frame = null;
        RenderFrame();
    }

    private void LoadSkinPixels()
    {
        var bitmap = SkinSource;
        if (bitmap is null)
        {
            _hasSkin = false;
            _image.Source = null;
            _placeholder.IsVisible = true;
            _status.Text = string.Empty;
            RenderFrame();
            return;
        }

        var pixelSize = bitmap.PixelSize;
        if (pixelSize.Width < 64 || pixelSize.Width != pixelSize.Height || pixelSize.Width % 64 != 0)
        {
            _hasSkin = false;
            _image.Source = null;
            _placeholder.Text = "Поддерживаются скины 64×64 или кратного размера";
            _placeholder.IsVisible = true;
            _status.Text = string.Empty;
            return;
        }

        var skinPixels = new byte[checked(pixelSize.Width * pixelSize.Height * 4)];
        using (var bgraBitmap = new WriteableBitmap(pixelSize, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul))
        using (var framebuffer = bgraBitmap.Lock())
        {
            bitmap.CopyPixels(framebuffer, AlphaFormat.Unpremul);
            for (var y = 0; y < pixelSize.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes), skinPixels, y * pixelSize.Width * 4, pixelSize.Width * 4);
            }
        }
        _skinPixels = skinPixels;
        _renderer.SetSkin(skinPixels, pixelSize.Width, pixelSize.Height);
        _gpuView.SetSkin(skinPixels, pixelSize.Width, pixelSize.Height);
        _gpuView.SetAntiAliasing(SkinRenderSettings.EnableFxaa, SkinRenderSettings.EnableSsaa);
        _placeholder.Text = string.Empty;
        _placeholder.IsVisible = false;
        _hasSkin = true;
        _frame = null;
        _lastFrameTime = _clock.Elapsed;
        RenderFrame();
    }

    private void OnQualityChanged(object? sender, EventArgs e)
    {
        _gpuView.SetAntiAliasing(SkinRenderSettings.EnableFxaa, SkinRenderSettings.EnableSsaa);
        UpdateRenderProfile();
        _frame = null;
        RenderFrame();
    }

    private void UpdateRenderProfile()
    {
        _timer.Interval = TargetFrameInterval;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        var elapsed = now - _lastFrameTime;
        _lastFrameTime = now;
        if (!_hasSkin)
            return;

        if (_isDragging)
        {
            if (_hasPendingDragFrame)
            {
                _hasPendingDragFrame = false;
                RenderFrame();
            }
            return;
        }

        if (AutoRotate && now - _lastInteractionTime >= AutoRotateDelay)
        {
            UpdateRotation(_angleX, _angleY + RotationSpeed * elapsed.TotalSeconds, requestGpuFrame: false);
            RenderFrame();
        }
    }

    private void RenderFrame()
    {
        if (!_hasSkin || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var gpuInitializing = false;
        if (SkinRenderSettings.Current == SkinRenderQuality.Gpu)
        {
            if (_gpuView.IsGpuReady || _gpuView.IsGpuInitializing)
            {
                _gpuView.Width = Bounds.Width;
                _gpuView.Height = Bounds.Height;
                var wasVisible = _gpuView.IsVisible;
                _gpuView.IsVisible = true;
                if (!wasVisible)
                    _gpuView.RequestFreshFrame();

                if (_gpuView.IsGpuReady)
                {
                    _gpuView.SetRotation(_angleX, _angleY);
                    _image.IsVisible = false;
                    _status.Text = "Аппаратный (OpenGL)";
                    return;
                }

                gpuInitializing = _gpuView.IsGpuInitializing;
                if (gpuInitializing)
                    _gpuView.SetRotation(_angleX, _angleY);
                _image.IsVisible = true;
            }
            else
            {
                _gpuView.IsVisible = false;
                _image.IsVisible = true;
            }
        }
        else
        {
            _gpuView.IsVisible = false;
            _image.IsVisible = true;
        }

        var resolutionScale = GetResolutionScale(SkinRenderSettings.Current);
        var width = Math.Max(1, (int)Math.Ceiling(Math.Min(320, Bounds.Width) * resolutionScale));
        var height = Math.Max(1, (int)Math.Ceiling(Math.Min(400, Bounds.Height) * resolutionScale));
        if (_frame is null || _frame.PixelSize.Width != width || _frame.PixelSize.Height != height)
        {
            _frame?.Dispose();
            _frame = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            _framePixels = new byte[checked(width * height * 4)];
            _image.Source = _frame;
        }

        var renderStart = Stopwatch.GetTimestamp();
        _renderer.Render(_framePixels, width, height, _angleX, _angleY);
        using (var framebuffer = _frame.Lock())
        {
            var rowBytes = width * 4;
            if (framebuffer.RowBytes == rowBytes)
            {
                Marshal.Copy(_framePixels, 0, framebuffer.Address, _framePixels.Length);
            }
            else
            {
                for (var y = 0; y < height; y++)
                    Marshal.Copy(_framePixels, y * rowBytes, IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes), rowBytes);
            }
        }
        var renderTime = Stopwatch.GetElapsedTime(renderStart);
        var modeLabel = SkinRenderSettings.Current switch
        {
            SkinRenderQuality.Performance => "Быстрый",
            SkinRenderQuality.Gpu => "CPU fallback",
            _ => "Детальный"
        };
        if (SkinRenderSettings.Current == SkinRenderQuality.Gpu)
            modeLabel = _gpuView.HasGpuFailure
                ? $"CPU fallback · {_gpuView.LastError}"
                : gpuInitializing && _gpuView.LastError == "OpenGL-контекст пересоздаётся"
                    ? "GPU · перезапуск контекста"
                    : "GPU · инициализация";
        _status.Text = $"{modeLabel} · {renderTime.TotalMilliseconds:0.0} мс";
        _image.InvalidateVisual();
    }

    private static double GetResolutionScale(SkinRenderQuality quality) => quality switch
    {
        SkinRenderQuality.Performance => 0.5,
        SkinRenderQuality.Detailed or SkinRenderQuality.Gpu => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, "Unknown skin rendering quality.")
    };

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_hasSkin || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _isDragging = true;
        _lastPointerPosition = e.GetPosition(this);
        _lastFrameTime = _clock.Elapsed;
        _lastInteractionTime = _lastFrameTime;
        e.Pointer.Capture(this);
        Focus();
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging)
            return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Pointer.Capture(null);
            EndDragging();
            return;
        }

        var position = e.GetPosition(this);
        UpdateRotation(
            _angleX + (position.Y - _lastPointerPosition.Y) * MouseSensitivity,
            _angleY + (position.X - _lastPointerPosition.X) * MouseSensitivity);
        _lastPointerPosition = position;
        _lastInteractionTime = _clock.Elapsed;
        _hasPendingDragFrame = true;
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
            return;

        e.Pointer.Capture(null);
        EndDragging();
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDragging();

    private void EndDragging()
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        _lastFrameTime = _clock.Elapsed;
        _lastInteractionTime = _clock.Elapsed;
        if (_hasPendingDragFrame)
        {
            _hasPendingDragFrame = false;
            RenderFrame();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_hasSkin)
            return;

        switch (e.Key)
        {
            case Key.Left:
                UpdateRotation(_angleX, _angleY - KeyboardRotationStep, requestGpuFrame: false);
                break;
            case Key.Right:
                UpdateRotation(_angleX, _angleY + KeyboardRotationStep, requestGpuFrame: false);
                break;
            case Key.Up:
                UpdateRotation(_angleX - KeyboardRotationStep, _angleY, requestGpuFrame: false);
                break;
            case Key.Down:
                UpdateRotation(_angleX + KeyboardRotationStep, _angleY, requestGpuFrame: false);
                break;
            case Key.Home:
                UpdateRotation(0, 0, requestGpuFrame: false);
                break;
            default:
                return;
        }

        _lastFrameTime = _clock.Elapsed;
        _lastInteractionTime = _lastFrameTime;
        _hasPendingDragFrame = false;
        RenderFrame();
        e.Handled = true;
    }

    private void UpdateRotation(double angleX, double angleY, bool requestGpuFrame = true)
    {
        _angleX = Math.Clamp(angleX, -MaximumVerticalAngle, MaximumVerticalAngle);
        _angleY = angleY % 360;
        if (_angleY < 0)
            _angleY += 360;

        if (requestGpuFrame && SkinRenderSettings.Current == SkinRenderQuality.Gpu && _gpuView.IsGpuReady)
            _gpuView.SetRotation(_angleX, _angleY);
    }
}
