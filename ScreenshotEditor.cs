using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace ScreenCards;

internal sealed partial class ScreenshotEditor : Window
{
    private enum Tool { Pencil, Eraser, Crop, Text, Circle, Square, Triangle, Star }

    private readonly string _path;
    private readonly int _quality;
    private readonly AppSettings _settings;
    private readonly Canvas _canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Stack<Action> _undo = new();
    private readonly ComboBox _width = new() { ItemsSource = new[] { 1, 2, 4, 8, 16, 24, 40 }, SelectedIndex = 2, Width = 60 };
    private readonly Ellipse _colorSwatch = new() { Width = 19, Height = 19, Stroke = Brushes.SlateGray, StrokeThickness = 1 };
    private readonly Button _apply = ToolButton("Apply crop", "M4,10 L8,14 16,6", true);
    private readonly Button _cancel = ToolButton("Cancel crop", "M5,5 L15,15 M15,5 L5,15");
    private readonly Button _save = ToolButton("Save", "M4,3 H14 L17,6 V17 H3 V3 Z M6,3 V8 H13 V3 M6,17 V11 H14 V17", true, true);
    private readonly Button _undoButton = ToolButton("Undo", "M8,4 L3,9 8,14 M3,9 H12 A4,4 0 0 1 12,17 H9");
    private Tool _activeTool;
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
        _settings = card.Settings;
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

        var layout = new DockPanel { Background = BrushFromHex("#EDF2F7") };
        var toolbar = BuildToolbar();
        DockPanel.SetDock(toolbar, Dock.Top);
        layout.Children.Add(toolbar);
        _apply.Click += (_, _) => ApplyCrop();
        _cancel.Click += (_, _) => ClearCrop();
        _undoButton.Click += (_, _) => Undo();
        _save.Click += (_, _) => Save();
        _apply.IsEnabled = _cancel.IsEnabled = false;
        UpdateActions();

        _canvas.Children.Add(_image);
        ShowBitmap(bitmap);
        _canvas.Cursor = Cursors.Cross;
        _canvas.MouseLeftButtonDown += StartGesture;
        _canvas.MouseMove += (_, e) =>
        {
            var point = e.GetPosition(_canvas);
            if (_canvas.IsMouseCaptured) ExtendGesture(point);
            else UpdateEditorCursor(point);
        };
        _canvas.MouseLeftButtonUp += FinishGesture;
        _canvas.LostMouseCapture += (_, _) =>
        {
            if (_stroke != null) _canvas.Children.Remove(_stroke);
            _stroke = null;
            CancelShapePreview();
        };
        var view = new Viewbox { Child = _canvas, Stretch = Stretch.Uniform, Margin = new Thickness(12) };
        view.SizeChanged += (_, _) => UpdateCropOverlay();
        layout.Children.Add(view);
        Content = layout;
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => Save(), (_, e) => e.CanExecute = HasEdits));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (_, _) => Undo(), (_, e) => e.CanExecute = _undo.Count > 0));
    }

    private void ShowBitmap(BitmapSource bitmap)
    {
        _bitmap = bitmap;
        _image.Source = bitmap;
        _canvas.Width = _image.Width = bitmap.PixelWidth;
        _canvas.Height = _image.Height = bitmap.PixelHeight;
        UpdateCropOverlay();
    }

    private UIElement BuildToolbar()
    {
        var toolbar = new WrapPanel();
        var back = ToolButton("Back to card", "M9,4 L3,10 9,16 M3,10 H17", true);
        back.Click += (_, _) => Close();
        toolbar.Children.Add(Group(back));

        var pencil = ToolButton("Pencil", "M3,17 L4,12 13,3 17,7 8,16 Z M11,5 L15,9");
        var eraser = ToolButton("Eraser", "M3,11 L11,3 17,9 9,17 H7 Z M6,8 L12,14");
        var crop = ToolButton("Crop", "M5,2 V15 H18 M2,5 H15 V18");
        var text = ToolButton("Text", "M3,5 V3 H17 V5 M10,3 V17 M7,17 H13");
        var tools = new Dictionary<Tool, Button>
        {
            [Tool.Pencil] = pencil, [Tool.Eraser] = eraser, [Tool.Crop] = crop, [Tool.Text] = text
        };
        var shapes = ToolButton("Shapes");
        var color = ToolButton("Color");
        color.Content = _colorSwatch;
        _colorSwatch.Fill = new SolidColorBrush(_ink);
        ConfigurePalette(color);
        _width.SetResourceReference(StyleProperty, "ScreenComboStyle");
        _width.Height = 36;
        _width.ToolTip = "Stroke width in image pixels";
        AutomationProperties.SetName(_width, "Stroke width in image pixels");

        var cropActions = Group(_apply, _cancel);
        var drawingOptions = Group(color, _width);
        var textOptions = BuildTextOptions();
        BuildShapeMenu(shapes, SelectTool);
        foreach (var pair in tools)
            pair.Value.Click += (_, _) => SelectTool(pair.Key);
        void SelectTool(Tool tool)
        {
            if (tool != Tool.Text) CommitText();
            _activeTool = tool;
            ClearCrop();
            UpdateEditorCursor(new Point(-1, -1));
            foreach (var pair in tools) HighlightTool(pair.Value, pair.Key == tool);
            HighlightTool(shapes, tool is Tool.Circle or Tool.Square or Tool.Triangle or Tool.Star);
            drawingOptions.Visibility = tool == Tool.Crop ? Visibility.Collapsed : Visibility.Visible;
            color.Visibility = tool == Tool.Eraser ? Visibility.Collapsed : Visibility.Visible;
            _width.Visibility = tool == Tool.Text ? Visibility.Collapsed : Visibility.Visible;
            textOptions.Visibility = tool == Tool.Text ? Visibility.Visible : Visibility.Collapsed;
            cropActions.Visibility = tool == Tool.Crop ? Visibility.Visible : Visibility.Collapsed;
        }
        SelectTool(Tool.Pencil);
        toolbar.Children.Add(Group(pencil, eraser, text, crop));
        toolbar.Children.Add(Group(shapes));
        toolbar.Children.Add(drawingOptions);
        toolbar.Children.Add(textOptions);
        toolbar.Children.Add(cropActions);
        toolbar.Children.Add(Group(_undoButton, _save));
        return new Border
        {
            Background = Brushes.White,
            BorderBrush = BrushFromHex("#D4DDE8"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(12, 10, 12, 0),
            Padding = new Thickness(6),
            Child = toolbar
        };
    }

    private static void HighlightTool(Button button, bool selected)
    {
        button.Background = BrushFromHex(selected ? "#D6F0F6" : "#F8FAFC");
        button.BorderBrush = BrushFromHex(selected ? "#079FC1" : "#C9D4E1");
        button.Foreground = BrushFromHex(selected ? "#034D60" : "#182235");
        AutomationProperties.SetHelpText(button, selected ? "Selected tool" : "");
    }

    private static void BuildShapeMenu(Button button, Action<Tool> select)
    {
        var choices = new (Tool Tool, string Icon)[]
        {
            (Tool.Circle, "M10,3 A7,7 0 1 1 10,17 A7,7 0 1 1 10,3"),
            (Tool.Square, "M3,3 H17 V17 H3 Z"),
            (Tool.Triangle, "M10,3 L18,17 H2 Z"),
            (Tool.Star, "M10,2 L12,7 18,8 14,12 15,18 10,15 5,18 6,12 2,8 8,7 Z")
        };
        var menu = new StackPanel();
        var popup = EditorPopup(button, menu);
        button.Tag = popup;
        void ShowIcon(string name, string geometry)
        {
            var arrow = new TextBlock { Text = "▾", Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(ToolGlyph(button, geometry));
            row.Children.Add(arrow);
            button.Content = row;
            button.ToolTip = $"Shapes · {name}";
        }
        ShowIcon("Circle", choices[0].Icon);
        foreach (var choice in choices)
        {
            var option = ToolButton(choice.Tool.ToString(), choice.Icon, true);
            option.Margin = new Thickness(0, 2, 0, 2);
            option.Click += (_, _) =>
            {
                popup.IsOpen = false;
                ShowIcon(choice.Tool.ToString(), choice.Icon);
                select(choice.Tool);
            };
            menu.Children.Add(option);
        }
        button.Click += (_, _) => popup.IsOpen = true;
    }

    private static Popup EditorPopup(Button target, UIElement content) => new()
    {
        PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
        Child = new Border
        {
            Background = Brushes.White, BorderBrush = BrushFromHex("#C9D4E1"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 6, 0, 0), Child = content
        }
    };

    private void ConfigurePalette(Button color)
    {
        var content = new StackPanel();
        var swatches = new UniformGrid { Columns = 6, Margin = new Thickness(0, 0, 0, 8) };
        var customSwatches = new UniformGrid { Columns = 6, Margin = new Thickness(0, 0, 0, 6) };
        var paletteButton = ToolButton("Color wheel", "M10,3 A7,7 0 0 0 10,17 H11 Q14,17 13,14 Q12,12 15,12 Q18,12 17,8 Q16,3 10,3 Z M7,7 H7.2 M5,10 H5.2 M10,5 H10.2 M13,7 H13.2");
        var advanced = new StackPanel { Visibility = Visibility.Collapsed };
        content.Children.Add(swatches);
        content.Children.Add(new TextBlock { Text = "Custom colors", Margin = new Thickness(2, 0, 0, 4) });
        content.Children.Add(customSwatches);
        content.Children.Add(Group(paletteButton));
        content.Children.Add(advanced);
        var popup = EditorPopup(color, content);
        color.Tag = popup;
        var hex = new TextBox { Width = 92, Height = 36, ToolTip = "Custom color in #RRGGBB format", MaxLength = 7 };
        AutomationProperties.SetName(hex, "Custom hex color");
        hex.SetResourceReference(StyleProperty, "ScreenTextBoxStyle");
        void SetInk(Color value)
        {
            _ink = value;
            _colorSwatch.Fill = new SolidColorBrush(value);
            _text.Foreground = new SolidColorBrush(value);
            popup.IsOpen = false;
        }
        Button MakeSwatch(string name, Color? value)
        {
            var swatch = ToolButton(name);
            swatch.Height = swatch.Width = 32;
            swatch.MinWidth = 0;
            swatch.Padding = new Thickness(3);
            swatch.Margin = new Thickness(1);
            swatch.Content = new Ellipse
            {
                Width = 17, Height = 17, Fill = value is { } shade ? new SolidColorBrush(shade) : Brushes.Transparent,
                Stroke = Brushes.SlateGray, StrokeDashArray = value.HasValue ? null : new DoubleCollection { 2, 2 }
            };
            if (value is { } chosen) swatch.Click += (_, _) => SetInk(chosen);
            else swatch.IsEnabled = false;
            return swatch;
        }
        foreach (var name in new[] { "Crimson", "Orange", "Gold", "LimeGreen", "DeepSkyBlue", "RoyalBlue",
                     "BlueViolet", "HotPink", "White", "Silver", "DimGray", "Black" })
            swatches.Children.Add(MakeSwatch(name, (Color)ColorConverter.ConvertFromString(name)));

        var recent = (_settings.EditorCustomColors ?? []).Where(code => TryHexColor(code, out _)).Take(6).ToList();
        void RefreshCustomSwatches()
        {
            customSwatches.Children.Clear();
            for (int i = 0; i < 6; i++)
                customSwatches.Children.Add(i < recent.Count && TryHexColor(recent[i], out var value)
                    ? MakeSwatch(recent[i], value) : MakeSwatch($"Empty custom color {i + 1}", null));
        }
        RefreshCustomSwatches();
        var apply = ToolButton("Use color", "M4,10 L8,14 16,6", true, true);
        void ApplyColor()
        {
            if (!TryHexColor(hex.Text, out var custom)) return;
            var code = ColorHex(custom);
            recent.RemoveAll(item => item.Equals(code, StringComparison.OrdinalIgnoreCase));
            recent.Insert(0, code);
            if (recent.Count > 6) recent.RemoveAt(6);
            _settings.EditorCustomColors = recent.ToArray();
            try { _settings.Save(); }
            catch (IOException ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            catch (UnauthorizedAccessException ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            RefreshCustomSwatches();
            SetInk(custom);
        }
        hex.TextChanged += (_, _) => apply.IsEnabled = TryHexColor(hex.Text, out _);
        apply.Click += (_, _) => ApplyColor();
        hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && apply.IsEnabled) ApplyColor();
            if (e.Key == Key.Escape) popup.IsOpen = false;
        };
        advanced.Children.Add(Group(hex, apply));
        paletteButton.Click += (_, _) =>
        {
            if (advanced.Children.Count == 1)
                advanced.Children.Insert(0, BuildColorWheel(value => hex.Text = ColorHex(value)));
            advanced.Visibility = advanced.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            HighlightTool(paletteButton, advanced.Visibility == Visibility.Visible);
        };
        color.Click += (_, _) =>
        {
            advanced.Visibility = Visibility.Collapsed;
            HighlightTool(paletteButton, false);
            hex.Text = ColorHex(_ink);
            popup.IsOpen = true;
        };
    }

    private static string ColorHex(Color value) => $"#{value.R:X2}{value.G:X2}{value.B:X2}";

    private static bool TryHexColor(string? text, out Color color)
    {
        color = default;
        var value = text?.Trim().TrimStart('#');
        if (value?.Length != 6 || !uint.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out var rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static StackPanel Group(params Control[] controls)
    {
        var group = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 0, 3, 0) };
        foreach (var control in controls)
        {
            control.Margin = new Thickness(2);
            group.Children.Add(control);
        }
        return group;
    }

    private static Button ToolButton(string label, string? geometry = null, bool showLabel = false, bool accent = false)
    {
        var button = new Button { Height = 36, MinWidth = 36, ToolTip = label, Padding = new Thickness(showLabel ? 10 : 7, 0, showLabel ? 10 : 7, 0) };
        AutomationProperties.SetName(button, label);
        button.SetResourceReference(StyleProperty, accent ? "ScreenAccentButtonStyle" : "ScreenButtonStyle");
        if (geometry == null) return button;
        var icon = ToolGlyph(button, geometry);
        if (!showLabel)
        {
            button.Content = icon;
            return button;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        button.Content = row;
        return button;
    }

    private static Shape ToolGlyph(Button button, string geometry)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry), Width = 18, Height = 18, Stretch = Stretch.Uniform,
            StrokeThickness = 1.55, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
        return icon;
    }

    private static SolidColorBrush BrushFromHex(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private Point Clamp(Point point) => new(Math.Clamp(point.X, 0, _bitmap.PixelWidth), Math.Clamp(point.Y, 0, _bitmap.PixelHeight));

    private void StartGesture(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(_canvas);
        if (_activeTool == Tool.Text)
        {
            PlaceText(Clamp(point));
            e.Handled = true;
            return;
        }
        if (_activeTool == Tool.Crop)
        {
            StartCropGesture(point, e.ClickCount);
            return;
        }
        if (!_canvas.CaptureMouse()) return;
        _start = Clamp(point);
        if (_activeTool != Tool.Pencil && _activeTool != Tool.Eraser)
        {
            BeginShapePreview();
            return;
        }
        double width = (int)_width.SelectedItem;
        _stroke = new Polyline
        {
            Stroke = _activeTool == Tool.Eraser ? Brushes.White : new SolidColorBrush(_ink),
            StrokeThickness = width,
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
        if (_stroke is { } stroke)
        {
            point = Clamp(point);
            if (stroke.Points[^1] != point) stroke.Points.Add(point);
        }
        else if (_activeTool == Tool.Crop)
        {
            ExtendCropGesture(point);
        }
        else UpdateShapePreview(point);
    }

    private void FinishGesture(object sender, MouseButtonEventArgs e)
    {
        if (!_canvas.IsMouseCaptured) return;
        ExtendGesture(e.GetPosition(_canvas));
        if (_stroke is { } stroke)
        {
            if (_activeTool == Tool.Eraser)
            {
                var erased = RenderImage();
                _canvas.Children.Remove(stroke);
                ReplaceBitmap(erased);
            }
            else
            {
                _undo.Push(() => _canvas.Children.Remove(stroke));
            }
        }
        _stroke = null;
        CommitShape();
        _canvas.ReleaseMouseCapture();
        UpdateActions();
    }

    private void ClearCrop()
    {
        _crop = null;
        _apply.IsEnabled = _cancel.IsEnabled = false;
        UpdateCropOverlay();
    }

    private void ApplyCrop()
    {
        if (_crop is not { } rect || !_apply.IsEnabled) return;
        int x = (int)Math.Floor(rect.Left), y = (int)Math.Floor(rect.Top);
        var bounds = new Int32Rect(x, y, (int)Math.Ceiling(rect.Right) - x, (int)Math.Ceiling(rect.Bottom) - y);
        var cropped = new CroppedBitmap(RenderImage(), bounds);
        ClearCrop();
        ReplaceBitmap(cropped);
    }

    private void ReplaceBitmap(BitmapSource bitmap)
    {
        var previous = _bitmap;
        var strokes = _canvas.Children.OfType<Polyline>().ToArray();
        foreach (var stroke in strokes) _canvas.Children.Remove(stroke);
        ShowBitmap(bitmap);
        _undo.Push(() =>
        {
            ShowBitmap(previous);
            foreach (var stroke in strokes) _canvas.Children.Add(stroke);
        });
        UpdateActions();
    }

    private BitmapSource RenderImage(GeometryDrawing? annotation = null)
    {
        var strokes = _canvas.Children.OfType<Polyline>().ToArray();
        if (strokes.Length == 0 && annotation == null) return _bitmap;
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
            if (annotation != null) context.DrawDrawing(annotation);
        }
        var result = new RenderTargetBitmap(_bitmap.PixelWidth, _bitmap.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(drawing);
        result.Freeze();
        return result;
    }

    private void Undo()
    {
        ClearCrop();
        if (HasTextDraft)
        {
            DiscardText();
            UpdateActions();
            return;
        }
        if (_undo.TryPop(out var action)) action();
        UpdateActions();
    }

    private bool HasEdits => _undo.Count != 0 || HasTextDraft;

    private void UpdateActions() => _save.IsEnabled = _undoButton.IsEnabled = HasEdits;

    private bool Save()
    {
        CommitText();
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
        if (HasEdits)
        {
            var answer = MessageBox.Show(this, "Save changes before returning to the card?",
                "ScreenCards", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            e.Cancel = answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Save());
        }
        base.OnClosing(e);
    }
}
