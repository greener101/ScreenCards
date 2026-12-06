using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using ScreenCards;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new App();
        app.InitializeComponent();
        var type = typeof(App).Assembly.GetType("ScreenCards.SettingsWindow", true)!;
        var window = (Window)Activator.CreateInstance(
            type,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [AppSettings.Load()],
            null)!;
        window.Opacity = 0;
        window.Show();
        window.Dispatcher.Invoke(() => window.UpdateLayout(), DispatcherPriority.ApplicationIdle);
        if (!window.IsVisible || window.ActualWidth <= 0 || window.ActualHeight <= 0)
            throw new InvalidOperationException("Settings window did not initialize correctly.");
        Console.WriteLine($"Settings smoke test passed: {window.ActualWidth:0}x{window.ActualHeight:0}.");
        window.Close();
    }
}
