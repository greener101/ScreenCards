using System.Drawing;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ScreenCards;

internal sealed class CardManager
{
    private const int SideGap = 14;
    private const int TopGap = 30;

    private readonly List<(CardWindow Window, Rectangle ScreenBounds)> _cards = [];
    private bool _cardsVisible = true;

    public void Add(string path, Rectangle screenBounds, int autoCloseSeconds, bool alwaysOnTop, int imageQuality)
    {
        var card = new CardWindow(path, autoCloseSeconds, alwaysOnTop, imageQuality);
        _cards.Add((card, screenBounds));
        card.CardClosed += (_, _) =>
        {
            _cards.RemoveAll(item => ReferenceEquals(item.Window, card));
            Arrange(screenBounds);
        };
        card.Show();
        card.Activate();
        MoveToTargetMonitor(card, screenBounds);
        Arrange(screenBounds);
        card.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => Arrange(screenBounds)));
    }

    private void Arrange(Rectangle targetScreen)
    {
        var screen = Forms.Screen.AllScreens.FirstOrDefault(s => s.Bounds == targetScreen)
                     ?? Forms.Screen.FromPoint(new System.Drawing.Point(targetScreen.Left + 1, targetScreen.Top + 1));
        var work = screen.WorkingArea;
        var x = work.Right - SideGap;
        var y = work.Top + TopGap;
        var columnWidth = 0;

        foreach (var item in _cards.Where(c => c.ScreenBounds == targetScreen && !c.Window.IsManuallyPlaced))
        {
            var window = item.Window;
            var hwnd = new WindowInteropHelper(window).Handle;
            NativeMethods.GetWindowRect(hwnd, out var rectangle);
            var width = Math.Max(1, rectangle.Right - rectangle.Left);
            var height = Math.Max(1, rectangle.Bottom - rectangle.Top);
            columnWidth = Math.Max(columnWidth, width);

            if (y + height > work.Bottom - SideGap)
            {
                x -= columnWidth + SideGap;
                y = work.Top + TopGap;
                columnWidth = width;
            }

            if (!window.IsEditing)
                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, x - width, y, 0, 0,
                    NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoSize);
            y += height + SideGap;
        }
    }

    private static void MoveToTargetMonitor(CardWindow window, Rectangle targetScreen)
    {
        var screen = Forms.Screen.AllScreens.FirstOrDefault(s => s.Bounds == targetScreen)
                     ?? Forms.Screen.FromPoint(new System.Drawing.Point(targetScreen.Left + 1, targetScreen.Top + 1));
        var hwnd = new WindowInteropHelper(window).Handle;
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, screen.WorkingArea.Left + SideGap, screen.WorkingArea.Top + TopGap, 0, 0,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoSize);
    }

    public void ToggleVisibility()
    {
        _cardsVisible = !_cardsVisible;
        foreach (var card in _cards)
        {
            if (_cardsVisible) card.Window.Show();
            else card.Window.Hide();
        }
    }

    public void CloseAll()
    {
        foreach (var card in _cards.ToArray()) card.Window.Close();
        _cards.Clear();
    }
}
