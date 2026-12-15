using KoroQrScanner.Services;
using KoroQrScanner.UI;

namespace KoroQrScanner;

internal static class Program
{
    private const string MutexName = @"Global\KoroQrScanner_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--list-cameras", StringComparer.OrdinalIgnoreCase))
        {
            var cameras = CameraDiscoveryService.EnumerateCameras();
            var primary = CameraDiscoveryService.SelectPrimaryCamera(cameras, null);
            foreach (var cam in cameras)
            {
                bool isPrimary = primary is not null && cam.Index == primary.Index;
                Console.WriteLine($"{(isPrimary ? "*" : " ")} [{cam.Index}] {cam.Name} | Type={cam.DeviceType} | Virtual={cam.IsVirtual} | Path={cam.DevicePath}");
            }
            return;
        }

        using var singleInstanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "KoroQrScanner is already running in the System Tray (bottom-right corner).",
                "KoroQrScanner",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => HandleFatalException(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                HandleFatalException(ex);
            }
        };

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }

    private static void HandleFatalException(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(ConfigService.AppDataFolder);
            string logPath = Path.Combine(ConfigService.AppDataFolder, "crash.log");
            File.AppendAllText(
                logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}");
        }
        catch
        {
            // Ignore logging errors.
        }

        string extraHint = ex is DllNotFoundException ||
                           ex.InnerException is DllNotFoundException ||
                           ex.ToString().Contains("OpenCvSharpExtern", StringComparison.OrdinalIgnoreCase)
            ? "\n\nTip: On a fresh Windows PC, install Microsoft Visual C++ 2015-2022 Redistributable (x64) if OpenCV native DLLs fail to load."
            : string.Empty;

        MessageBox.Show(
            $"An unexpected error occurred:\n{ex.Message}{extraHint}\n\nDetails saved to:\n{Path.Combine(ConfigService.AppDataFolder, "crash.log")}",
            "KoroQrScanner — Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
