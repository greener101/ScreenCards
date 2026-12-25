using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace ScreenCards;

internal sealed partial class ScreenshotEditor
{
    private enum CropHit { Outside, Inside, TopLeft, TopRight, BottomLeft, BottomRight }
    private readonly ShapePath _cropShade = new() { Fill = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), IsHitTestVisible = false };
    private readonly ShapePath _cropFrame = new() { Stroke = Brushes.White, IsHitTestVisible = false };
    private readonly ShapePath _cropHandles = new() { Stroke = Brushes.Black, Fill = Brushes.White, IsHitTestVisible = false };
    private CropHit _cropDrag;
    private Rect _cropBeforeDrag;
    private ShapePath? _shapePreview;
    private readonly TextBox _text = new() { Width = 150, Height = 36, ToolTip = "Enter text, then click the image to place it" };
    private readonly ComboBox _font = new() { Width = 112, Height = 36, ToolTip = "Font family" };
    private readonly ComboBox _fontSize = new() { Width = 66, Height = 36, ToolTip = "Text size in image pixels" };

    private double CropUnit
    {
        get
        {
            if (PresentationSource.FromVisual(_canvas) == null) return 1;
            var transform = _canvas.TransformToAncestor(this);
            var scale = (transform.Transform(new Point(1, 0)) - transform.Transform(new Point(0, 0))).Length;
            return scale > 0 ? 1 / scale : 1;
        }
    }

    private static IEnumerable<(CropHit Hit, Point Point)> CropCorners(Rect rect)
    {
        yield return (CropHit.TopLeft, rect.TopLeft);
        yield return (CropHit.TopRight, rect.TopRight);
        yield return (CropHit.BottomLeft, rect.BottomLeft);
        yield return (CropHit.BottomRight, rect.BottomRight);
    }

    private CropHit HitCrop(Point point)
    {
        if (_crop is not { Width: >= 1, Height: >= 1 } rect) return CropHit.Outside;
        double radius = Math.Min(9 * CropUnit, Math.Min(rect.Width, rect.Height) / 3);
        foreach (var corner in CropCorners(rect))
            if (Math.Abs(corner.Point.X - point.X) <= radius && Math.Abs(corner.Point.Y - point.Y) <= radius)
                return corner.Hit;
        return rect.Contains(point) ? CropHit.Inside : CropHit.Outside;
    }

    private void UpdateEditorCursor(Point point)
    {
        _canvas.Cursor = _activeTool switch
        {
            Tool.Crop => HitCrop(point) switch
            {
                CropHit.Inside => Cursors.SizeAll,
                CropHit.TopLeft or CropHit.BottomRight => Cursors.SizeNWSE,
                CropHit.TopRight or CropHit.BottomLeft => Cursors.SizeNESW,
                _ => Cursors.Cross
            },
            Tool.Text => Cursors.IBeam,
            _ => Cursors.Cross
        };
    }

    private void StartCropGesture(Point point, int clicks)
    {
        _cropDrag = HitCrop(point);
        if (clicks == 2 && _cropDrag != CropHit.Outside)
        {
            ApplyCrop();
            UpdateEditorCursor(point);
            return;
        }
        if (!_canvas.CaptureMouse()) return;
        _start = point;
        _cropBeforeDrag = _crop ?? Rect.Empty;
        if (_cropDrag == CropHit.Outside) ClearCrop();
    }

    private void ExtendCropGesture(Point point)
    {
        var rect = _cropBeforeDrag;
        Rect selection;
        if (_cropDrag == CropHit.Inside)
        {
            var x = Math.Clamp(rect.X + point.X - _start.X, 0, _bitmap.PixelWidth - rect.Width);
            var y = Math.Clamp(rect.Y + point.Y - _start.Y, 0, _bitmap.PixelHeight - rect.Height);
            selection = new Rect(x, y, rect.Width, rect.Height);
        }
        else if (_cropDrag == CropHit.Outside)
        {
            selection = new Rect(_start, point);
        }
        else
        {
            var (moving, fixedPoint) = _cropDrag switch
            {
                CropHit.TopLeft => (rect.TopLeft, rect.BottomRight),
                CropHit.TopRight => (rect.TopRight, rect.BottomLeft),
                CropHit.BottomLeft => (rect.BottomLeft, rect.TopRight),
                _ => (rect.BottomRight, rect.TopLeft)
            };
            selection = new Rect(Clamp(moving + (point - _start)), fixedPoint);
        }
        _crop = selection;
        _apply.IsEnabled = selection.Width >= 1 && selection.Height >= 1;
        _cancel.IsEnabled = true;
        UpdateCropOverlay();
    }

    private void UpdateCropOverlay()
    {
        if (_activeTool != Tool.Crop)
        {
            _canvas.Children.Remove(_cropShade);
            _canvas.Children.Remove(_cropFrame);
            _canvas.Children.Remove(_cropHandles);
            return;
        }
        var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
        shade.Children.Add(new RectangleGeometry(new Rect(0, 0, _bitmap.PixelWidth, _bitmap.PixelHeight)));
        var handles = new GeometryGroup();
        var frame = Geometry.Empty;
        double unit = CropUnit;
        if (_crop is { Width: >= 1, Height: >= 1 } rect)
        {
            frame = new RectangleGeometry(rect);
            shade.Children.Add(frame);
            double radius = Math.Min(4 * unit, Math.Min(rect.Width, rect.Height) / 4);
            foreach (var corner in CropCorners(rect))
            {
                var center = corner.Point;
                handles.Children.Add(new RectangleGeometry(new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2)));
            }
        }
        _cropShade.Data = shade;
        _cropFrame.Data = frame;
        _cropHandles.Data = handles;
        _cropFrame.StrokeThickness = 1.25 * unit;
        _cropHandles.StrokeThickness = unit;
        foreach (var overlay in new[] { _cropShade, _cropFrame, _cropHandles })
        {
            if (_canvas.Children.Contains(overlay)) continue;
            Panel.SetZIndex(overlay, 1);
            _canvas.Children.Add(overlay);
        }
    }

    private StackPanel BuildTextOptions()
    {
        _text.SetResourceReference(StyleProperty, "ScreenTextBoxStyle");
        System.Windows.Automation.AutomationProperties.SetName(_text, "Text to place");
        _font.SetResourceReference(StyleProperty, "ScreenComboStyle");
        _fontSize.SetResourceReference(StyleProperty, "ScreenComboStyle");
        var installed = Fonts.SystemFontFamilies.Select(family => family.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var families = new[] { "Segoe UI", "Arial", "Calibri", "Tahoma", "Georgia", "Times New Roman", "Consolas" }
            .Where(installed.Contains).ToArray();
        _font.ItemsSource = families.Length == 0 ? new[] { SystemFonts.MessageFontFamily.Source } : families;
        _font.SelectedIndex = 0;
        _fontSize.ItemsSource = new[] { 12, 16, 24, 32, 48, 64, 96 };
        _fontSize.SelectedItem = 32;
        var label = new Label { Content = "Text", VerticalContentAlignment = VerticalAlignment.Center, Target = _text };
        return Group(label, _text, _font, _fontSize);
    }

    private void PlaceText(Point point)
    {
        if (string.IsNullOrWhiteSpace(_text.Text))
        {
            _text.Focus();
            return;
        }
        var brush = new SolidColorBrush(_ink);
        var formatted = new FormattedText(_text.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface((string)_font.SelectedItem), (int)_fontSize.SelectedItem, brush, 1.0);
        ReplaceBitmap(RenderImage(new GeometryDrawing(brush, null, formatted.BuildGeometry(point))));
    }

    private void BeginShapePreview()
    {
        _shapePreview = new ShapePath
        {
            Stroke = new SolidColorBrush(_ink), StrokeThickness = (int)_width.SelectedItem,
            StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false
        };
        _canvas.Children.Add(_shapePreview);
    }

    private void UpdateShapePreview(Point point)
    {
        if (_shapePreview == null) return;
        if (_activeTool is Tool.Circle or Tool.Square)
        {
            var size = Math.Min(Math.Abs(point.X - _start.X), Math.Abs(point.Y - _start.Y));
            point = new Point(_start.X + Math.CopySign(size, point.X - _start.X), _start.Y + Math.CopySign(size, point.Y - _start.Y));
        }
        var rect = new Rect(_start, point);
        _shapePreview.Data = rect.Width < 1 || rect.Height < 1 ? Geometry.Empty : _activeTool switch
        {
            Tool.Circle => new EllipseGeometry(rect),
            Tool.Square => new RectangleGeometry(rect),
            Tool.Triangle => Polygon(new Point(rect.X + rect.Width / 2, rect.Top), rect.BottomRight, rect.BottomLeft),
            _ => Polygon(Enumerable.Range(0, 10).Select(i =>
            {
                var angle = -Math.PI / 2 + i * Math.PI / 5;
                double radius = i % 2 == 0 ? 0.5 : 0.22;
                return new Point(rect.X + rect.Width * (0.5 + radius * Math.Cos(angle)),
                    rect.Y + rect.Height * (0.5 + radius * Math.Sin(angle)));
            }).ToArray())
        };
    }

    private static StreamGeometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.BeginFigure(points[0], false, true);
        context.PolyLineTo(points.Skip(1).ToArray(), true, false);
        return geometry;
    }

    private void CommitShape()
    {
        if (_shapePreview is not { } shape) return;
        CancelShapePreview();
        if (shape.Data == null || shape.Data.IsEmpty()) return;
        var pen = new Pen(shape.Stroke, shape.StrokeThickness) { LineJoin = PenLineJoin.Round };
        ReplaceBitmap(RenderImage(new GeometryDrawing(null, pen, shape.Data)));
    }

    private void CancelShapePreview()
    {
        if (_shapePreview == null) return;
        _canvas.Children.Remove(_shapePreview);
        _shapePreview = null;
    }

    private static UIElement BuildColorWheel(Action<Color> select)
    {
        const int size = 150;
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var wheelLayout = new Canvas { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        var wheel = new Image { Width = size, Height = size, Cursor = Cursors.Cross, ToolTip = "Choose hue and saturation" };
        var indicator = new Ellipse
        {
            Width = 10, Height = 10, StrokeThickness = 1.5, Stroke = Brushes.White,
            Fill = Brushes.Transparent, IsHitTestVisible = false, Visibility = Visibility.Hidden,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 3, Opacity = 0.9 }
        };
        wheelLayout.Children.Add(wheel);
        wheelLayout.Children.Add(indicator);
        var brightness = new Slider { Minimum = 0, Maximum = 1, Value = 1, Width = size, Margin = new Thickness(0, 6, 0, 0), ToolTip = "Color brightness" };
        brightness.SetResourceReference(StyleProperty, "ScreenSliderStyle");
        Point? picked = null;
        void RefreshWheel()
        {
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (WheelColor(x + 0.5, y + 0.5, size, brightness.Value) is not { } color) continue;
                int offset = (y * size + x) * 4;
                pixels[offset] = color.B;
                pixels[offset + 1] = color.G;
                pixels[offset + 2] = color.R;
                pixels[offset + 3] = 255;
            }
            wheel.Source = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        }
        void Pick(Point point)
        {
            if (WheelColor(point.X, point.Y, size, brightness.Value) is not { } color) return;
            picked = point;
            Canvas.SetLeft(indicator, point.X - indicator.Width / 2);
            Canvas.SetTop(indicator, point.Y - indicator.Height / 2);
            indicator.Visibility = Visibility.Visible;
            select(color);
        }
        wheel.MouseLeftButtonDown += (_, e) => { wheel.CaptureMouse(); Pick(e.GetPosition(wheel)); };
        wheel.MouseMove += (_, e) => { if (wheel.IsMouseCaptured) Pick(e.GetPosition(wheel)); };
        wheel.MouseLeftButtonUp += (_, _) => wheel.ReleaseMouseCapture();
        brightness.ValueChanged += (_, _) =>
        {
            RefreshWheel();
            if (picked is { } point) Pick(point);
        };
        RefreshWheel();
        panel.Children.Add(wheelLayout);
        panel.Children.Add(brightness);
        return panel;
    }

    private static Color? WheelColor(double x, double y, int size, double brightness)
    {
        double dx = 2 * x / size - 1, dy = 1 - 2 * y / size;
        var saturation = Math.Sqrt(dx * dx + dy * dy);
        if (saturation > 1) return null;
        var hue = (Math.Atan2(dy, dx) * 3 / Math.PI + 6) % 6;
        byte Channel(double offset)
        {
            var position = (hue + offset) % 6;
            var mix = Math.Max(0, Math.Min(Math.Min(position, 4 - position), 1));
            return (byte)Math.Round(255 * brightness * (1 - saturation * mix));
        }
        return Color.FromRgb(Channel(5), Channel(3), Channel(1));
    }
}
