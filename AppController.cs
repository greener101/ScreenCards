using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ScreenCards;

internal sealed class AppController : IDisposable
{
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly CardManager _cards = new();
    private readonly HotkeyWindow _hotkeyWindow = new();
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _appIcon;
    private bool _captureInProgress;

    public void Start()
    {
        _hotkeyWindow.HotkeyPressed += (_, _) => StartCapture();
        _hotkeyWindow.Show();
        _hotkeyWindow.Hide();

        CreateTrayIcon();
        if (!_hotkeyWindow.Register(_settings.Hotkey))
            MessageBox.Show($"Could not register the {_settings.Hotkey} hotkey. Choose another one in Settings.",
                "ScreenCards", MessageBoxButton.OK, MessageBoxImage.Warning);

        if (_settings.CheckUpdatesOnStartup &&
            (_settings.LastUpdateCheckUtc == null || DateTimeOffset.UtcNow - _settings.LastUpdateCheckUtc > TimeSpan.FromHours(12)))
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(async () =>
                {
                    await UpdateManager.CheckAndOfferAsync(_settings, false);
                    _settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
                    _settings.Save();
                }));
    }

    private void CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Capture area", null, (_, _) => StartCapture());
        menu.Items.Add("Show / hide cards", null, (_, _) => _cards.ToggleVisibility());
        menu.Items.Add("Open screenshots folder", null, (_, _) => OpenFolder());
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Application.Current.Shutdown());

        _appIcon = !string.IsNullOrWhiteSpace(Environment.ProcessPath)
            ? Icon.ExtractAssociatedIcon(Environment.ProcessPath)
            : null;
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _appIcon ?? SystemIcons.Application,
            Text = $"ScreenCards — {_settings.Hotkey}",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => StartCapture();
    }

    private void StartCapture()
    {
        if (_captureInProgress) return;
        _captureInProgress = true;
        try
        {
            var captures = Forms.Screen.AllScreens.Select(screen =>
            {
                var bounds = screen.Bounds;
                var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                return (Bounds: bounds, Bitmap: bitmap);
            }).ToList();

            var overlays = captures.Select(capture =>
            {
                using (capture.Bitmap)
                    return new SelectionOverlay(capture.Bitmap, capture.Bounds);
            }).ToList();

            var sessionFinished = false;
            void CloseSession()
            {
                if (sessionFinished) return;
                sessionFinished = true;
                foreach (var item in overlays.ToArray()) item.Close();
                _captureInProgress = false;
            }

            foreach (var overlay in overlays)
            {
                overlay.CaptureCompleted += (_, result) =>
                {
                    SaveCapture(result.Bitmap, result.ScreenBounds);
                    CloseSession();
                };
                overlay.CancelRequested += (_, _) => CloseSession();
                overlay.Show();
            }

            var cursorScreen = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
            overlays.FirstOrDefault(item => item.ScreenBounds == cursorScreen)?.Activate();
        }
        catch (Exception ex)
        {
            _captureInProgress = false;
            MessageBox.Show($"Could not capture the screen: {ex.Message}", "ScreenCards",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveCapture(Bitmap bitmap, Rectangle screenBounds)
    {
        try
        {
            using var opaqueBitmap = CreateOpaqueBitmap(bitmap);
            Directory.CreateDirectory(_settings.SaveFolder);
            var format = _settings.SaveFormat.ToUpperInvariant();
            var extension = format switch { "JPEG" => ".jpg", "BMP" => ".bmp", _ => ".png" };
            var path = Path.Combine(_settings.SaveFolder, $"Screenshot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}{extension}");
            SaveBitmap(opaqueBitmap, path, format, _settings.ImageQuality);

            try
            {
                Clipboard.SetImage(Imaging.ToBitmapSource(opaqueBitmap));
            }
            catch
            {
                // The saved file remains valid if another process temporarily locks the clipboard.
            }

            _cards.Add(path, screenBounds, _settings.AutoCloseSeconds, _settings.CardsAlwaysOnTop, _settings.ImageQuality);
        }
        finally
        {
            bitmap.Dispose();
        }
    }

    private static Bitmap CreateOpaqueBitmap(Bitmap source)
    {
        var output = new Bitmap(source.Width, source.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(output);
        graphics.Clear(Color.Black);
        graphics.DrawImageUnscaled(source, 0, 0);
        return output;
    }

    private void OpenFolder()
    {
        Directory.CreateDirectory(_settings.SaveFolder);
        Process.Start(new ProcessStartInfo(_settings.SaveFolder) { UseShellExecute = true });
    }

    private void ShowSettings()
    {
        var previousHotkey = _settings.Hotkey;
        var window = new SettingsWindow(_settings) { Topmost = true };
        if (window.ShowDialog() != true) return;

        if (!_hotkeyWindow.Register(_settings.Hotkey))
        {
            var rejectedHotkey = _settings.Hotkey;
            _settings.Hotkey = previousHotkey;
            _hotkeyWindow.Register(previousHotkey);
            MessageBox.Show($"The {rejectedHotkey} hotkey is already in use. {previousHotkey} remains active.",
                "ScreenCards", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _settings.Save();
        if (_trayIcon != null) _trayIcon.Text = $"ScreenCards — {_settings.Hotkey}";
    }

    public void Dispose()
    {
        _trayIcon?.Dispose();
        _appIcon?.Dispose();
        _hotkeyWindow.Close();
        _cards.CloseAll();
    }

    private static void SaveBitmap(Bitmap bitmap, string path, string format, int quality)
    {
        if (format == "JPEG")
        {
            var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()
                .First(item => item.MimeType?.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase) == true);
            using var parameters = new System.Drawing.Imaging.EncoderParameters(1);
            parameters.Param[0] = new System.Drawing.Imaging.EncoderParameter(
                System.Drawing.Imaging.Encoder.Quality, Math.Clamp(quality, 0, 100));
            bitmap.Save(path, codec, parameters);
            return;
        }

        bitmap.Save(path, format == "BMP"
            ? System.Drawing.Imaging.ImageFormat.Bmp
            : System.Drawing.Imaging.ImageFormat.Png);
    }
}
