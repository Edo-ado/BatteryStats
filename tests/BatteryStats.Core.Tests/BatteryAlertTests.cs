using BatteryStats.Core;

namespace BatteryStats.Core.Tests;

public class BatteryAlertTests
{
    private static MergedDevice Dev(int? percent, ChargingState charging = ChargingState.Discharging,
        bool connected = true, bool live = true, string id = "m1")
    {
        var battery = percent is null && charging == ChargingState.Unknown
            ? null
            : new BatteryInfo(percent, charging, "t", DateTimeOffset.Now) { IsLive = live };
        var snap = new DeviceSnapshot { Key = id, Name = "G502", ProviderName = "t", IsConnected = connected, Battery = battery };
        return new MergedDevice(id, "G502", DeviceKind.Mouse, Transport.Usb, null, VendorIdSource.Unknown, null, null,
            battery, BrandMatch.Unknown, [snap]);
    }

    [Fact]
    public void Low_battery_alerts_once_until_rearmed()
    {
        var t = new BatteryAlertTracker { LowThreshold = 20 };
        Assert.Empty(t.Evaluate([Dev(50)]));

        var a = Assert.Single(t.Evaluate([Dev(19)]));
        Assert.Equal(BatteryAlertKind.Low, a.Kind);
        Assert.Equal(19, a.Percent);

        Assert.Empty(t.Evaluate([Dev(15)]));        // sigue baja: no repite
        Assert.Empty(t.Evaluate([Dev(22)]));        // dentro del margen: no se rearma
        Assert.Empty(t.Evaluate([Dev(18)]));
        Assert.Empty(t.Evaluate([Dev(30)]));        // sube de umbral + margen: se rearma
        Assert.Single(t.Evaluate([Dev(20)]));
    }

    [Fact]
    public void Low_battery_already_low_at_startup_is_reported()
    {
        var t = new BatteryAlertTracker();
        Assert.Single(t.Evaluate([Dev(10)]));
    }

    [Fact]
    public void Charging_rearms_low_and_does_not_alert()
    {
        var t = new BatteryAlertTracker();
        Assert.Single(t.Evaluate([Dev(10)]));
        Assert.Empty(t.Evaluate([Dev(11, ChargingState.Charging)]));
        Assert.Single(t.Evaluate([Dev(12)]));       // desenchufado aún bajo: vuelve a avisar
    }

    [Fact]
    public void Full_charge_alerts_once_but_not_on_first_scan()
    {
        var t = new BatteryAlertTracker();
        Assert.Empty(t.Evaluate([Dev(100, ChargingState.Full)])); // ya estaba lleno al abrir la app
        Assert.Empty(t.Evaluate([Dev(100, ChargingState.Full)]));
        Assert.Empty(t.Evaluate([Dev(80)]));                       // desenchufado: se rearma
        Assert.Empty(t.Evaluate([Dev(90, ChargingState.Charging)]));
        var a = Assert.Single(t.Evaluate([Dev(100, ChargingState.Charging)]));
        Assert.Equal(BatteryAlertKind.Full, a.Kind);
        Assert.Empty(t.Evaluate([Dev(100, ChargingState.Full)]));
    }

    [Fact]
    public void Ignores_disconnected_and_non_live_data()
    {
        var t = new BatteryAlertTracker();
        Assert.Empty(t.Evaluate([Dev(5, connected: false)]));
        Assert.Empty(t.Evaluate([Dev(5, live: false)]));
    }

    [Fact]
    public void Disabled_notifications_are_not_emitted()
    {
        var t = new BatteryAlertTracker { NotifyLow = false };
        Assert.Empty(t.Evaluate([Dev(5)]));
    }
}
