using System.Reflection;
using System.Windows;
using ScreenCards;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Console.WriteLine("Initializing settings smoke test...");
        var app = new App();
        app.InitializeComponent();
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
    }
}
