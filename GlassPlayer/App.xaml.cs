using Microsoft.UI.Xaml;
using System;
using System.IO;

namespace VEYRA;

public partial class App : Application
{
    private Window? _window;

    internal static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VEYRA", "startup.log");

    internal static void Log(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath)!;
            Directory.CreateDirectory(directory);
            File.AppendAllText(LogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch { }
    }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log("Unhandled UI exception: " + e.Message);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log("AppDomain exception: " + e.ExceptionObject);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log("=== VEYRA WinUI 3 startup ===");
        Log($"OS: {Environment.OSVersion}; 64-bit: {Environment.Is64BitProcess}");
        _window = new MainWindow();
        _window.Activate();
        Log("MainWindow activated");
    }
}
