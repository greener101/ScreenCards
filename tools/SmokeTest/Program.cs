#nullable enable
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Polyline = System.Windows.Shapes.Polyline;
using ScreenCards;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Console.WriteLine("Initializing settings smoke test...");
        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Console.WriteLine("Application resources loaded.");
        var type = typeof(App).Assembly.GetType("ScreenCards.SettingsWindow", true)!;
        var window = (Window)Activator.CreateInstance(
            type,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [AppSettings.Load()],
            null)!;
        Console.WriteLine("Settings window created.");
        window.Opacity = 0;
        window.Show();
        Console.WriteLine("Settings window shown.");
        window.UpdateLayout();
        Console.WriteLine("Settings layout updated.");
        if (!window.IsVisible || window.ActualWidth <= 0 || window.ActualHeight <= 0)
            throw new InvalidOperationException("Settings window did not initialize correctly.");
        Console.WriteLine($"Settings smoke test passed: {window.ActualWidth:0}x{window.ActualHeight:0}.");
        window.Close();
        VerifyEditor();
    }

    private static void VerifyEditor()
    {
        const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Instance;
        var assembly = typeof(App).Assembly;
        var path = Path.Combine(Path.GetTempPath(), $"ScreenCards-smoke-{Guid.NewGuid():N}.png");
        var bitmap = BitmapSource.Create(20, 20, 96, 96, PixelFormats.Bgr32, null, new byte[20 * 20 * 4], 20 * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create(path)) encoder.Save(output);
        Window? card = null;
        Window? editor = null;
        try
        {
            var cardType = assembly.GetType("ScreenCards.CardWindow", true)!;
            card = (Window)Activator.CreateInstance(cardType, path, 0, false, 100)!;
            card.Opacity = 0;
            card.Show();
            var editorType = assembly.GetType("ScreenCards.ScreenshotEditor", true)!;
            editor = (Window)Activator.CreateInstance(editorType, path, bitmap, 100, card)!;
            editor.Opacity = 0;
            editor.Show();
            editor.UpdateLayout();
            var layout = (DockPanel)editor.Content;
            var toolbar = (WrapPanel)((Border)layout.Children[0]).Child;
            var buttons = toolbar.Children.OfType<StackPanel>()
                .SelectMany(group => group.Children.OfType<Button>())
                .ToDictionary(button => AutomationProperties.GetName(button));
            if (!buttons["Pencil"].IsVisible || !buttons["Color"].IsVisible || buttons["Apply crop"].IsVisible)
                throw new InvalidOperationException("The editor toolbar did not open in drawing mode.");
            var imageField = editorType.GetField("_bitmap", members)!;
            var undo = editorType.GetMethod("Undo", members)!;
            buttons["Square"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editorType.GetField("_start", members)!.SetValue(editor, new Point(4, 4));
            editorType.GetMethod("BeginShapePreview", members)!.Invoke(editor, null);
            editorType.GetMethod("UpdateShapePreview", members)!.Invoke(editor, [new Point(14, 14)]);
            editorType.GetMethod("CommitShape", members)!.Invoke(editor, null);
            VerifyPaintedPixel((BitmapSource)imageField.GetValue(editor)!, "square");
            undo.Invoke(editor, null);
            buttons["Text"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((TextBox)editorType.GetField("_text", members)!.GetValue(editor)!).Text = "Я";
            ((ComboBox)editorType.GetField("_fontSize", members)!.GetValue(editor)!).SelectedItem = 12;
            editorType.GetMethod("PlaceText", members)!.Invoke(editor, [new Point(2, 2)]);
            VerifyPaintedPixel((BitmapSource)imageField.GetValue(editor)!, "Cyrillic text");
            undo.Invoke(editor, null);
            buttons["Crop"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!buttons["Apply crop"].IsVisible || buttons["Color"].IsVisible)
                throw new InvalidOperationException("The editor toolbar did not switch to crop mode.");
            var cropField = editorType.GetField("_crop", members)!;
            var dragField = editorType.GetField("_cropDrag", members)!;
            var originField = editorType.GetField("_start", members)!;
            var beforeField = editorType.GetField("_cropBeforeDrag", members)!;
            var extendCrop = editorType.GetMethod("ExtendCropGesture", members)!;
            var hitCrop = editorType.GetMethod("HitCrop", members)!;
            var initial = new Rect(2, 2, 8, 8);
            cropField.SetValue(editor, initial);
            var center = new Point(6, 6);
            var hit = hitCrop.Invoke(editor, [center])!;
            if (hit.ToString() != "Inside")
                throw new InvalidOperationException("The crop interior is not draggable.");
            beforeField.SetValue(editor, initial);
            dragField.SetValue(editor, hit);
            originField.SetValue(editor, center);
            extendCrop.Invoke(editor, [new Point(8, 8)]);
            var moved = (Rect)cropField.GetValue(editor)!;
            if (moved != new Rect(4, 4, 8, 8))
                throw new InvalidOperationException("Moving the crop changed its size or position incorrectly.");
            hit = hitCrop.Invoke(editor, [moved.BottomRight])!;
            if (hit.ToString() != "BottomRight")
                throw new InvalidOperationException("The crop corner is not draggable.");
            beforeField.SetValue(editor, moved);
            dragField.SetValue(editor, hit);
            originField.SetValue(editor, moved.BottomRight);
            extendCrop.Invoke(editor, [new Point(14, 14)]);
            if ((Rect)cropField.GetValue(editor)! != new Rect(4, 4, 10, 10))
                throw new InvalidOperationException("Resizing the crop did not preserve its opposite corner.");
            var canvas = (Canvas)editorType.GetField("_canvas", members)!.GetValue(editor)!;
            canvas.Children.Add(new Polyline
            {
                Stroke = Brushes.Red,
                StrokeThickness = 4,
                Points = new PointCollection { new(4, 8), new(15, 8) }
            });
            editorType.GetMethod("StartCropGesture", members)!.Invoke(editor, [new Point(9, 9), 2]);
            if (editorType.GetMethod("Save", members)!.Invoke(editor, null) is not true)
                throw new InvalidOperationException("Could not save the edited screenshot.");
            using var stream = File.OpenRead(path);
            var saved = BitmapFrame.Create(stream);
            var pixels = new FormatConvertedBitmap(saved, PixelFormats.Bgra32, null, 0);
            var pixel = new byte[4];
            pixels.CopyPixels(new Int32Rect(5, 4, 1, 1), pixel, 4, 0);
            if (saved.PixelWidth != 10 || saved.PixelHeight != 10 || pixel[2] != 255)
                throw new InvalidOperationException("The saved screenshot did not retain the crop and drawing.");
            Console.WriteLine("Editor smoke test passed: shape and Cyrillic text rasterized, movable crop applied on double-click, and PNG saved.");
        }
        finally
        {
            editor?.Close();
            card?.Close();
            File.Delete(path);
        }
    }

    private static void VerifyPaintedPixel(BitmapSource bitmap, string edit)
    {
        var pixels = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr32, null, 0);
        var buffer = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
        pixels.CopyPixels(buffer, pixels.PixelWidth * 4, 0);
        for (int i = 2; i < buffer.Length; i += 4)
            if (buffer[i] > 0) return;
        throw new InvalidOperationException($"The {edit} was not rasterized.");
    }
}
