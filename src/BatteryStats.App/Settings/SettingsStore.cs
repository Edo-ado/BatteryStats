using System.Text.Json;
using System.Text.Json.Serialization;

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

    /// <summary>Proveedor experimental de Razer (protocolo de OpenRazer, sin verificar con hardware). Desactivado.</summary>
    public bool ExperimentalRazer { get; set; }
}

/// <summary>Ajustes en %APPDATA%\BatteryStats\settings.json.</summary>
public sealed class SettingsStore
{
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
            File.WriteAllText(_path, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
        }
        catch (IOException) { /* no bloquear la app por no poder guardar */ }
        catch (UnauthorizedAccessException) { }
    }

    private AppSettings? TryLoad()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize(File.ReadAllText(_path), SettingsJsonContext.Default.AppSettings) : null;
        }
        catch (Exception)
        {
            return null; // archivo corrupto: se empieza de cero
        }
    }
}

/// <summary>
/// Serializador generado en compilación: la publicación recortada desactiva el JSON por reflexión. Sin esto,
/// leer settings.json fallaba en silencio y la app empezaba (y guardaba) con los valores por defecto.
/// Mismos nombres de propiedad que antes: los settings.json existentes se leen igual.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
