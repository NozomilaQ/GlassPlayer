using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GlassPlayer;

public partial class MainWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int HotkeyIdPass = 0x4101;
    private const int HotkeyIdPip = 0x4102;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkF8 = 0x77;
    private const uint VkF9 = 0x78;

    private HwndSource? _source;
    private bool _clickThrough;
    private bool _pip;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            Browser.Source = new Uri("https://www.youtube.com");
            StatusText.Text = "Web player ready";
        }
        catch (Exception ex)
        {
            StatusText.Text = "WebView2 error: " + ex.Message;
        }

        var handle = new WindowInteropHelper(this).Handle;
        _source = HwndSource.FromHwnd(handle);
        _source.AddHook(WndProc);
        RegisterHotKey(handle, HotkeyIdPass, ModNoRepeat, VkF8);
        RegisterHotKey(handle, HotkeyIdPip, ModNoRepeat, VkF9);
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(handle, HotkeyIdPass);
        UnregisterHotKey(handle, HotkeyIdPip);
        _source?.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmHotkey = 0x0312;
        if (msg == WmHotkey)
        {
            if (wParam.ToInt32() == HotkeyIdPass) ToggleClickThrough();
            if (wParam.ToInt32() == HotkeyIdPip) TogglePip();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void ToggleClickThrough()
    {
        _clickThrough = !_clickThrough;
        var handle = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        style = _clickThrough ? style | WsExTransparent : style & ~WsExTransparent;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
        PassButton.Content = _clickThrough ? "Mouse pass-through: ON" : "Mouse pass-through: OFF";
        StatusText.Text = _clickThrough ? "Mouse input passes through (F8 to interact)" : "Mouse interaction enabled";
    }

    private void TogglePip()
    {
        _pip = !_pip;
        if (_pip)
        {
            WindowState = WindowState.Normal;
            Topmost = true;
            Width = 480;
            Height = 300;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = SystemParameters.WorkArea.Right - Width - 24;
            Top = SystemParameters.WorkArea.Bottom - Height - 24;
            PipButton.Content = "Exit PiP";
            StatusText.Text = "Picture-in-picture mode";
        }
        else
        {
            Topmost = false;
            Width = 1180;
            Height = 760;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            PipButton.Content = "PiP mode";
            StatusText.Text = "Windowed mode";
        }
    }

    private void PassButton_Click(object sender, RoutedEventArgs e) => ToggleClickThrough();
    private void PipButton_Click(object sender, RoutedEventArgs e) => TogglePip();

    private void Go_Click(object sender, RoutedEventArgs e)
    {
        var text = UrlBox.Text.Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            StatusText.Text = "Enter a valid http:// or https:// URL";
            return;
        }
        Browser.Source = uri;
        StatusText.Text = "Opening " + uri.Host;
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open video",
            Filter = "Video files|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.m4v|All files|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        var fileUri = new Uri(Path.GetFullPath(dialog.FileName));
        Browser.Source = fileUri;
        StatusText.Text = "Opened " + Path.GetFileName(dialog.FileName);
    }
}