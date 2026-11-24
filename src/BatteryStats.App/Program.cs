using Avalonia;

namespace BatteryStats.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Herramienta de desarrollo: exporta los iconos de bandeja a PNG para revisarlos a ojo.
        var exportIdx = Array.IndexOf(args, "--export-tray-icons");
        if (exportIdx >= 0 && exportIdx + 1 < args.Length)
        {
            BuildAvaloniaApp().SetupWithoutStarting();
            Tray.TrayIconRenderer.ExportSamples(args[exportIdx + 1]);
            return;
        }

        if (!SingleInstance.TryAcquire()) return; // ya está abierta: se le pidió mostrar su ventana
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
