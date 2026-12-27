using Microsoft.UI.Xaml;

namespace Centrum;

public partial class App : Application
{
    private Window? _window;
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Centrum",
        "startup.log");

    public App()
    {
        UnhandledException += (_, e) =>
        {
            Log($"WinUI diagnostic message: {e.Message}");
            LogException("WinUI", e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogException(".NET", e.ExceptionObject as Exception);

        Log("App constructor started.");
        InitializeComponent();
        Log("App XAML initialized.");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log("Launch requested.");
        _window = new MainWindow();
        _window.Activate();
        Log("Main window activated.");
        _ = ((MainWindow)_window).CheckForUpdatesAfterStartupAsync();
    }

    private static void LogException(string source, Exception? exception)
    {
        if (exception is null)
        {
            Log($"Unhandled {source} exception (details unavailable).");
            return;
        }

        Log($"Unhandled {source} exception: {exception}");
        Log($"Exception HRESULT: 0x{exception.HResult:X8}");
        foreach (string propertyName in new[] { "LineNumber", "LinePosition", "ExtendedErrorCode", "InnerException" })
        {
            try
            {
                var value = exception.GetType().GetProperty(propertyName)?.GetValue(exception);
                if (value is not null) Log($"Exception {propertyName}: {value}");
            }
            catch
            {
                // Some WinRT exception properties cannot be read through reflection.
            }
        }
    }

    private static void Log(string message)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath)!;
            Directory.CreateDirectory(directory);
            File.AppendAllText(LogPath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never prevent the application from starting or shutting down.
        }
    }
}

