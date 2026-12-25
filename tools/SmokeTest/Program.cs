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
            buttons["Crop"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!buttons["Apply crop"].IsVisible || buttons["Color"].IsVisible)
                throw new InvalidOperationException("The editor toolbar did not switch to crop mode.");
            var canvas = (Canvas)editorType.GetField("_canvas", members)!.GetValue(editor)!;
            canvas.Children.Add(new Polyline
            {
                Stroke = Brushes.Red,
                StrokeThickness = 4,
                Points = new PointCollection { new(4, 8), new(15, 8) }
            });
            editorType.GetField("_crop", members)!.SetValue(editor, new Rect(4, 4, 10, 10));
            ((Button)editorType.GetField("_apply", members)!.GetValue(editor)!).IsEnabled = true;
            editorType.GetMethod("ApplyCrop", members)!.Invoke(editor, null);
            if (editorType.GetMethod("Save", members)!.Invoke(editor, null) is not true)
                throw new InvalidOperationException("Could not save the edited screenshot.");
            using var stream = File.OpenRead(path);
            var saved = BitmapFrame.Create(stream);
            var pixels = new FormatConvertedBitmap(saved, PixelFormats.Bgra32, null, 0);
            var pixel = new byte[4];
            pixels.CopyPixels(new Int32Rect(5, 4, 1, 1), pixel, 4, 0);
            if (saved.PixelWidth != 10 || saved.PixelHeight != 10 || pixel[2] != 255)
                throw new InvalidOperationException("The saved screenshot did not retain the crop and drawing.");
            Console.WriteLine("Editor smoke test passed: drawing and crop saved to the original PNG.");
        }
        finally
        {
            editor?.Close();
            card?.Close();
            File.Delete(path);
        }
    }
}
