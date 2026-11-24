using BatteryStats.Core;

namespace BatteryStats.Core.Tests;

public class HardwareIdParserTests
{
    [Fact]
    public void Usb_hid_id()
    {
        var r = HardwareIdParser.Parse(@"HID\VID_046D&PID_C539&MI_01");
        Assert.Equal((ushort)0x046D, r.VendorId);
        Assert.Equal((ushort)0xC539, r.ProductId);
        Assert.Equal(VendorIdSource.Usb, r.Source);
        Assert.Equal(Transport.Usb, r.Transport);
    }

    [Fact]
    public void Bluetooth_classic_with_usb_vid_source()
    {
        var r = HardwareIdParser.Parse(@"BTHENUM\{0000110b-0000-1000-8000-00805f9b34fb}_VID&0002046d_PID&b023");
        Assert.Equal((ushort)0x046D, r.VendorId);
        Assert.Equal(VendorIdSource.Usb, r.Source);
        Assert.Equal((ushort)0xB023, r.ProductId);
        Assert.Equal(Transport.BluetoothClassic, r.Transport);
    }

    [Fact]
    public void Bluetooth_sig_vid_source()
    {
        var r = HardwareIdParser.Parse(@"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_VID&0001004c_PID&2002");
        Assert.Equal((ushort)0x004C, r.VendorId);
        Assert.Equal(VendorIdSource.BluetoothSig, r.Source);
    }

    [Fact]
    public void Ble_hid_path_and_address()
    {
        var r = HardwareIdParser.Parse(
            @"\\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02046d_PID&b023_REV&0011_d1a2b3c4d5e6&Col01#a&1&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}");
        Assert.Equal(Transport.BluetoothLE, r.Transport);
        Assert.Equal((ushort)0x046D, r.VendorId);
        Assert.Equal((ushort)0xB023, r.ProductId);
        Assert.Equal("D1A2B3C4D5E6", r.BluetoothAddress);
    }

    [Fact]
    public void Ble_device_node_address()
    {
        var r = HardwareIdParser.Parse(@"BTHLE\DEV_C1D2E3F4A5B6\7&2A3B4C5D&0&C1D2E3F4A5B6");
        Assert.Equal(Transport.BluetoothLE, r.Transport);
        Assert.Equal("C1D2E3F4A5B6", r.BluetoothAddress);
    }
}

public class BrandClassifierTests
{
    private static readonly BrandClassifier Classifier = new(BrandCatalog.LoadEmbedded());

    private static DeviceSnapshot Snap(string name, ushort? vid = null, VendorIdSource src = VendorIdSource.Usb, string? mfr = null) => new()
    {
        Key = name, Name = name, ProviderName = "test", VendorId = vid, VendorIdSource = src, Manufacturer = mfr,
    };

    [Fact]
    public void Known_by_usb_vid()
    {
        var m = Classifier.Classify(Snap("USB Receiver", 0x046D));
        Assert.Equal(BrandCategory.Known, m.Category);
        Assert.Equal("logitech", m.Brand!.Id);
        Assert.NotEmpty(m.Brand.Software);
    }

    [Fact]
    public void Known_by_bluetooth_sig_company()
    {
        var m = Classifier.Classify(Snap("AirPods Pro", 0x004C, VendorIdSource.BluetoothSig));
        Assert.Equal("apple", m.Brand!.Id);
    }

    [Fact]
    public void Sig_company_id_is_not_confused_with_usb_vid()
    {
        // 0x0006 es Microsoft como company ID SIG, pero no es un VID USB catalogado.
        var m = Classifier.Classify(Snap("Dispositivo", 0x0006, VendorIdSource.BluetoothSig));
        Assert.Equal("microsoft", m.Brand!.Id);
    }

    [Fact]
    public void Generic_by_chip_vendor()
    {
        var m = Classifier.Classify(Snap("2.4G Wireless Mouse", 0x258A));
        Assert.Equal(BrandCategory.Generic, m.Category);
        Assert.Equal("Sino Wealth", m.ChipVendor);
    }

    [Fact]
    public void Real_brand_on_chip_vendor_vid_wins_by_name()
    {
        var m = Classifier.Classify(Snap("Glorious Model O Wireless", 0x258A));
        Assert.Equal(BrandCategory.Known, m.Category);
        Assert.Equal("glorious", m.Brand!.Id);
    }

    [Fact]
    public void Unknown_vid_is_not_called_generic()
    {
        var m = Classifier.Classify(Snap("Algo", 0xABCD));
        Assert.Equal(BrandCategory.Unknown, m.Category);
    }
}

public class DeviceRegistryTests
{
    private static readonly DeviceRegistry Registry = new(new BrandClassifier(BrandCatalog.LoadEmbedded()));

    [Fact]
    public void Merges_by_bluetooth_address_and_prefers_higher_priority_battery()
    {
        var pnp = new DeviceSnapshot
        {
            Key = "a", Name = "WH-1000XM4", ProviderName = "pnp", Priority = 10, BluetoothAddress = "AABBCCDDEEFF",
            Transport = Transport.BluetoothClassic, Battery = new BatteryInfo(70, ChargingState.Unknown, "pnp", DateTimeOffset.Now),
        };
        var gatt = pnp with
        {
            Key = "b", ProviderName = "gatt", Priority = 20,
            Battery = new BatteryInfo(72, ChargingState.Charging, "gatt", DateTimeOffset.Now),
        };

        var merged = Assert.Single(Registry.Merge([pnp, gatt]));
        Assert.Equal(72, merged.Battery!.Percent);
        Assert.Equal(ChargingState.Charging, merged.Battery.Charging);
        Assert.Equal(DeviceKind.Headset, merged.Kind);
        Assert.Equal("sony", merged.Brand.Brand!.Id);
    }

    [Fact]
    public void Does_not_merge_same_vid_pid_on_different_transports()
    {
        var usb = new DeviceSnapshot { Key = "u", Name = "Mouse", ProviderName = "hid", VendorId = 0x046D, ProductId = 0xB023, Transport = Transport.Usb };
        var ble = usb with { Key = "b", Transport = Transport.BluetoothLE };
        Assert.Equal(2, Registry.Merge([usb, ble]).Count);
    }

    [Fact]
    public void Prefers_meaningful_name_over_windows_generic_name()
    {
        var a = new DeviceSnapshot { Key = "1", Name = "HID-compliant mouse", ProviderName = "pnp", Priority = 10, VendorId = 0x1532, ProductId = 0x007C, Transport = Transport.Usb };
        var b = a with { Key = "2", Name = "Razer DeathAdder V2 Pro", ProviderName = "hid", Priority = 1 };
        var d = Assert.Single(Registry.Merge([a, b]));
        Assert.Equal("Razer DeathAdder V2 Pro", d.Name);
        Assert.Equal(DeviceKind.Mouse, d.Kind);
    }
}

public class KindAndNameTests
{
    [Theory]
    [InlineData("Gaming KB", DeviceKind.Keyboard)]
    [InlineData("USB-HID Keyboard", DeviceKind.Keyboard)]
    [InlineData("Redmi Buds 5", DeviceKind.Headset)]
    [InlineData("TWS-T", DeviceKind.Headset)]
    [InlineData("Kbase Speaker", DeviceKind.Speaker)]   // "kb" solo como palabra completa
    [InlineData("USB Receiver", DeviceKind.Other)]
    public void Kind_from_name(string name, DeviceKind expected) => Assert.Equal(expected, DeviceKindClassifier.FromName(name));

    [Fact]
    public void Name_beats_hid_usage_for_gaming_keyboards() =>
        Assert.Equal(DeviceKind.Keyboard, DeviceKindClassifier.ResolveNameFirst(DeviceKind.Mouse, "Gaming KB"));

    [Fact]
    public void Generic_tws_by_bluetooth_chip_vendor()
    {
        var c = new BrandClassifier(BrandCatalog.LoadEmbedded());
        var m = c.Classify(new DeviceSnapshot { Key = "x", Name = "MINISO-S99", ProviderName = "t", VendorId = 0x05D6, VendorIdSource = VendorIdSource.BluetoothSig });
        Assert.Equal(BrandCategory.Generic, m.Category);
        Assert.Equal("Zhuhai Jieli", m.ChipVendor);
    }

    [Fact]
    public void Redmi_is_known_by_name()
    {
        var c = new BrandClassifier(BrandCatalog.LoadEmbedded());
        Assert.Equal("xiaomi", c.Classify(new DeviceSnapshot { Key = "x", Name = "Redmi Buds 5", ProviderName = "t" }).Brand!.Id);
    }
}

public class ConnectionStateTests
{
    private static readonly DeviceRegistry Registry = new(new BrandClassifier(BrandCatalog.LoadEmbedded()));

    [Fact]
    public void Device_is_disconnected_if_any_source_knows_it()
    {
        var hid = new DeviceSnapshot { Key = "Usb:046D:C539", Name = "USB Receiver", ProviderName = "HID", VendorId = 0x046D, ProductId = 0xC539, Transport = Transport.Usb };
        var receiver = hid with { Key = "Usb:046D:C539:sin-dispositivo", ProviderName = "Logitech HID++", Priority = 30, IsConnected = false };
        Assert.False(Assert.Single(Registry.Merge([hid, receiver])).IsConnected);
    }

    [Fact]
    public void Connected_by_default()
    {
        var s = new DeviceSnapshot { Key = "k", Name = "Algo", ProviderName = "p" };
        Assert.True(Assert.Single(Registry.Merge([s])).IsConnected);
    }
}

public class SpoofedVidTests
{
    private static readonly BrandClassifier Classifier = new(BrandCatalog.LoadEmbedded());

    [Fact]
    public void Name_of_another_brand_beats_copied_logitech_vid()
    {
        // Caso real: el teclado BLE SADES K2 informa PnP ID 046D:B35A (Logitech).
        var m = Classifier.Classify(new DeviceSnapshot { Key = "k", Name = "SADES K2", ProviderName = "t", VendorId = 0x046D, ProductId = 0xB35A, VendorIdSource = VendorIdSource.Usb });
        Assert.Equal("sades", m.Brand!.Id);
        Assert.Contains("copiado", m.Reason);
    }

    [Fact]
    public void Real_logitech_name_and_vid_agree()
    {
        var m = Classifier.Classify(new DeviceSnapshot { Key = "k", Name = "MX Keys", ProviderName = "t", VendorId = 0x046D, VendorIdSource = VendorIdSource.Usb });
        Assert.Equal("logitech", m.Brand!.Id);
    }

    [Fact]
    public void Windows_battery_beats_direct_gatt_read_for_ble()
    {
        var registry = new DeviceRegistry(new BrandClassifier(BrandCatalog.LoadEmbedded()));
        var pnp = new DeviceSnapshot { Key = "p", Name = "SADES K2", ProviderName = "PnP", Priority = 10, BluetoothAddress = "FF19001B45C6", Transport = Transport.BluetoothLE,
            Battery = new BatteryInfo(58, ChargingState.Unknown, "PnP", DateTimeOffset.Now) };
        var gatt = pnp with { Key = "g", ProviderName = "GATT", Priority = 5, VendorId = 0x046D, ProductId = 0xB35A, VendorIdSource = VendorIdSource.Usb,
            Battery = new BatteryInfo(100, ChargingState.Unknown, "GATT", DateTimeOffset.Now) };

        var d = Assert.Single(registry.Merge([pnp, gatt]));
        Assert.Equal(58, d.Battery!.Percent);
        Assert.Equal("sades", d.Brand.Brand!.Id);
    }
}
