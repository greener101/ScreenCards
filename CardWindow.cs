using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Image = System.Windows.Controls.Image;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace ScreenCards;

internal sealed class CardWindow : Window
{
    private readonly string _filePath;
    private readonly Border _root;
    private readonly Image _image;
    private Point _imageMouseDown;
    private bool _imagePressed;
    private readonly int _imageQuality;
    private DispatcherTimer? _autoCloseTimer;
    private Button? _pinButton;
    private MenuItem? _pinMenuItem;

    public bool IsManuallyPlaced { get; private set; }
    public bool IsEditing { get; private set; }
    internal AppSettings Settings { get; }
    public event EventHandler? CardClosed;

    public CardWindow(string filePath, AppSettings settings)
    {
        _filePath = filePath;
        Settings = settings;
        _imageQuality = settings.ImageQuality;
        var autoCloseSeconds = settings.AutoCloseSeconds;
        Width = 202;
        Height = 220;
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = settings.CardsAlwaysOnTop;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Title = Path.GetFileName(filePath);

        _root = new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(0)
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.Child = new Border
        {
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            Child = grid,
            SnapsToDevicePixels = true
        };

        var handle = BuildHandle();
        Grid.SetRow(handle, 0);
        grid.Children.Add(handle);

        _image = new Image
        {
            Source = LoadImage(filePath),
            Stretch = Stretch.Uniform,
            Margin = new Thickness(1),
            SnapsToDevicePixels = true,
            Cursor = Cursors.Hand,
            ToolTip = "Double-click to edit or drag into another application"
        };
        _image.MouseLeftButtonDown += ImageMouseDown;
        _image.MouseMove += ImageMouseMove;
        _image.MouseLeftButtonUp += (_, _) => _imagePressed = false;
        _image.ContextMenu = BuildContextMenu();
        var imageBorder = new Border
        {
            Background = Brushes.Black,
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(0.5),
            Child = _image,
            SnapsToDevicePixels = true
        };
        Grid.SetRow(imageBorder, 1);
        grid.Children.Add(imageBorder);

        Content = _root;
        Closed += (_, _) =>
        {
            _autoCloseTimer?.Stop();
            CardClosed?.Invoke(this, EventArgs.Empty);
        };

        if (autoCloseSeconds > 0)
        {
            _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(autoCloseSeconds) };
            _autoCloseTimer.Tick += (_, _) => Close();
            _autoCloseTimer.Start();
            MouseEnter += (_, _) => _autoCloseTimer.Stop();
            MouseLeave += (_, _) =>
            {
                if (!IsEditing) _autoCloseTimer.Start();
            };
        }
    }

    private UIElement BuildHandle()
    {
        var bar = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(112, 25, 27, 32)),
            Cursor = Cursors.SizeAll
        };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var grip = new TextBlock
        {
            Text = "···",
            Foreground = new SolidColorBrush(Color.FromArgb(190, 220, 222, 226)),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(24, 0, 0, 2)
        };
        bar.Children.Add(grip);

        var folder = new Button
        {
            Width = 24, Height = 18, HorizontalAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand, ToolTip = "Open screenshots folder",
            Content = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M1,4 H6 L8,6 H16 V15 H1 Z M7,10 H13 M11,8 L13,10 11,12"),
                Width = 14, Height = 13, Stretch = Stretch.Uniform, Stroke = Brushes.White, StrokeThickness = 1.3
            }
        };
        System.Windows.Automation.AutomationProperties.SetName(folder, "Open screenshots folder");
        folder.Click += (_, _) =>
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
            if (directory != null && Directory.Exists(directory))
                Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
        };
        bar.Children.Add(folder);

        _pinButton = new Button
        {
            Width = 23,
            Height = 18,
            Margin = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 10,
            Cursor = Cursors.Hand
        };
        _pinButton.Click += (_, _) => SetPinned(!Topmost);
        Grid.SetColumn(_pinButton, 1);
        bar.Children.Add(_pinButton);

        var close = new Button
        {
            Content = "×",
            Width = 23,
            Height = 18,
            Margin = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Cursor = Cursors.Hand,
            ToolTip = "Close card"
        };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 2);
        bar.Children.Add(close);
        UpdatePinUi();

        bar.MouseLeftButtonDown += (_, e) =>
        {
            if (folder.IsMouseOver || close.IsMouseOver || _pinButton.IsMouseOver) return;
            IsManuallyPlaced = true;
            try { DragMove(); } catch { }
        };
        return bar;
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem("Edit", EditImage));
        menu.Items.Add(MenuItem("Open", OpenFile));
        menu.Items.Add(MenuItem("Copy image", CopyImage));
        menu.Items.Add(MenuItem("Show in folder", OpenFolder));
        _pinMenuItem = new MenuItem { Header = "Always on top", IsCheckable = true, IsChecked = Topmost };
        _pinMenuItem.Click += (_, _) => SetPinned(_pinMenuItem.IsChecked);
        menu.Items.Add(_pinMenuItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Delete file", DeleteFile));
        return menu;
    }

    private static MenuItem MenuItem(string text, Action action)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => action();
        return item;
    }

    private void SetPinned(bool pinned)
    {
        Topmost = pinned;
        UpdatePinUi();
    }

    private void UpdatePinUi()
    {
        if (_pinButton != null)
        {
            _pinButton.Content = Topmost ? "\uE718" : "\uE77A";
            _pinButton.ToolTip = Topmost ? "Always on top — click to unpin" : "Not pinned — click to keep on top";
            _pinButton.Opacity = Topmost ? 1.0 : 0.65;
        }
        if (_pinMenuItem != null) _pinMenuItem.IsChecked = Topmost;
    }

    private void ImageMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _imagePressed = false;
            e.Handled = true;
            EditImage();
            return;
        }
        _imageMouseDown = e.GetPosition(_image);
        _imagePressed = true;
    }

    private void ImageMouseMove(object sender, MouseEventArgs e)
    {
        if (!_imagePressed || e.LeftButton != MouseButtonState.Pressed) return;
        var current = e.GetPosition(_image);
        if (Math.Abs(current.X - _imageMouseDown.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _imageMouseDown.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _imagePressed = false;
        var data = new DataObject(DataFormats.FileDrop, new[] { _filePath });
        DragDrop.DoDragDrop(_image, data, DragDropEffects.Copy);
    }

    private void OpenFile()
    {
        if (File.Exists(_filePath)) Process.Start(new ProcessStartInfo(_filePath) { UseShellExecute = true });
    }

    private void EditImage()
    {
        if (IsEditing) return;
        IsEditing = true;
        _autoCloseTimer?.Stop();
        try
        {
            var editor = new ScreenshotEditor(_filePath, LoadImage(_filePath), _imageQuality, this);
            Opacity = 0;
            editor.ShowDialog();
            if (editor.SavedImage is { } saved) _image.Source = saved;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not edit the screenshot", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Opacity = 1;
            IsEditing = false;
            if (!IsMouseOver) _autoCloseTimer?.Start();
        }
    }

    private void OpenFolder()
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_filePath}\"") { UseShellExecute = true });
    }

    private void CopyImage()
    {
        if (File.Exists(_filePath)) Clipboard.SetImage(LoadImage(_filePath));
    }

    private void DeleteFile()
    {
        if (MessageBox.Show("Delete the saved file?", "ScreenCards", MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            File.Delete(_filePath);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Could not delete the file", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static BitmapImage LoadImage(string path)
    {
        using var stream = File.OpenRead(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
