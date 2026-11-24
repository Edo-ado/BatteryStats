using BatteryStats.Providers.Windows;
using Microsoft.Win32;

namespace BatteryStats.Core.Tests;

/// <summary>Usa una clave temporal propia (no la de inicio real de Windows) y la borra al terminar.</summary>
public sealed class StartupRegistrationTests : IDisposable
{
    private readonly string _key = $@"Software\BatteryStats.Tests\{Guid.NewGuid():N}";

    [Fact]
    public void Enable_disable_and_refresh_path()
    {
        var s = new StartupRegistration(_key);
        Assert.False(s.IsEnabled());

        s.SetEnabled(true);
        Assert.True(s.IsEnabled());
        using (var k = Registry.CurrentUser.OpenSubKey(_key)!)
        {
            var cmd = (string)k.GetValue("BatteryStats")!;
            Assert.EndsWith("--minimized", cmd);
            Assert.StartsWith("\"", cmd);
        }

        // Si la app se movió de carpeta, se corrige la ruta guardada.
        using (var k = Registry.CurrentUser.OpenSubKey(_key, writable: true)!)
            k.SetValue("BatteryStats", "\"C:\ruta\vieja.exe\" --minimized");
        s.RefreshPathIfEnabled();
        using (var k = Registry.CurrentUser.OpenSubKey(_key)!)
            Assert.Equal(s.Command, k.GetValue("BatteryStats"));

        s.SetEnabled(false);
        Assert.False(s.IsEnabled());
        s.SetEnabled(false); // idempotente
    }

    [Fact]
    public void Another_existing_copy_does_not_hijack_the_startup_entry()
    {
        // Caso real: abrir una compilación de prueba en otra carpeta reescribía el inicio con Windows hacia ella.
        var s = new StartupRegistration(_key);
        s.SetEnabled(true);
        var otherExisting = $"\"{typeof(StartupRegistrationTests).Assembly.Location}\" --minimized";
        using (var k = Registry.CurrentUser.OpenSubKey(_key, writable: true)!)
            k.SetValue("BatteryStats", otherExisting);

        s.RefreshPathIfEnabled();

        using var after = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(otherExisting, after.GetValue("BatteryStats"));
    }

    [Fact]
    public void Uninstall_removes_only_the_entry_of_the_installed_copy()
    {
        var s = new StartupRegistration(_key);
        using (var k = Registry.CurrentUser.CreateSubKey(_key, writable: true))
            k.SetValue("BatteryStats", "\"C:\\Users\\x\\AppData\\Local\\BatteryStats\\current\\BatteryStats.App.exe\" --minimized");

        Assert.False(s.RemoveIfPointsInto(@"C:\Proyectos\BatteryStats\bin"));          // otra copia: no se toca
        Assert.True(s.IsEnabled());
        Assert.True(s.RemoveIfPointsInto(@"C:\Users\x\AppData\Local\BatteryStats"));   // la instalada: se quita
        Assert.False(s.IsEnabled());
        Assert.False(s.RemoveIfPointsInto(@"C:\Users\x\AppData\Local\BatteryStats"));  // sin entrada: nada
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\app.exe --minimized", "C:\\app.exe")]
    [InlineData("C:\\app.exe", "C:\\app.exe")]
    public void Exe_path_is_extracted_from_the_command(string command, string expected) =>
        Assert.Equal(expected, StartupRegistration.ExePathOf(command));

    [Fact]
    public void Refresh_does_nothing_when_disabled()
    {
        var s = new StartupRegistration(_key);
        s.RefreshPathIfEnabled();
        Assert.False(s.IsEnabled());
    }

    public void Dispose() =>
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\BatteryStats.Tests", throwOnMissingSubKey: false);
}
