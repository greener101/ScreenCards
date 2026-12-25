using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace ScreenCards;

internal sealed class ScreenshotEditor : Window
{
    private enum Tool { Pencil, Brush, Crop }

    private readonly string _path;
    private readonly int _quality;
    private readonly Canvas _canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Stack<Action> _undo = new();
    private readonly ComboBox _tools = new() { ItemsSource = Enum.GetValues<Tool>(), SelectedIndex = 0, Width = 82 };
    private readonly ComboBox _width = new() { ItemsSource = new[] { 2, 4, 8, 16, 24, 40 }, SelectedIndex = 1, Width = 60 };
    private readonly Button _color = new() { Content = "Color" };
    private readonly Button _apply = new() { Content = "Apply crop", IsEnabled = false };
    private readonly Button _cancel = new() { Content = "Cancel crop", IsEnabled = false };
    private readonly Button _save = new() { Content = "💾 Save", IsEnabled = false };
    private readonly Button _undoButton = new() { Content = "Undo", IsEnabled = false };
    private readonly Rectangle _selection = new() { Fill = new SolidColorBrush(Color.FromArgb(65, 0, 155, 195)), Stroke = Brushes.White };
    private BitmapSource _bitmap;
    private Color _ink = Colors.Crimson;
    private Polyline? _stroke;
    private Point _start;
    private Rect? _crop;

    public BitmapSource? SavedImage { get; private set; }

    public ScreenshotEditor(string path, BitmapSource bitmap, int quality, CardWindow card)
    {
        _path = path;
        _quality = quality;
        _bitmap = bitmap;
        Owner = card;
        Title = $"ScreenCards — {System.IO.Path.GetFileName(path)}";
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ResizeMode = ResizeMode.CanResize;
        var work = Forms.Screen.FromHandle(new WindowInteropHelper(card).Handle).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(card);
        int width = work.Width * 5 / 6, height = work.Height * 5 / 6;
        Width = width / dpi.DpiScaleX;
        Height = height / dpi.DpiScaleY;
        SourceInitialized += (_, _) => NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero,
            work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder);

        var layout = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(35, 42, 53)) };
        var toolbar = new WrapPanel { Background = Brushes.WhiteSmoke, Margin = new Thickness(0) };
        DockPanel.SetDock(toolbar, Dock.Top);
        layout.Children.Add(toolbar);
        var back = new Button { Content = "← Back to card" };
        foreach (var control in new Control[] { back, _tools, _color, _width, _apply, _cancel, _undoButton, _save })
        {
            control.Margin = new Thickness(5);
            control.MinHeight = 32;
            if (control is Button) control.Padding = new Thickness(10, 0, 10, 0);
            toolbar.Children.Add(control);
        }
        _tools.ToolTip = "Drawing or crop tool";
        _width.ToolTip = "Stroke width in image pixels";
        _color.Foreground = new SolidColorBrush(_ink);
        back.Click += (_, _) => Close();
        _color.Click += (_, _) => ChooseColor();
        _tools.SelectionChanged += (_, _) => ClearCrop();
        _apply.Click += (_, _) => ApplyCrop();
        _cancel.Click += (_, _) => ClearCrop();
        _undoButton.Click += (_, _) => Undo();
        _save.Click += (_, _) => Save();

        _canvas.Children.Add(_image);
        ShowBitmap(bitmap);
        _canvas.Cursor = Cursors.Cross;
        _canvas.MouseLeftButtonDown += StartGesture;
        _canvas.MouseMove += (_, e) => ExtendGesture(e.GetPosition(_canvas));
        _canvas.MouseLeftButtonUp += FinishGesture;
        _canvas.LostMouseCapture += (_, _) =>
        {
            if (_stroke != null) _canvas.Children.Remove(_stroke);
            _stroke = null;
        };
        layout.Children.Add(new Viewbox { Child = _canvas, Stretch = Stretch.Uniform, Margin = new Thickness(12) });
        Content = layout;
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => Save(), (_, e) => e.CanExecute = _undo.Count > 0));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (_, _) => Undo(), (_, e) => e.CanExecute = _undo.Count > 0));
    }

    private void ShowBitmap(BitmapSource bitmap)
    {
        _bitmap = bitmap;
        _image.Source = bitmap;
        _canvas.Width = _image.Width = bitmap.PixelWidth;
        _canvas.Height = _image.Height = bitmap.PixelHeight;
        _selection.StrokeThickness = Math.Max(2, bitmap.PixelWidth / 600.0);
    }

    private void ChooseColor()
    {
        using var picker = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(_ink.R, _ink.G, _ink.B) };
        if (picker.ShowDialog() != Forms.DialogResult.OK) return;
        _ink = Color.FromRgb(picker.Color.R, picker.Color.G, picker.Color.B);
        _color.Foreground = new SolidColorBrush(_ink);
    }

    private Point Clamp(Point point) => new(Math.Clamp(point.X, 0, _bitmap.PixelWidth), Math.Clamp(point.Y, 0, _bitmap.PixelHeight));

    private void StartGesture(object sender, MouseButtonEventArgs e)
    {
        if (!_canvas.CaptureMouse()) return;
        _start = Clamp(e.GetPosition(_canvas));
        if (_tools.SelectedItem is Tool.Crop)
        {
            ClearCrop();
            return;
        }
        double width = (int)_width.SelectedItem;
        _stroke = new Polyline
        {
            Stroke = new SolidColorBrush(_ink),
            StrokeThickness = _tools.SelectedItem is Tool.Brush ? width * 2 : width,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Points = new PointCollection { _start, new Point(_start.X + 0.01, _start.Y) }
        };
        _canvas.Children.Add(_stroke);
    }

    private void ExtendGesture(Point point)
    {
        if (!_canvas.IsMouseCaptured) return;
        point = Clamp(point);
        if (_stroke is { } stroke)
        {
            if (stroke.Points[^1] != point) stroke.Points.Add(point);
        }
        else if (_tools.SelectedItem is Tool.Crop)
        {
            var rect = new Rect(_start, point);
            _crop = rect;
            Canvas.SetLeft(_selection, rect.X);
            Canvas.SetTop(_selection, rect.Y);
            _selection.Width = rect.Width;
            _selection.Height = rect.Height;
            if (!_canvas.Children.Contains(_selection)) _canvas.Children.Add(_selection);
            _apply.IsEnabled = rect.Width >= 1 && rect.Height >= 1;
            _cancel.IsEnabled = true;
        }
    }

    private void FinishGesture(object sender, MouseButtonEventArgs e)
    {
        if (!_canvas.IsMouseCaptured) return;
        ExtendGesture(e.GetPosition(_canvas));
        if (_stroke is { } stroke) _undo.Push(() => _canvas.Children.Remove(stroke));
        _stroke = null;
        _canvas.ReleaseMouseCapture();
        UpdateActions();
    }

    private void ClearCrop()
    {
        _canvas.Children.Remove(_selection);
        _crop = null;
        _apply.IsEnabled = _cancel.IsEnabled = false;
    }

    private void ApplyCrop()
    {
        if (_crop is not { } rect || !_apply.IsEnabled) return;
        int x = (int)Math.Floor(rect.Left), y = (int)Math.Floor(rect.Top);
        var bounds = new Int32Rect(x, y, (int)Math.Ceiling(rect.Right) - x, (int)Math.Ceiling(rect.Bottom) - y);
        var cropped = new CroppedBitmap(RenderImage(), bounds);
        ClearCrop();
        var previous = _bitmap;
        var strokes = _canvas.Children.OfType<Polyline>().ToArray();
        foreach (var stroke in strokes) _canvas.Children.Remove(stroke);
        ShowBitmap(cropped);
        _undo.Push(() =>
        {
            ShowBitmap(previous);
            foreach (var stroke in strokes) _canvas.Children.Add(stroke);
        });
        UpdateActions();
    }

    private BitmapSource RenderImage()
    {
        var strokes = _canvas.Children.OfType<Polyline>().ToArray();
        if (strokes.Length == 0) return _bitmap;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawImage(_bitmap, new Rect(0, 0, _bitmap.PixelWidth, _bitmap.PixelHeight));
            foreach (var stroke in strokes)
            {
                var pen = new Pen(stroke.Stroke, stroke.StrokeThickness)
                {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                };
                var geometry = new StreamGeometry();
                using (var figure = geometry.Open())
                {
                    figure.BeginFigure(stroke.Points[0], false, false);
                    figure.PolyLineTo(stroke.Points.Skip(1).ToArray(), true, true);
                }
                context.DrawGeometry(null, pen, geometry);
            }
        }
        var result = new RenderTargetBitmap(_bitmap.PixelWidth, _bitmap.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(drawing);
        result.Freeze();
        return result;
    }

    private void Undo()
    {
        ClearCrop();
        if (_undo.TryPop(out var action)) action();
        UpdateActions();
    }

    private void UpdateActions() => _save.IsEnabled = _undoButton.IsEnabled = _undo.Count != 0;

    private bool Save()
    {
        if (_undo.Count == 0) return true;
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var result = RenderImage();
            BitmapEncoder encoder = System.IO.Path.GetExtension(_path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = Math.Clamp(_quality, 1, 100) },
                ".bmp" => new BmpBitmapEncoder(),
                _ => new PngBitmapEncoder()
            };
            encoder.Frames.Add(BitmapFrame.Create(result));
            BitmapFrame saved;
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
                encoder.Save(stream);
            using (var stream = File.OpenRead(temporary))
                saved = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            File.Replace(temporary, _path, null);
            SavedImage = saved;
            ClearCrop();
            foreach (var stroke in _canvas.Children.OfType<Polyline>().ToArray()) _canvas.Children.Remove(stroke);
            ShowBitmap(saved);
            _undo.Clear();
            UpdateActions();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save the screenshot", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_undo.Count != 0)
        {
            var answer = MessageBox.Show(this, "Save changes before returning to the card?",
                "ScreenCards", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            e.Cancel = answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Save());
        }
        base.OnClosing(e);
    }
}
