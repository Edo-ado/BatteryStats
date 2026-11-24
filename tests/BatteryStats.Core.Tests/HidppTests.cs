using BatteryStats.Core;
using BatteryStats.Providers.Windows.Logitech;

namespace BatteryStats.Core.Tests;

/// <summary>
/// Dispositivo HID++ 2.0 simulado detrás de un receptor: responde a Root (getFeature/ping),
/// DeviceNameType y la feature de batería que se le configure.
/// </summary>
internal sealed class FakeHidppDevice : IHidppTransport
{
    private readonly Queue<byte[]> _out = new();
    public byte Index { get; init; } = 1;
    public string Name { get; init; } = "G305";
    public byte Type { get; init; } = 3;
    public Dictionary<ushort, byte> Features { get; init; } = new() { [0x0005] = 1, [0x1004] = 2 };
    public Func<ushort, byte, byte[]>? FeatureHandler { get; init; }
    public bool Asleep { get; init; }
    /// <summary>Simula a G HUB hablando con el mismo receptor: inyecta una respuesta ajena antes de la nuestra.</summary>
    public bool NoiseFromOtherSoftware { get; init; }

    public void Write(byte[] req)
    {
        if (Asleep || req[1] != Index) return; // sin respuesta → timeout

        if (NoiseFromOtherSoftware)
            _out.Enqueue(Report(req[1], req[2], (byte)((req[3] & 0xF0) | 0x03), [0x99, 0x99, 0x99]));

        var feat = req[2];
        var fn = (byte)(req[3] >> 4);
        byte[] p = [];

        if (feat == 0)
        {
            if (fn == 0)
            {
                var id = (ushort)(req[4] << 8 | req[5]);
                p = [Features.GetValueOrDefault(id), 0, 0];
            }
            else if (fn == 1) p = [4, 2, req[6]]; // protocolo 4.2, eco del ping
        }
        else
        {
            var id = Features.First(kv => kv.Value == feat).Key;
            if (id == 0x0005)
            {
                var bytes = System.Text.Encoding.ASCII.GetBytes(Name);
                p = fn switch
                {
                    0 => [(byte)bytes.Length],
                    1 => bytes.Skip(req[4]).Take(16).ToArray(),
                    2 => [Type],
                    _ => [],
                };
            }
            else if (FeatureHandler is not null) p = FeatureHandler(id, fn);
        }

        _out.Enqueue(Report(req[1], req[2], req[3], p));
    }

    private static byte[] Report(byte dev, byte feat, byte fnSw, byte[] p)
    {
        var r = new byte[20];
        r[0] = 0x11; r[1] = dev; r[2] = feat; r[3] = fnSw;
        p.CopyTo(r, 4);
        return r;
    }

    public byte[]? Read(int timeoutMs) => _out.Count > 0 ? _out.Dequeue() : null;
    public void Dispose() { }
}

public class HidppTests
{
    [Fact]
    public void Reads_name_type_and_unified_battery_while_charging()
    {
        var fake = new FakeHidppDevice
        {
            Name = "PRO X Wireless Superlight",
            FeatureHandler = (id, fn) => fn == 0 ? [0x0F, 0x02] : [83, 0x04, 1, 1], // soporta %, 83 %, cargando
        };
        var d = new HidppDevice(new HidppClient(fake, 50), 1);

        Assert.Equal((byte)4, d.Ping()!.Value.Major);
        Assert.Equal("PRO X Wireless Superlight", d.GetName());
        Assert.Equal(DeviceKind.Mouse, HidppDevice.MapType(d.GetRawType()));

        var b = d.GetBattery("test")!;
        Assert.Equal(83, b.Percent);
        Assert.Equal(ChargingState.Charging, b.Charging);
    }

    [Fact]
    public void Name_longer_than_one_chunk()
    {
        var fake = new FakeHidppDevice { Name = "Wireless Mouse MX Master 3S For Business" };
        Assert.Equal(fake.Name, new HidppDevice(new HidppClient(fake, 50), 1).GetName());
    }

    [Fact]
    public void Falls_back_to_battery_voltage()
    {
        var fake = new FakeHidppDevice
        {
            Features = new() { [0x0005] = 1, [0x1001] = 3 },
            FeatureHandler = (id, fn) => [0x0F, 0x14, 0x00], // 3860 mV, descargando
        };
        var b = new HidppDevice(new HidppClient(fake, 50), 1).GetBattery("test")!;
        Assert.Equal(60, b.Percent);
        Assert.Equal(ChargingState.Discharging, b.Charging);
    }

    [Fact]
    public void Sleeping_device_returns_null_without_throwing()
    {
        var fake = new FakeHidppDevice { Asleep = true };
        Assert.Null(new HidppDevice(new HidppClient(fake, 20), 1).Ping());
    }

    [Fact]
    public void Empty_receiver_slot_is_ignored()
    {
        var fake = new FakeHidppDevice { Index = 1 };
        Assert.Null(new HidppDevice(new HidppClient(fake, 20), 2).Ping());
    }

    [Fact]
    public void Ignores_responses_meant_for_other_software()
    {
        var fake = new FakeHidppDevice { NoiseFromOtherSoftware = true };
        Assert.Equal("G305", new HidppDevice(new HidppClient(fake, 50), 1).GetName());
    }

    [Theory]
    [InlineData(4200, 100)]
    [InlineData(3811, 50)]
    [InlineData(3500, 0)]
    [InlineData(3000, 0)]
    public void Voltage_curve(int mv, int expected) => Assert.Equal(expected, HidppDevice.VoltageToPercent(mv));

    [Fact]
    public void Voltage_flags_full_charge()
    {
        var b = HidppDevice.ParseBatteryVoltage([0x10, 0x5A, 0x81], "t", DateTimeOffset.Now);
        Assert.Equal(ChargingState.Full, b.Charging);
    }

    [Fact]
    public void Unified_battery_without_percent_uses_level()
    {
        var b = HidppDevice.ParseUnifiedBattery([0x0F, 0x00], [0, 0x02, 0, 0], "t", DateTimeOffset.Now);
        Assert.Equal(20, b.Percent);
    }
}

public class RegistryReceiverTests
{
    private static readonly DeviceRegistry Registry = new(new BrandClassifier(BrandCatalog.LoadEmbedded()));

    [Fact]
    public void Receiver_entry_merges_with_device_behind_it()
    {
        var hid = new DeviceSnapshot { Key = "Usb:046D:C539", Name = "USB Receiver", ProviderName = "HID", Priority = 1, VendorId = 0x046D, ProductId = 0xC539, Transport = Transport.Usb, Kind = DeviceKind.Mouse };
        var hidpp = hid with
        {
            Key = "Usb:046D:C539::01", Name = "G Pro Wireless", ProviderName = "Logitech HID++", Priority = 30,
            Battery = new BatteryInfo(64, ChargingState.Discharging, "Logitech HID++", DateTimeOffset.Now),
        };

        var d = Assert.Single(Registry.Merge([hid, hidpp]));
        Assert.Equal("G Pro Wireless", d.Name);
        Assert.Equal(64, d.Battery!.Percent);
    }

    [Fact]
    public void Two_devices_on_one_unifying_receiver_stay_separate()
    {
        var hid = new DeviceSnapshot { Key = "Usb:046D:C52B", Name = "USB Receiver", ProviderName = "HID", VendorId = 0x046D, ProductId = 0xC52B, Transport = Transport.Usb };
        var mouse = hid with { Key = "r:01", Name = "M720", ProviderName = "Logitech HID++", Priority = 30, Kind = DeviceKind.Mouse };
        var kb = mouse with { Key = "r:02", Name = "K780", Kind = DeviceKind.Keyboard };

        var list = Registry.Merge([hid, mouse, kb]);
        Assert.Equal(2, list.Count);
        Assert.Contains(list, d => d.Name == "M720");
        Assert.Contains(list, d => d.Name == "K780");
    }
}

public class LogitechIdleReceiverTests
{
    [Theory]
    [InlineData(0, Transport.Usb, "USB Receiver", true)]         // receptor sin mouse encendido
    [InlineData(1, Transport.Usb, "USB Receiver", false)]        // receptor con dispositivo activo
    [InlineData(0, Transport.Usb, "G733 Gaming Headset", false)] // headset sin HID++ 2.0: no se oculta
    [InlineData(0, Transport.Usb, "G502 HERO Gaming Mouse", false)] // por cable o timeout puntual
    [InlineData(0, Transport.Usb, null, false)]
    [InlineData(0, Transport.BluetoothLE, "USB Receiver", false)]
    public void Only_receivers_without_devices_are_idle(int found, Transport t, string? product, bool expected) =>
        Assert.Equal(expected, BatteryStats.Providers.Windows.Logitech.LogitechHidppProvider.IsIdleReceiver(found, t, product));
}
