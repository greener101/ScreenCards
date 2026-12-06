using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Image = System.Windows.Controls.Image;
using Bitmap = System.Drawing.Bitmap;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;

namespace ScreenCards;

internal sealed class CaptureResultEventArgs(Bitmap bitmap, Rectangle screenBounds) : EventArgs
{
    public Bitmap Bitmap { get; } = bitmap;
    public Rectangle ScreenBounds { get; } = screenBounds;
}

internal sealed class SelectionOverlay : Window
{
    private readonly Bitmap _screenBitmap;
    private readonly Rectangle _screenBounds;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Image _backgroundImage;
    private readonly System.Windows.Shapes.Rectangle _selection = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 2,
        Fill = Brushes.Transparent,
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false
    };
    private readonly System.Windows.Shapes.Rectangle[] _shades = new System.Windows.Shapes.Rectangle[4];
    private readonly Grid _crosshair;
    private Point _start;
    private bool _selecting;

    public Rectangle ScreenBounds => _screenBounds;
    public event EventHandler<CaptureResultEventArgs>? CaptureCompleted;
    public event EventHandler? CancelRequested;

    public SelectionOverlay(Bitmap screenBitmap, Rectangle screenBounds)
    {
        _screenBitmap = (Bitmap)screenBitmap.Clone();
        _screenBounds = screenBounds;

        Title = "ScreenCards — Select area";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.None;
        Background = Brushes.Black;

        _backgroundImage = new Image
        {
            Source = Imaging.ToBitmapSource(_screenBitmap),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        _canvas.Children.Add(_backgroundImage);

        for (var i = 0; i < _shades.Length; i++)
        {
            _shades[i] = new System.Windows.Shapes.Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(125, 0, 0, 0)),
                IsHitTestVisible = false
            };
            _canvas.Children.Add(_shades[i]);
        }
        _canvas.Children.Add(_selection);
        _crosshair = BuildCrosshair();
        _canvas.Children.Add(_crosshair);
        Content = _canvas;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, _screenBounds.Left, _screenBounds.Top,
                _screenBounds.Width, _screenBounds.Height, NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder);
        };
        Loaded += (_, _) => ResizeBackground();
        SizeChanged += (_, _) => ResizeBackground();
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseEnter += (_, _) => _crosshair.Visibility = Visibility.Visible;
        MouseLeave += (_, _) => _crosshair.Visibility = Visibility.Collapsed;
        MouseLeftButtonUp += OnMouseUp;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CancelRequested?.Invoke(this, EventArgs.Empty);
        };
        Closed += (_, _) => _screenBitmap.Dispose();
    }

    private void ResetShade()
    {
        SetRect(_shades[0], 0, 0, ActualWidth, ActualHeight);
        for (var i = 1; i < _shades.Length; i++) SetRect(_shades[i], 0, 0, 0, 0);
    }

    private void ResizeBackground()
    {
        _backgroundImage.Width = ActualWidth;
        _backgroundImage.Height = ActualHeight;
        ResetShade();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _start = Clamp(e.GetPosition(_canvas));
        _selecting = true;
        _selection.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelection(_start);
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var point = Clamp(e.GetPosition(_canvas));
        Canvas.SetLeft(_crosshair, point.X - 15);
        Canvas.SetTop(_crosshair, point.Y - 15);
        if (_selecting) UpdateSelection(point);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_selecting) return;
        _selecting = false;
        ReleaseMouseCapture();

        var end = Clamp(e.GetPosition(_canvas));
        var left = Math.Min(_start.X, end.X);
        var top = Math.Min(_start.Y, end.Y);
        var width = Math.Abs(end.X - _start.X);
        var height = Math.Abs(end.Y - _start.Y);
        if (width < 4 || height < 4)
        {
            CancelRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        var scaleX = _screenBitmap.Width / ActualWidth;
        var scaleY = _screenBitmap.Height / ActualHeight;
        var crop = new Rectangle(
            Math.Clamp((int)Math.Round(left * scaleX), 0, _screenBitmap.Width - 1),
            Math.Clamp((int)Math.Round(top * scaleY), 0, _screenBitmap.Height - 1),
            Math.Clamp((int)Math.Round(width * scaleX), 1, _screenBitmap.Width),
            Math.Clamp((int)Math.Round(height * scaleY), 1, _screenBitmap.Height));
        if (crop.Right > _screenBitmap.Width) crop.Width = _screenBitmap.Width - crop.Left;
        if (crop.Bottom > _screenBitmap.Height) crop.Height = _screenBitmap.Height - crop.Top;

        var result = _screenBitmap.Clone(crop, _screenBitmap.PixelFormat);
        Hide();
        CaptureCompleted?.Invoke(this, new CaptureResultEventArgs(result, _screenBounds));
    }

    private void UpdateSelection(Point current)
    {
        var left = Math.Min(_start.X, current.X);
        var top = Math.Min(_start.Y, current.Y);
        var right = Math.Max(_start.X, current.X);
        var bottom = Math.Max(_start.Y, current.Y);

        SetRect(_selection, left, top, right - left, bottom - top);
        SetRect(_shades[0], 0, 0, ActualWidth, top);
        SetRect(_shades[1], 0, top, left, bottom - top);
        SetRect(_shades[2], right, top, Math.Max(0, ActualWidth - right), bottom - top);
        SetRect(_shades[3], 0, bottom, ActualWidth, Math.Max(0, ActualHeight - bottom));
    }

    private Point Clamp(Point point) => new(
        Math.Clamp(point.X, 0, ActualWidth),
        Math.Clamp(point.Y, 0, ActualHeight));

    private static void SetRect(FrameworkElement element, double left, double top, double width, double height)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        element.Width = Math.Max(0, width);
        element.Height = Math.Max(0, height);
    }

    private static Grid BuildCrosshair()
    {
        var grid = new Grid
        {
            Width = 31,
            Height = 31,
            IsHitTestVisible = false
        };
        var geometry = Geometry.Parse("M15.5,0 L15.5,11 M15.5,20 L15.5,31 M0,15.5 L11,15.5 M20,15.5 L31,15.5");
        grid.Children.Add(new Path
        {
            Data = geometry,
            Stroke = Brushes.Black,
            StrokeThickness = 5,
            StrokeStartLineCap = PenLineCap.Square,
            StrokeEndLineCap = PenLineCap.Square,
            SnapsToDevicePixels = true
        });
        grid.Children.Add(new Path
        {
            Data = geometry,
            Stroke = Brushes.White,
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Square,
            StrokeEndLineCap = PenLineCap.Square,
            SnapsToDevicePixels = true
        });
        grid.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 7,
            Height = 7,
            Stroke = Brushes.Black,
            StrokeThickness = 3,
            Fill = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        });
        return grid;
    }
}
