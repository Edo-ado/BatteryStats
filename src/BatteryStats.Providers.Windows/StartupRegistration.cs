using Microsoft.Win32;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// "Iniciar con Windows": una entrada en HKCU\…\Run (solo para el usuario actual, sin permisos de administrador)
/// que abre la app oculta en la bandeja (--minimized). El registro es la única fuente de verdad: si el usuario la
/// quita desde el Administrador de tareas → Inicio, la casilla lo refleja.
/// </summary>
public sealed class StartupRegistration(string keyPath = StartupRegistration.RunKey, string valueName = "BatteryStats")
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string Command => $"\"{Environment.ProcessPath}\" --minimized";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue(valueName) is string;
    }

    /// <summary>Si ya estaba activado pero apunta a otro ejecutable (la app se movió), lo actualiza.</summary>
    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        if (enabled) key.SetValue(valueName, Command, RegistryValueKind.String);
        else key.DeleteValue(valueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Corrige la ruta SOLO si el ejecutable registrado ya no existe (la app se movió o se reinstaló en otra
    /// carpeta). No la cambia por abrir otra copia de la app (p. ej. una compilación de prueba), que antes
    /// secuestraba el inicio con Windows hacia esa copia.
    /// </summary>
    public void RefreshPathIfEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key?.GetValue(valueName) is string current && current != Command && !File.Exists(ExePathOf(current)))
            key.SetValue(valueName, Command, RegistryValueKind.String);
    }

    /// <summary>
    /// Al desinstalar: quita la entrada de inicio SOLO si apunta a un ejecutable dentro de
    /// <paramref name="installDirectory"/> (no toca la de otra copia, p. ej. una compilación de desarrollo).
    /// </summary>
    public bool RemoveIfPointsInto(string installDirectory)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key?.GetValue(valueName) is not string current) return false;

        var exe = Path.GetFullPath(ExePathOf(current));
        var dir = Path.GetFullPath(installDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return false;

        key.DeleteValue(valueName, throwOnMissingValue: false);
        return true;
    }

    /// <summary>"\"C:\ruta\app.exe\" --minimized" → "C:\ruta\app.exe".</summary>
    public static string ExePathOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 0 ? command[1..end] : command.Trim('"');
        }
        var space = command.IndexOf(' ');
        return space > 0 ? command[..space] : command;
    }
}
