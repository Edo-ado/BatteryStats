using BatteryStats.App.Settings;

namespace BatteryStats.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"bs-settings-{Guid.NewGuid():N}.json");

    [Fact]
    public void Reads_settings_written_by_previous_versions()
    {
        // Formato real de settings.json escrito por la v0.5.0 (serializador por reflexión).
        File.WriteAllText(_path, """
            {
              "PinnedDevices": [ "bt:578F3BB59BBE", "bt:146C27515108" ],
              "InitialPinDone": true,
              "BatteryAlerts": false,
              "LowBatteryThreshold": 15,
              "AccentColor": "#A78BFA",
              "RefreshIntervalSeconds": 30
            }
            """);

        var s = new SettingsStore(_path).Current;

        Assert.Equal(["bt:146C27515108", "bt:578F3BB59BBE"], s.PinnedDevices.Order());
        Assert.True(s.InitialPinDone);
        Assert.False(s.BatteryAlerts);
        Assert.Equal(15, s.LowBatteryThreshold);
        Assert.Equal("#A78BFA", s.AccentColor);
        Assert.Equal(30, s.RefreshIntervalSeconds);
    }

    [Fact]
    public void Round_trip_keeps_everything()
    {
        var a = new SettingsStore(_path);
        a.Current.PinnedDevices.Add("Logitech HID++:Usb:046D:C539::01");
        a.Current.AccentColor = "#22D3EE";
        a.Save();

        var b = new SettingsStore(_path).Current;
        Assert.Contains("Logitech HID++:Usb:046D:C539::01", b.PinnedDevices);
        Assert.Equal("#22D3EE", b.AccentColor);
    }

    [Fact]
    public void Missing_new_fields_take_defaults()
    {
        File.WriteAllText(_path, """{ "PinnedDevices": [], "InitialPinDone": true }""");
        var s = new SettingsStore(_path).Current;
        Assert.True(s.BatteryAlerts);
        Assert.Equal(20, s.LowBatteryThreshold);
        Assert.Equal(60, s.RefreshIntervalSeconds);
    }

    public void Dispose() => File.Delete(_path);
}
