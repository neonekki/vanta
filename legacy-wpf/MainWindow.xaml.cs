using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Vanta.Core;
using Vanta.Views;

namespace Vanta;

public partial class MainWindow : Window
{
    private readonly TaskRunner _runner = new();
    private string _page = "flip";
    private string? _currentTaskId;
    private bool _ready;

    public MainWindow()
    {
        InitializeComponent();

        var settings = SettingsStore.Current;
        if (settings.WindowWidth >= MinWidth) Width = settings.WindowWidth;
        if (settings.WindowHeight >= MinHeight) Height = settings.WindowHeight;
        if (settings.WindowMaximized) WindowState = WindowState.Maximized;

        TweaksView.TaskRequested += (_, e) => RunTask(e.TaskId, e.Payload);
        _runner.Output += AppendLog;
        _runner.RunningChanged += running =>
        {
            if (running) SetStatus("Running", (Brush)FindResource("Accent"));
        };
        _runner.Completed += (label, ok) =>
        {
            if (_currentTaskId is not null)
            {
                TweaksView.SetTaskResult(_currentTaskId, ok);
                _currentTaskId = null;
            }
            SetStatus(ok ? "Done: " + label : "Finished with issues", (Brush)FindResource(ok ? "Success" : "Warning"));
        };

        SourceInitialized += (_, _) => Win32.ApplyWindowTheme(this, ThemeManager.IsDark);
        UpdateThemeButtons();
        UpdateThemeGlyph();
        UpdateDrawerStatus();
        _ready = true;
        SetPage(settings.Page);
    }

    // ---------------------------------------------------------------- pages

    private void FlipNav_Checked(object sender, RoutedEventArgs e)
    {
        if (_ready) SetPage("flip");
    }

    private void TweaksNav_Checked(object sender, RoutedEventArgs e)
    {
        if (_ready) SetPage("tweaks");
    }

    private void SetPage(string page)
    {
        _page = page.Equals("tweaks", StringComparison.OrdinalIgnoreCase) ? "tweaks" : "flip";
        FlipView.Visibility = _page == "flip" ? Visibility.Visible : Visibility.Collapsed;
        TweaksView.Visibility = _page == "tweaks" ? Visibility.Visible : Visibility.Collapsed;
        FlipNav.IsChecked = _page == "flip";
        TweaksNav.IsChecked = _page == "tweaks";
        PageLabel.Text = _page == "flip" ? "FLIP" : "TWEAKS";
        SettingsStore.Current.Page = _page;
        SettingsStore.Save();
    }

    // ---------------------------------------------------------------- window chrome

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        try { DragMove(); } catch { }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        MaxGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (SettingsPanel.Visibility == Visibility.Visible) CloseSettings();
        else if (DrawerColumn.Width.Value > 0) CloseDrawer();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        var settings = SettingsStore.Current;
        settings.WindowMaximized = WindowState == WindowState.Maximized;
        var bounds = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, ActualWidth, ActualHeight);
        if (bounds.Width >= MinWidth) settings.WindowWidth = bounds.Width;
        if (bounds.Height >= MinHeight) settings.WindowHeight = bounds.Height;
        settings.Page = _page;
        SettingsStore.Save();
        Flip.FlipStore.Save();
    }

    // ---------------------------------------------------------------- activity drawer

    private void Activity_Click(object sender, RoutedEventArgs e)
    {
        if (DrawerColumn.Width.Value > 0) CloseDrawer();
        else OpenDrawer();
    }

    private void CloseDrawer_Click(object sender, RoutedEventArgs e) => CloseDrawer();

    private void OpenDrawer()
    {
        DrawerColumn.Width = new GridLength(388);
        UpdateDrawerStatus();
    }

    private void CloseDrawer() => DrawerColumn.Width = new GridLength(0);

    private void UpdateDrawerStatus()
    {
        DrawerStatus.Text = _runner.IsRunning ? "Task running" : "Idle";
        StatusDot.Fill = (Brush)FindResource(_runner.IsRunning ? "Accent" : "TextDim");
    }

    private void SetStatus(string text, Brush brush)
    {
        DrawerStatus.Text = text;
        StatusDot.Fill = brush;
    }

    private void AppendLog(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        if (LogBox.Text.Length > 180_000)
            LogBox.Text = LogBox.Text[^120_000..];
        LogBox.AppendText(line + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogBox.Clear();

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e) => Win32.OpenFolder(Paths.LogDir);

    private void RunTask(string id, Dictionary<string, string> payload)
    {
        if (_runner.IsRunning)
        {
            OpenDrawer();
            AppendLog("A task is already running. Wait for it to finish.");
            return;
        }
        OpenDrawer();
        _currentTaskId = id;
        TweaksView.SetRunning(id);
        SetStatus("Starting: " + (TaskCatalog.Get(id)?.Label ?? id), (Brush)FindResource("Accent"));
        _ = _runner.RunAsync(id, payload);
    }

    // ---------------------------------------------------------------- settings popover

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsPanel.Visibility == Visibility.Visible) CloseSettings();
        else OpenSettings();
    }

    private void OpenSettings()
    {
        SettingsPanel.Visibility = Visibility.Visible;
        Scrim.Visibility = Visibility.Visible;
        UpdateThemeButtons();
    }

    private void CloseSettings()
    {
        SettingsPanel.Visibility = Visibility.Collapsed;
        Scrim.Visibility = Visibility.Collapsed;
    }

    private void Scrim_Click(object sender, MouseButtonEventArgs e) => CloseSettings();

    private void ThemeSystem_Click(object sender, RoutedEventArgs e) => ApplyTheme("system");
    private void ThemeDark_Click(object sender, RoutedEventArgs e) => ApplyTheme("dark");
    private void ThemeLight_Click(object sender, RoutedEventArgs e) => ApplyTheme("light");

    private void Theme_Click(object sender, RoutedEventArgs e) => ApplyTheme(ThemeManager.IsDark ? "light" : "dark");

    private void ApplyTheme(string theme)
    {
        SettingsStore.Current.Theme = theme;
        SettingsStore.Save();
        ThemeManager.Apply(theme);
        UpdateThemeButtons();
        UpdateThemeGlyph();
    }

    private void UpdateThemeButtons()
    {
        var active = SettingsStore.Current.Theme;
        StyleButton(ThemeSystemButton, active == "system");
        StyleButton(ThemeDarkButton, active == "dark");
        StyleButton(ThemeLightButton, active == "light");
    }

    private void StyleButton(Button button, bool active)
    {
        button.Background = active ? (Brush)FindResource("AccentSoft") : Brushes.Transparent;
        button.BorderBrush = active ? (Brush)FindResource("Accent") : (Brush)FindResource("Line");
    }

    private void UpdateThemeGlyph()
    {
        ThemeGlyph.Text = ThemeManager.IsDark ? "\uE706" : "\uE708";
        ThemeButton.ToolTip = ThemeManager.IsDark ? "Switch to light" : "Switch to dark";
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => Win32.OpenFolder(Paths.DataDir);

    private void OpenSessionLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Paths.LogDir);
            var path = Path.Combine(Paths.LogDir, "session.log");
            if (!File.Exists(path)) File.WriteAllText(path, "");
            Win32.Open(path);
        }
        catch { Win32.OpenFolder(Paths.LogDir); }
    }
}
