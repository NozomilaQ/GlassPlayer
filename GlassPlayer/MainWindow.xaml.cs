using LibVLCSharp.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace GlassPlayer;

public partial class MainWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20L;
    private const long WsExLayered = 0x80000L;
    private const int HotkeyIdPass = 0x4101, HotkeyIdPip = 0x4102, HotkeyIdClean = 0x4103;
    private const uint ModNoRepeat = 0x4000, VkF8 = 0x77, VkF9 = 0x78, VkF10 = 0x79;
    private const uint LwaAlpha = 0x2;
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004,
        SwpNoActivate = 0x0010, SwpFrameChanged = 0x0020;

    private HwndSource? _source;
    private LibVLC? _libVlc;
    private MediaPlayer? _mediaPlayer;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<IntPtr, long> _originalStyles = new();
    private bool _clickThrough, _pip, _cleanView, _seeking, _hasMedia;
    private double _normalWidth = 1240, _normalHeight = 790;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        _clock.Tick += Clock_Tick;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            App.Log("Initializing native LibVLC engine");
            Core.Initialize();
            _libVlc = new LibVLC("--no-video-title-show");
            _mediaPlayer = new MediaPlayer(_libVlc);
            VideoHost.MediaPlayer = _mediaPlayer;
            _mediaPlayer.Volume = (int)VolumeSlider.Value;
            _clock.Start();

            var handle = new WindowInteropHelper(this).Handle;
            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);

            // Windows 11 system backdrop and rounded native window corners.
            // These attributes are optional and safely ignored on older Windows builds.
            try
            {
                int darkMode = 1, backdrop = 4, rounded = 2;
                DwmSetWindowAttribute(handle, 20, ref darkMode, sizeof(int));
                DwmSetWindowAttribute(handle, 38, ref backdrop, sizeof(int));
                DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
            }
            catch (Exception ex) { App.Log("DWM backdrop unavailable: " + ex.Message); }

            RegisterHotKey(handle, HotkeyIdPass, ModNoRepeat, VkF8);
            RegisterHotKey(handle, HotkeyIdPip, ModNoRepeat, VkF9);
            RegisterHotKey(handle, HotkeyIdClean, ModNoRepeat, VkF10);

            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            App.Log("VEYRA ready: LibVLC + WebView2 initialized");
        }
        catch (Exception ex)
        {
            App.Log("Initialization exception: " + ex);
            MessageBox.Show($"VEYRA не смогла инициализировать движок.\n\n{ex.Message}\n\n{App.LogPath}",
                "VEYRA", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _clock.Stop();
        var h = new WindowInteropHelper(this).Handle;
        UnregisterHotKey(h, HotkeyIdPass); UnregisterHotKey(h, HotkeyIdPip); UnregisterHotKey(h, HotkeyIdClean);
        _source?.RemoveHook(WndProc);
        VideoHost.MediaPlayer = null;
        _mediaPlayer?.Stop();
        _mediaPlayer?.Dispose();
        _libVlc?.Dispose();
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
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_clickThrough)
        {
            _originalStyles.Clear();
            ApplyTransparentStyle(hwnd);
            EnumChildWindows(hwnd, (child, _) => { ApplyTransparentStyle(child); return true; }, IntPtr.Zero);
        }
        else
        {
            foreach (var pair in _originalStyles)
            {
                SetWindowLongPtr(pair.Key, GwlExStyle, new IntPtr(pair.Value));
                RefreshWindowStyle(pair.Key);
            }
            _originalStyles.Clear();
        }
        PassButton.Content = _clickThrough ? "⌖   Mouse: PASS" : "⌖   Mouse: ON";
        App.Log("Click-through " + (_clickThrough ? "enabled" : "disabled"));
    }

    private void ApplyTransparentStyle(IntPtr hwnd)
    {
        long original = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        if (!_originalStyles.ContainsKey(hwnd)) _originalStyles[hwnd] = original;
        long updated = original | WsExLayered | WsExTransparent;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(updated));
        SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha);
        RefreshWindowStyle(hwnd);
    }

    private static void RefreshWindowStyle(IntPtr hwnd) =>
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);

    private void TogglePip()
    {
        if (!_pip)
        {
            _normalWidth = Width; _normalHeight = Height;
            _pip = true; _cleanView = true; ApplyChromeVisibility();
            Topmost = true; WindowState = WindowState.Normal;
            Width = 520; Height = 330;
            Left = SystemParameters.WorkArea.Right - Width - 22;
            Top = SystemParameters.WorkArea.Bottom - Height - 22;
        }
        else
        {
            _pip = false; _cleanView = false; Topmost = false;
            Width = _normalWidth; Height = _normalHeight;
            Left = (SystemParameters.WorkArea.Width - Width) / 2;
            Top = (SystemParameters.WorkArea.Height - Height) / 2;
            ApplyChromeVisibility();
        }
    }

    private void ToggleCleanView()
    {
        _cleanView = !_cleanView;
        ApplyChromeVisibility();
    }

    private void ApplyChromeVisibility()
    {
        Header.Visibility = _cleanView ? Visibility.Collapsed : Visibility.Visible;
        ControlPanel.Visibility = _cleanView ? Visibility.Collapsed : Visibility.Visible;
        WindowSurface.CornerRadius = _cleanView ? new CornerRadius(0) : new CornerRadius(32);
        WindowSurface.BorderThickness = _cleanView ? new Thickness(0) : new Thickness(1);
        Grid.SetRow(Stage, 1);
        if (_cleanView)
        {
            Stage.Margin = new Thickness(-18, -18, -18, -18);
            Grid.SetRowSpan(Stage, 2);
        }
        else
        {
            Stage.Margin = new Thickness(0, 8, 0, 12);
            Grid.SetRowSpan(Stage, 1);
        }
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _cleanView) { _cleanView = false; ApplyChromeVisibility(); e.Handled = true; }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; return; }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open video",
            Filter = "Video files|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.m4v;*.mpg;*.mpeg;*.ts;*.m2ts;*.flv;*.wmv;*.ogv|All files|*.*"
        };
        if (dialog.ShowDialog() == true) PlayLocalFile(dialog.FileName);
    }

    private void PlayLocalFile(string path)
    {
        if (_libVlc is null || _mediaPlayer is null) return;
        try
        {
            Browser.Visibility = Visibility.Collapsed;
            VideoHost.Visibility = Visibility.Visible;
            ModeText.Text = "LOCAL PLAYER";
            EmptyState.Visibility = Visibility.Collapsed;
            using var media = new Media(_libVlc, path, FromType.FromPath);
            _mediaPlayer.Play(media);
            _hasMedia = true;
            PlayButton.Content = "Ⅱ";
            App.Log("Playing local file: " + path);
        }
        catch (Exception ex)
        {
            App.Log("Local playback error: " + ex);
            MessageBox.Show("Не удалось открыть видео:\n" + ex.Message, "VEYRA", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(UrlBox.Text.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        { MessageBox.Show("Введите корректную ссылку http:// или https://", "VEYRA"); return; }
        try
        {
            await Browser.EnsureCoreWebView2Async();
            VideoHost.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
            ModeText.Text = "WEB PLAYER";
            Browser.Source = uri;
        }
        catch (Exception ex) { App.Log("Web navigation error: " + ex); MessageBox.Show(ex.Message, "VEYRA"); }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_mediaPlayer is null || !_hasMedia) return;
        if (_mediaPlayer.IsPlaying) { _mediaPlayer.Pause(); PlayButton.Content = "▶"; }
        else { _mediaPlayer.Play(); PlayButton.Content = "Ⅱ"; }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        _mediaPlayer?.Stop(); _hasMedia = false;
        PlayButton.Content = "Ⅱ";
        EmptyState.Visibility = Visibility.Visible;
        CurrentTimeText.Text = "00:00"; DurationText.Text = "00:00"; SeekSlider.Value = 0;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => SeekRelative(-10000);
    private void Forward_Click(object sender, RoutedEventArgs e) => SeekRelative(10000);
    private void SeekRelative(long delta)
    {
        if (_mediaPlayer is null || !_hasMedia) return;
        _mediaPlayer.Time = Math.Max(0, _mediaPlayer.Time + delta);
    }

    private void SeekSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _seeking = true;
    private void SeekSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        _seeking = false;
        if (_mediaPlayer is not null && _mediaPlayer.Length > 0)
            _mediaPlayer.Time = (long)(SeekSlider.Value / 1000d * _mediaPlayer.Length);
    }
    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_mediaPlayer is not null) _mediaPlayer.Volume = (int)e.NewValue;
    }

    private void Clock_Tick(object? sender, EventArgs e)
    {
        if (_mediaPlayer is null || !_hasMedia) return;
        long length = _mediaPlayer.Length, time = _mediaPlayer.Time;
        if (!_seeking && length > 0) SeekSlider.Value = Math.Clamp(time / (double)length * 1000d, 0, 1000);
        CurrentTimeText.Text = FormatTime(time);
        DurationText.Text = FormatTime(length);
        if (!_mediaPlayer.IsPlaying && length > 0 && time >= length - 500) PlayButton.Content = "▶";
    }

    private static string FormatTime(long ms)
    {
        if (ms < 0) ms = 0;
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
    }

    private void PassButton_Click(object sender, RoutedEventArgs e) => ToggleClickThrough();
    private void PipButton_Click(object sender, RoutedEventArgs e) => TogglePip();
    private void CleanButton_Click(object sender, RoutedEventArgs e) => ToggleCleanView();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}