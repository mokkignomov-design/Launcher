using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    public static readonly StyledProperty<Bitmap?> SkinSourceProperty =
        AvaloniaProperty.Register<SkinViewer, Bitmap?>(nameof(SkinSource));

    private readonly ManagedSkinRenderer _renderer = new();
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
    private double _angleX;
    private double _angleY;
    private TimeSpan _lastFrameTime;
    private Point _lastPointerPosition;
    private bool _isDragging;
    private bool _hasPendingDragFrame;
    private bool _hasSkin;

    public Bitmap? SkinSource
    {
        get => GetValue(SkinSourceProperty);
        set => SetValue(SkinSourceProperty, value);
    }

    public SkinViewer()
    {
        var root = new Grid();
        root.Children.Add(_image);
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
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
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
        _timer.Start();
        RenderFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        SkinRenderSettings.QualityChanged -= OnQualityChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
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
        var pinnedPixels = GCHandle.Alloc(skinPixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, pixelSize.Width, pixelSize.Height), pinnedPixels.AddrOfPinnedObject(), skinPixels.Length, pixelSize.Width * 4);
        }
        finally
        {
            pinnedPixels.Free();
        }
        _renderer.SetSkin(skinPixels, pixelSize.Width, pixelSize.Height);
        _placeholder.Text = string.Empty;
        _placeholder.IsVisible = false;
        _hasSkin = true;
        _frame = null;
        _lastFrameTime = _clock.Elapsed;
        RenderFrame();
    }

    private void OnQualityChanged(object? sender, EventArgs e)
    {
        UpdateRenderProfile();
        _frame = null;
        RenderFrame();
    }

    private void UpdateRenderProfile()
    {
        _timer.Interval = SkinRenderSettings.Current == SkinRenderQuality.Performance
            ? TimeSpan.FromMilliseconds(66)
            : TimeSpan.FromMilliseconds(50);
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

        _angleY = (_angleY + 28 * elapsed.TotalSeconds) % 360;
        RenderFrame();
    }

    private void RenderFrame()
    {
        if (!_hasSkin || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var resolutionScale = SkinRenderSettings.Current == SkinRenderQuality.Performance ? 0.5 : 1;
        var width = Math.Max(1, (int)Math.Ceiling(Math.Min(320, Bounds.Width) * resolutionScale));
        var height = Math.Max(1, (int)Math.Ceiling(Math.Min(400, Bounds.Height) * resolutionScale));
        if (_frame is null || _frame.PixelSize.Width != width || _frame.PixelSize.Height != height)
        {
            _frame?.Dispose();
            _frame = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            _framePixels = new byte[checked(width * height * 4)];
            _image.Source = _frame;
        }

        var renderTimer = Stopwatch.StartNew();
        _renderer.Render(_framePixels, width, height, _angleX, _angleY);
        using (var framebuffer = _frame.Lock())
        {
            for (var y = 0; y < height; y++)
                Marshal.Copy(_framePixels, y * width * 4, IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes), width * 4);
        }
        renderTimer.Stop();
        var modeLabel = SkinRenderSettings.Current == SkinRenderQuality.Performance ? "Быстрый" : "Детальный";
        _status.Text = $"{modeLabel} · {renderTimer.Elapsed.TotalMilliseconds:0.0} мс";
        _image.InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_hasSkin || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _isDragging = true;
        _lastPointerPosition = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDragging || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var position = e.GetPosition(this);
        _angleY = (_angleY + position.X - _lastPointerPosition.X) % 360;
        _angleX = Math.Clamp(_angleX + position.Y - _lastPointerPosition.Y, -70, 70);
        _lastPointerPosition = position;
        _hasPendingDragFrame = true;
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        e.Pointer.Capture(null);
        _lastFrameTime = _clock.Elapsed;
        if (_hasPendingDragFrame)
        {
            _hasPendingDragFrame = false;
            RenderFrame();
        }
        e.Handled = true;
    }
}
