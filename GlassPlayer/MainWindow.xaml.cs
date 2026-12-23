using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Runtime.InteropServices;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace VEYRA;

public sealed partial class MainWindow : Window
{
    private readonly IntPtr _hwnd;
    private readonly AppWindow _appWindow;
    private bool _clickThrough;
    private bool _pip;
    private bool _clean;

    [DllImport("VeyraNative.dll", EntryPoint = "VeyraSetClickThrough",
        CallingConvention = CallingConvention.StdCall)]
    private static extern int SetClickThroughNative(IntPtr hwnd, int enabled);

    [DllImport("VeyraNative.dll", EntryPoint = "VeyraSetTopmost",
        CallingConvention = CallingConvention.StdCall)]
    private static extern int SetTopmostNative(IntPtr hwnd, int enabled);

    public MainWindow()
    {
        InitializeComponent();
        _hwnd = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(
            Win32Interop.GetWindowIdFromWindow(_hwnd));
        _appWindow.Title = "VEYRA";
        _appWindow.Resize(new Windows.Graphics.SizeInt32(1240, 790));
        SystemBackdrop = new MicaBackdrop();
        Closed += (_, _) =>
        {
            try { SetClickThroughNative(_hwnd, 0); } catch { }
            try { SetTopmostNative(_hwnd, 0); } catch { }
        };
    }

    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".mp4");
            picker.FileTypeFilter.Add(".mkv");
            picker.FileTypeFilter.Add(".webm");
            picker.FileTypeFilter.Add(".avi");
            picker.FileTypeFilter.Add(".mov");
            picker.FileTypeFilter.Add(".m4v");
            InitializeWithWindow.Initialize(picker, _hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            SelectedFileText.Text = file.Path;
            SelectedFileText.Visibility = Visibility.Visible;
            SourceStatus.Text = "Файл выбран · подключение libmpv будет следующим этапом";
            App.Log("Selected local file: " + file.Path);
        }
        catch (Exception ex)
        {
            App.Log("File picker error: " + ex);
            SourceStatus.Text = "Не удалось открыть диалог выбора файла";
        }
    }

    private void OpenUrl_Click(object sender, RoutedEventArgs e)
    {
        var value = UrlBox.Text.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            SourceStatus.Text = "Введи корректную ссылку http:// или https://";
            return;
        }

        SourceStatus.Text = uri.Host + " · интеграция yt-dlp будет подключена следующим этапом";
        App.Log("Entered media URL: " + uri);
    }

    private void Mouse_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _clickThrough = !_clickThrough;
            if (SetClickThroughNative(_hwnd, _clickThrough ? 1 : 0) == 0)
                throw new InvalidOperationException("Native click-through operation failed.");
            MouseButton.Content = _clickThrough ? "Мышь: PASS" : "Мышь: ON";
        }
        catch (Exception ex)
        {
            _clickThrough = false;
            MouseButton.Content = "Мышь: недоступна";
            App.Log("Click-through error: " + ex);
        }
    }

    private void Pip_Click(object sender, RoutedEventArgs e)
    {
        _pip = !_pip;
        try
        {
            SetTopmostNative(_hwnd, _pip ? 1 : 0);
            _appWindow.Resize(_pip
                ? new Windows.Graphics.SizeInt32(520, 330)
                : new Windows.Graphics.SizeInt32(1240, 790));
        }
        catch (Exception ex) { App.Log("PiP error: " + ex); }
    }

    private void Clean_Click(object sender, RoutedEventArgs e)
    {
        _clean = !_clean;
        Header.Visibility = _clean ? Visibility.Collapsed : Visibility.Visible;
        ControlPanel.Visibility = _clean ? Visibility.Collapsed : Visibility.Visible;
        Stage.Margin = _clean
            ? new Thickness(0)
            : new Thickness(20, 0, 20, 14);
        Grid.SetRowSpan(Stage, _clean ? 3 : 1);
    }

    private void Crop_Click(object sender, RoutedEventArgs e) =>
        SourceStatus.Text = "Crop: панорамирование и масштабирование будут добавлены вместе с libmpv.";

    private void Reset_Click(object sender, RoutedEventArgs e) =>
        SourceStatus.Text = "Настройки изображения сброшены (движок ещё подключается).";
}
