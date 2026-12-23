using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace GlassPlayer;

public partial class MainWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int HotkeyIdPass = 0x4101;
    private const int HotkeyIdPip = 0x4102;
    private const int HotkeyIdClean = 0x4103;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkF8 = 0x77, VkF9 = 0x78, VkF10 = 0x79;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtTransientWindow = 3;

    private HwndSource? _source;
    private bool _clickThrough, _pip, _cleanView, _maximized;
    private double _normalWidth = 1180, _normalHeight = 760;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        App.Log("MainWindow_Loaded started");
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            App.Log($"Window handle: 0x{handle.ToInt64():X}");
            int dark = 1, backdrop = DwmsbtTransientWindow;
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);
            RegisterHotKey(handle, HotkeyIdPass, ModNoRepeat, VkF8);
            RegisterHotKey(handle, HotkeyIdPip, ModNoRepeat, VkF9);
            RegisterHotKey(handle, HotkeyIdClean, ModNoRepeat, VkF10);
            App.Log("Window hooks and hotkeys initialized");

            await Browser.EnsureCoreWebView2Async();
            App.Log("WebView2 initialized");
            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            Browser.CoreWebView2.Navigate("https://www.youtube.com");
            StatusText.Text = "Ready · Web player connected";
            App.Log("Initial navigation requested");
        }
        catch (Exception ex)
        {
            App.Log("MainWindow_Loaded exception: " + ex);
            try { StatusText.Text = "Startup error — see startup.log"; } catch { }
            MessageBox.Show($"VEYRA: ошибка инициализации.\n\nЖурнал:\n{App.LogPath}\n\n{ex.Message}",
                "VEYRA — ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        var h = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(h, HotkeyIdPass);
        UnregisterHotKey(h, HotkeyIdPip);
        UnregisterHotKey(h, HotkeyIdClean);
        _source?.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312)
        {
            switch (wParam.ToInt32())
            {
                case HotkeyIdPass: ToggleClickThrough(); break;
                case HotkeyIdPip: TogglePip(); break;
                case HotkeyIdClean: ToggleCleanView(); break;
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void ToggleClickThrough()
    {
        _clickThrough = !_clickThrough;
        var h = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtr(h, GwlExStyle).ToInt64();
        style = _clickThrough ? style | WsExTransparent : style & ~WsExTransparent;
        SetWindowLongPtr(h, GwlExStyle, new IntPtr(style));
        StatusText.Text = _clickThrough ? "Mouse passes through · F8 to interact" : "Mouse interaction enabled";
    }

    private void TogglePip()
    {
        if (!_pip)
        {
            _normalWidth = Width; _normalHeight = Height;
            _pip = true;
            _cleanView = false;
            ApplyChromeVisibility();
            Topmost = true; WindowState = WindowState.Normal;
            Width = 480; Height = 300; ResizeMode = ResizeMode.CanResize;
            Left = SystemParameters.WorkArea.Right - Width - 24;
            Top = SystemParameters.WorkArea.Bottom - Height - 24;
            StatusText.Text = "Picture in picture";
        }
        else
        {
            _pip = false; Topmost = false;
            Width = _normalWidth; Height = _normalHeight;
            Left = (SystemParameters.WorkArea.Width - Width) / 2;
            Top = (SystemParameters.WorkArea.Height - Height) / 2;
            ApplyChromeVisibility();
            StatusText.Text = "Windowed player";
        }
    }

    private void ToggleCleanView()
    {
        _cleanView = !_cleanView;
        ApplyChromeVisibility();
        StatusText.Text = _cleanView ? "Clean video view · Esc to show controls" : "Controls restored";
    }

    private void ApplyChromeVisibility()
    {
        bool visible = !_cleanView;
        TitleBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SourceBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        FooterBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        VideoHint.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        GlassFrame.CornerRadius = visible ? new CornerRadius(20) : new CornerRadius(0);
        GlassFrame.BorderThickness = visible ? new Thickness(1) : new Thickness(0);
        GlassFrame.Background = _cleanView ? System.Windows.Media.Brushes.Black :
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(184, 11, 17, 27));
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _cleanView)
        {
            _cleanView = false; ApplyChromeVisibility(); StatusText.Text = "Controls restored"; e.Handled = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Maximize_Click(sender, e); return; }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        _maximized = !_maximized;
        WindowState = _maximized ? WindowState.Maximized : WindowState.Normal;
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Go_Click(object sender, RoutedEventArgs e)
    {
        var value = UrlBox.Text.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        { StatusText.Text = "Enter a valid http:// or https:// address"; return; }
        Browser.Source = uri; StatusText.Text = "Opening " + uri.Host;
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open video",
            Filter = "Video files|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.m4v|All files|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        Browser.Source = new Uri(Path.GetFullPath(dialog.FileName));
        StatusText.Text = "Playing " + Path.GetFileName(dialog.FileName);
    }
}