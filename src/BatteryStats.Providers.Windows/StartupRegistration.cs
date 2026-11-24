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

    public void RefreshPathIfEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key?.GetValue(valueName) is string current && current != Command)
            key.SetValue(valueName, Command, RegistryValueKind.String);
    }
}
