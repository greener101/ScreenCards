using System.Windows;
using System.Windows.Interop;

namespace ScreenCards;

internal sealed class HotkeyWindow : Window
{
    private const int HotkeyId = 0x5343;
    private HwndSource? _source;
    private IntPtr _handle;

    public event EventHandler? HotkeyPressed;

    public HotkeyWindow()
    {
        Width = 1;
        Height = 1;
        Left = -10000;
        Top = -10000;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.ToolWindow;
        ShowActivated = false;
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    public bool Register(string hotkey)
    {
        if (_handle == IntPtr.Zero) return false;
        NativeMethods.UnregisterHotKey(_handle, HotkeyId);
        var parsed = NativeMethods.ParseHotkey(hotkey);
        return NativeMethods.RegisterHotKey(_handle, HotkeyId, parsed.Modifiers, parsed.Key);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_handle != IntPtr.Zero) NativeMethods.UnregisterHotKey(_handle, HotkeyId);
        _source?.RemoveHook(WndProc);
        base.OnClosed(e);
    }
}
