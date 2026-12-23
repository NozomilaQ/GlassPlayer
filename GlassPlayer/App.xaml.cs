using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace GlassPlayer;

public partial class App : Application
{
    internal static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VEYRA", "startup.log");

    internal static void Log(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath)!;
            Directory.CreateDirectory(directory);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Log("=== VEYRA startup ===");
            Log($"OS: {Environment.OSVersion}; 64-bit: {Environment.Is64BitOperatingSystem}; Process 64-bit: {Environment.Is64BitProcess}");
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                Log("AppDomain unhandled exception: " + args.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                Log("Unobserved task exception: " + args.Exception);
                args.SetObserved();
            };

            base.OnStartup(e);
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            Log("MainWindow.Show() completed");
        }
        catch (Exception ex)
        {
            Log("Startup exception: " + ex);
            MessageBox.Show(
                $"VEYRA не смогла запуститься.\n\nПодробности записаны в:\n{LogPath}\n\n{ex.Message}",
                "VEYRA — ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("Dispatcher exception: " + e.Exception);
        MessageBox.Show(
            $"Произошла ошибка VEYRA.\n\nЖурнал:\n{LogPath}\n\n{e.Exception.Message}",
            "VEYRA — ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}