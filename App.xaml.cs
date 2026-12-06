using System.Threading;
using System.Windows;

namespace ScreenCards;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (UpdateBootstrapper.TryHandle(e.Args))
        {
            Shutdown();
            return;
        }
        _singleInstance = new Mutex(true, "ScreenCards.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("ScreenCards is already running.", "ScreenCards", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _controller = new AppController();
        _controller.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
