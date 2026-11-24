using Avalonia;
using Velopack;

namespace BatteryStats.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Instalador (Velopack): debe ir lo primero. En los eventos de instalación/desinstalación ejecuta los
        // ganchos y termina; en un arranque normal no hace nada. Sin actualizaciones automáticas (repo privado).
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                // La app instalada vive en %LocalAppData%\BatteryStats\current\: su carpeta padre es la instalación.
                var installRoot = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.FullName
                                  ?? AppContext.BaseDirectory;
                new Providers.Windows.StartupRegistration().RemoveIfPointsInto(installRoot);
            })
            .Run();

        // Herramienta de desarrollo: exporta los iconos de bandeja a PNG para revisarlos a ojo.
        var exportIdx = Array.IndexOf(args, "--export-tray-icons");
        if (exportIdx >= 0 && exportIdx + 1 < args.Length)
        {
            BuildAvaloniaApp().SetupWithoutStarting();
            Tray.TrayIconRenderer.ExportSamples(args[exportIdx + 1]);
            return;
        }

        if (!SingleInstance.TryAcquire()) return; // ya está abierta: se le pidió mostrar su ventana
        BuildAvaloniaApp(gpuRender: args.Contains("--gpu-render"))
            .StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>
    /// Dibujo por software por defecto: la interfaz es estática y se ve igual, pero el contexto de GPU
    /// (ANGLE/Direct3D) costaba ~95 MB de RAM privada con la ventana abierta y ~53 MB oculta (docs/04-recursos.md).
    /// </summary>
    /// <param name="gpuRender">Desarrollo: volver al dibujo por GPU para comparar.</param>
    public static AppBuilder BuildAvaloniaApp(bool gpuRender = false)
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
        if (!gpuRender)
            builder = builder.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
        return builder;
    }
}
