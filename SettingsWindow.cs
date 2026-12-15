using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace ScreenCards;

internal sealed class SettingsWindow : Window
{
    private static readonly SolidColorBrush WindowBrush = Brush("#F3F6FA");
    private static readonly SolidColorBrush CardBrush = Brush("#FFFFFF");
    private static readonly SolidColorBrush InputBrush = Brush("#F8FAFC");
    private static readonly SolidColorBrush UiBorderBrush = Brush("#D4DDE8");
    private static readonly SolidColorBrush PrimaryText = Brush("#182235");
    private static readonly SolidColorBrush SecondaryText = Brush("#657286");
    private static readonly SolidColorBrush Accent = Brush("#079FC1");

    private readonly AppSettings _settings;
    private readonly TextBox _folder;
    private readonly ComboBox _hotkey;
    private readonly ComboBox _format;
    private readonly Slider _qualitySlider;
    private readonly TextBlock _qualityValue;
    private readonly CheckBox _autoCloseEnabled;
    private readonly Slider _autoCloseSlider;
    private readonly TextBlock _autoCloseValue;
    private readonly CheckBox _defaultPinned;
    private readonly CheckBox _startWithWindows;
    private readonly CheckBox _checkUpdatesOnStartup;
    private readonly ComboBox _updateChannel;
    private readonly TextBox _githubRepository;
    private readonly System.Drawing.Rectangle _targetWorkingArea;

    public SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        _targetWorkingArea = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        Title = "ScreenCards Settings";
        Width = 620;
        Height = 720;
        MinHeight = 480;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = true;
        SourceInitialized += (_, _) => MoveToTargetMonitor();
        Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, CenterOnTargetMonitor);

        var shell = new Border
        {
            Background = WindowBrush,
            BorderBrush = UiBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 7, Opacity = 0.45 }
        };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(66) });
        shell.Child = layout;

        var header = BuildHeader();
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        var content = new StackPanel { Margin = new Thickness(22, 16, 22, 18) };
        var scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);

        var capture = Section("CAPTURE", "Choose where screenshots go and how capture starts.");
        capture.Panel.Children.Add(FieldLabel("Save folder"));
        var folderRow = new Grid();
        folderRow.ColumnDefinitions.Add(new ColumnDefinition());
        folderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _folder = StyledTextBox(settings.SaveFolder);
        folderRow.Children.Add(_folder);
        var browse = StyledButton("Browse…", false, 92);
        browse.Margin = new Thickness(9, 0, 0, 0);
        browse.Click += (_, _) => Browse();
        Grid.SetColumn(browse, 1);
        folderRow.Children.Add(browse);
        capture.Panel.Children.Add(folderRow);

        capture.Panel.Children.Add(FieldLabel("Global hotkey", 14));
        _hotkey = StyledCombo(["Ctrl+Alt+S", "Ctrl+Shift+S", "Alt+Shift+S", "Ctrl+Alt+PrintScreen"]);
        _hotkey.Width = 190;
        _hotkey.HorizontalAlignment = HorizontalAlignment.Left;
        _hotkey.SelectedItem = settings.Hotkey;
        if (_hotkey.SelectedIndex < 0) _hotkey.SelectedIndex = 0;
        capture.Panel.Children.Add(_hotkey);
        content.Children.Add(capture.Card);

        var image = Section("IMAGE", "Select the file format and output quality.");
        var imageColumns = new Grid();
        imageColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        imageColumns.ColumnDefinitions.Add(new ColumnDefinition());
        var formatPanel = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
        formatPanel.Children.Add(FieldLabel("Format"));
        _format = StyledCombo(["PNG", "JPEG", "BMP"]);
        _format.SelectedItem = new[] { "PNG", "JPEG", "BMP" }.Contains(settings.SaveFormat.ToUpperInvariant())
            ? settings.SaveFormat.ToUpperInvariant()
            : "PNG";
        formatPanel.Children.Add(_format);
        imageColumns.Children.Add(formatPanel);

        var qualityPanel = new StackPanel();
        qualityPanel.Children.Add(FieldLabel("Quality"));
        var qualityRow = SliderRow(out _qualityValue);
        _qualitySlider = StyledSlider(0, 100, Math.Clamp(settings.ImageQuality, 0, 100), 1);
        _qualitySlider.ValueChanged += (_, _) => _qualityValue.Text = $"{Math.Round(_qualitySlider.Value)}%";
        EnableWheel(_qualitySlider, 5);
        qualityRow.Children.Insert(0, _qualitySlider);
        qualityPanel.Children.Add(qualityRow);
        Grid.SetColumn(qualityPanel, 1);
        imageColumns.Children.Add(qualityPanel);
        image.Panel.Children.Add(imageColumns);
        image.Panel.Children.Add(Hint("Quality affects JPEG files. PNG is lossless and BMP is uncompressed."));
        _qualityValue.Text = $"{Math.Round(_qualitySlider.Value)}%";
        content.Children.Add(image.Card);

        var cards = Section("CARDS", "Control how screenshot cards behave after capture.");
        _defaultPinned = StyledCheckBox("Keep new cards always on top", settings.CardsAlwaysOnTop);
        cards.Panel.Children.Add(_defaultPinned);
        cards.Panel.Children.Add(Hint("You can also pin or unpin each card from its top bar."));

        _autoCloseEnabled = StyledCheckBox("Automatically hide cards", settings.AutoCloseSeconds > 0);
        _autoCloseEnabled.Margin = new Thickness(0, 16, 0, 8);
        cards.Panel.Children.Add(_autoCloseEnabled);
        var autoRow = SliderRow(out _autoCloseValue);
        _autoCloseSlider = StyledSlider(5, 600,
            settings.AutoCloseSeconds > 0 ? Math.Clamp(settings.AutoCloseSeconds, 5, 600) : 30, 5);
        _autoCloseSlider.IsEnabled = settings.AutoCloseSeconds > 0;
        _autoCloseSlider.ValueChanged += (_, _) => UpdateAutoCloseText();
        EnableWheel(_autoCloseSlider, 5);
        _autoCloseEnabled.Checked += (_, _) => _autoCloseSlider.IsEnabled = true;
        _autoCloseEnabled.Unchecked += (_, _) => _autoCloseSlider.IsEnabled = false;
        autoRow.Children.Insert(0, _autoCloseSlider);
        cards.Panel.Children.Add(autoRow);
        cards.Panel.Children.Add(Hint("Only the card is hidden. The saved image remains in its folder."));
        UpdateAutoCloseText();
        content.Children.Add(cards.Card);

        var system = Section("SYSTEM", "Choose how ScreenCards starts.");
        _startWithWindows = StyledCheckBox("Launch ScreenCards when Windows starts", StartupManager.IsEnabled());
        system.Panel.Children.Add(_startWithWindows);
        system.Panel.Children.Add(Hint("Starts for the current Windows user and stays in the system tray."));

        _checkUpdatesOnStartup = StyledCheckBox("Check for updates when ScreenCards starts", settings.CheckUpdatesOnStartup);
        _checkUpdatesOnStartup.Margin = new Thickness(0, 16, 0, 0);
        system.Panel.Children.Add(_checkUpdatesOnStartup);

        var updateFields = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        updateFields.ColumnDefinitions.Add(new ColumnDefinition());
        updateFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        var repositoryPanel = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        repositoryPanel.Children.Add(FieldLabel("GitHub repository"));
        _githubRepository = StyledTextBox(settings.GitHubRepository);
        _githubRepository.ToolTip = "owner/repository";
        repositoryPanel.Children.Add(_githubRepository);
        updateFields.Children.Add(repositoryPanel);
        var channelPanel = new StackPanel();
        channelPanel.Children.Add(FieldLabel("Update channel"));
        _updateChannel = StyledCombo(["Stable", "Beta"]);
        _updateChannel.SelectedItem = settings.UpdateChannel.Equals("Stable", StringComparison.OrdinalIgnoreCase) ? "Stable" : "Beta";
        channelPanel.Children.Add(_updateChannel);
        Grid.SetColumn(channelPanel, 1);
        updateFields.Children.Add(channelPanel);
        system.Panel.Children.Add(updateFields);
        system.Panel.Children.Add(Hint("Beta includes prereleases. Stable only checks production releases."));
        content.Children.Add(system.Card);

        var about = Section("ABOUT", "Application information and contact.");
        var aboutRow = new Grid();
        aboutRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        aboutRow.ColumnDefinitions.Add(new ColumnDefinition());
        var logo = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/ScreenCards;component/Assets/DM-AI.png")),
            Width = 68,
            Height = 68,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        aboutRow.Children.Add(logo);
        var aboutText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        aboutText.Children.Add(new TextBlock
        {
            Text = "DM & AI",
            Foreground = PrimaryText,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold
        });
        aboutText.Children.Add(new TextBlock
        {
            Text = AppVersion.Display,
            Foreground = SecondaryText,
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 7)
        });
        var email = new TextBlock
        {
            Text = "upgreener@gmail.com",
            Foreground = Accent,
            FontSize = 12,
            TextDecorations = TextDecorations.Underline,
            Cursor = Cursors.Hand,
            ToolTip = "Send email"
        };
        email.MouseLeftButtonDown += (_, _) => Process.Start(new ProcessStartInfo("mailto:upgreener@gmail.com")
        {
            UseShellExecute = true
        });
        aboutText.Children.Add(email);
        var checkUpdates = StyledButton("Check for updates", false, 148);
        checkUpdates.Margin = new Thickness(0, 12, 0, 0);
        checkUpdates.HorizontalAlignment = HorizontalAlignment.Left;
        checkUpdates.Click += async (_, _) =>
        {
            checkUpdates.IsEnabled = false;
            checkUpdates.Content = "Checking…";
            await UpdateManager.CheckAndOfferAsync(_settings, true, _githubRepository.Text,
                _updateChannel.SelectedItem as string, this);
            if (IsVisible)
            {
                checkUpdates.Content = "Check for updates";
                checkUpdates.IsEnabled = true;
            }
        };
        aboutText.Children.Add(checkUpdates);
        Grid.SetColumn(aboutText, 1);
        aboutRow.Children.Add(aboutText);
        about.Panel.Children.Add(aboutRow);
        content.Children.Add(about.Card);

        var footer = new Border
        {
            BorderBrush = UiBorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(22, 14, 22, 14)
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = StyledButton("Cancel", false, 96);
        cancel.IsCancel = true;
        var save = StyledButton("Save changes", true, 128);
        save.Margin = new Thickness(10, 0, 0, 0);
        save.IsDefault = true;
        save.Click += (_, _) => Save();
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        footer.Child = buttons;
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        Content = shell;
    }

    private UIElement BuildHeader()
    {
        var header = new Border
        {
            Background = new LinearGradientBrush(Brush("#FFFFFF").Color, Brush("#EAF0F6").Color, 0),
            CornerRadius = new CornerRadius(14, 14, 0, 0),
            BorderBrush = UiBorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Cursor = Cursors.SizeAll
        };
        var grid = new Grid { Margin = new Thickness(17, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(7),
            Background = Accent,
            Child = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/ScreenCards;component/Assets/ScreenCards.png")),
                Stretch = Stretch.Uniform
            }
        };
        grid.Children.Add(mark);
        var title = new TextBlock
        {
            Text = "ScreenCards  /  Settings",
            Foreground = PrimaryText,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 0, 0)
        };
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        var close = StyledButton("×", false, 36);
        close.Height = 32;
        close.FontSize = 20;
        close.ToolTip = "Close settings";
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 2);
        grid.Children.Add(close);
        header.Child = grid;
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (!close.IsMouseOver && e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        return header;
    }

    private static (Border Card, StackPanel Panel) Section(string title, string subtitle)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Accent,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
        });
        panel.Children.Add(new TextBlock
        {
            Text = subtitle,
            Foreground = SecondaryText,
            FontSize = 12,
            Margin = new Thickness(0, 3, 0, 14)
        });
        return (new Border
        {
            Background = CardBrush,
            BorderBrush = UiBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(17),
            Margin = new Thickness(0, 0, 0, 13),
            Child = panel
        }, panel);
    }

    private static TextBlock FieldLabel(string text, double top = 0) => new()
    {
        Text = text,
        Foreground = PrimaryText,
        Margin = new Thickness(0, top, 0, 6),
        FontWeight = FontWeights.SemiBold,
        FontSize = 12
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        Foreground = SecondaryText,
        FontSize = 11,
        Margin = new Thickness(0, 7, 0, 0),
        TextWrapping = TextWrapping.Wrap
    };

    private static TextBox StyledTextBox(string value)
    {
        var control = new TextBox { Text = value, Height = 38, VerticalContentAlignment = VerticalAlignment.Center };
        control.SetResourceReference(StyleProperty, "ScreenTextBoxStyle");
        return control;
    }

    private static ComboBox StyledCombo(string[] values)
    {
        var control = new ComboBox { Height = 34, ItemsSource = values };
        control.SetResourceReference(StyleProperty, "ScreenComboStyle");
        return control;
    }

    private static Button StyledButton(string text, bool accent, double width)
    {
        var control = new Button { Content = text, Width = width, Height = 34 };
        control.SetResourceReference(StyleProperty, accent ? "ScreenAccentButtonStyle" : "ScreenButtonStyle");
        return control;
    }

    private static CheckBox StyledCheckBox(string text, bool value)
    {
        var control = new CheckBox { Content = text, IsChecked = value, FontSize = 12 };
        control.SetResourceReference(StyleProperty, "ScreenCheckBoxStyle");
        return control;
    }

    private static Slider StyledSlider(double min, double max, double value, double tick)
    {
        var control = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            TickFrequency = tick,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0)
        };
        control.SetResourceReference(StyleProperty, "ScreenSliderStyle");
        return control;
    }

    private static Grid SliderRow(out TextBlock value)
    {
        var row = new Grid { Height = 28 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        value = new TextBlock
        {
            Foreground = PrimaryText,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        return row;
    }

    private static void EnableWheel(Slider slider, double step)
    {
        slider.PreviewMouseWheel += (_, e) =>
        {
            slider.Value = Math.Clamp(slider.Value + (e.Delta > 0 ? step : -step), slider.Minimum, slider.Maximum);
            e.Handled = true;
        };
    }

    private void Browse()
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            InitialDirectory = Directory.Exists(_folder.Text) ? _folder.Text : string.Empty,
            UseDescriptionForTitle = true,
            Description = "Choose a folder for screenshots"
        };
        if (dialog.ShowDialog() == Forms.DialogResult.OK) _folder.Text = dialog.SelectedPath;
    }

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(_folder.Text))
        {
            MessageBox.Show("Choose a folder for screenshots.", "ScreenCards", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.SaveFolder = _folder.Text.Trim();
        _settings.Hotkey = (string)_hotkey.SelectedItem;
        _settings.SaveFormat = (string)_format.SelectedItem;
        _settings.ImageQuality = (int)Math.Round(_qualitySlider.Value);
        _settings.CardsAlwaysOnTop = _defaultPinned.IsChecked == true;
        _settings.StartWithWindows = _startWithWindows.IsChecked == true;
        _settings.CheckUpdatesOnStartup = _checkUpdatesOnStartup.IsChecked == true;
        _settings.UpdateChannel = (string)_updateChannel.SelectedItem;
        _settings.GitHubRepository = _githubRepository.Text.Trim();
        _settings.AutoCloseSeconds = _autoCloseEnabled.IsChecked == true
            ? (int)Math.Round(_autoCloseSlider.Value)
            : 0;
        try
        {
            StartupManager.SetEnabled(_settings.StartWithWindows);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not update Windows startup: {ex.Message}", "ScreenCards",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void UpdateAutoCloseText()
    {
        var seconds = (int)Math.Round(_autoCloseSlider.Value);
        _autoCloseValue.Text = seconds < 60
            ? $"{seconds} sec"
            : seconds % 60 == 0
                ? $"{seconds / 60} min"
                : $"{seconds / 60} min {seconds % 60} sec";
    }

    private static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private void MoveToTargetMonitor()
    {
        var handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, _targetWorkingArea.Left + 16, _targetWorkingArea.Top + 16, 0, 0,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoSize);
    }

    private void CenterOnTargetMonitor()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (!NativeMethods.GetWindowRect(handle, out var rectangle)) return;
        var width = Math.Min(rectangle.Right - rectangle.Left, Math.Max(320, _targetWorkingArea.Width - 32));
        var height = Math.Min(rectangle.Bottom - rectangle.Top, Math.Max(400, _targetWorkingArea.Height - 32));
        var left = _targetWorkingArea.Left + (_targetWorkingArea.Width - width) / 2;
        var top = _targetWorkingArea.Top + (_targetWorkingArea.Height - height) / 2;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, left, top, width, height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder);
    }
}
