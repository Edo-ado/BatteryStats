using System.Text.Json;

namespace BatteryStats.App.Settings;

public sealed class AppSettings
{
    /// <summary>IDs de dispositivos que se muestran como icono propio en la bandeja.</summary>
    public HashSet<string> PinnedDevices { get; set; } = [];

    /// <summary>En el primer escaneo se fijan automáticamente los dispositivos con batería.</summary>
    public bool InitialPinDone { get; set; }

    /// <summary>Avisos de batería baja y carga completa.</summary>
    public bool BatteryAlerts { get; set; } = true;

    /// <summary>Porcentaje a partir del cual se avisa de batería baja.</summary>
    public int LowBatteryThreshold { get; set; } = 20;

    /// <summary>Color de acento (hex de AccentPalette).</summary>
    public string AccentColor { get; set; } = "#00E5A0";

    /// <summary>Cada cuánto se escanean los dispositivos (30, 60, 120 o 300 s).</summary>
    public int RefreshIntervalSeconds { get; set; } = 60;
}

/// <summary>Ajustes en %APPDATA%\BatteryStats\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _path;

    public AppSettings Current { get; }

    public SettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryStats", "settings.json");
        Current = TryLoad() ?? new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(Current, Json));
        }
        catch (IOException) { /* no bloquear la app por no poder guardar */ }
        catch (UnauthorizedAccessException) { }
    }

    private AppSettings? TryLoad()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) : null;
        }
        catch (Exception)
        {
            return null; // archivo corrupto: se empieza de cero
        }
    }
}
