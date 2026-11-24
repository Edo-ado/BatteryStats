using BatteryStats.Core;

namespace BatteryStats.Core.Tests;

public class DiagnosticReportTests
{
    [Fact]
    public void Report_contains_sources_devices_and_raw_data()
    {
        var snap = new DeviceSnapshot
        {
            Key = "Usb:046D:C539::01", Name = "G502 LIGHTSPEED", ProviderName = "Logitech HID++", Priority = 30,
            VendorId = 0x046D, VendorIdSource = VendorIdSource.Usb, ProductId = 0xC539, Transport = Transport.Usb,
            Battery = new BatteryInfo(91, ChargingState.Discharging, "Logitech HID++ · voltaje (estimado)", DateTimeOffset.Now),
        };
        var registry = new DeviceRegistry(new BrandClassifier(BrandCatalog.LoadEmbedded()));
        var result = new ScanResult(registry.Merge([snap]), [snap],
            [new ProviderRun("Logitech HID++", 1, TimeSpan.FromMilliseconds(75), null),
             new ProviderRun("PnP", 0, TimeSpan.FromMilliseconds(700), "COMException: fallo")]);

        var text = DiagnosticReport.Build(result, "0.5.0", "Windows 11", DateTimeOffset.Now);

        Assert.Contains("Versión: 0.5.0", text);
        Assert.Contains("ERROR COMException: fallo", text);
        Assert.Contains("G502 LIGHTSPEED", text);
        Assert.Contains("046D:C539", text);
        Assert.Contains("91%", text);
        Assert.Contains("Logitech", text);
        Assert.Contains("clave: Usb:046D:C539::01", text);
    }

    [Fact]
    public void Device_without_ids_or_battery_does_not_break_the_report()
    {
        var snap = new DeviceSnapshot { Key = "x", Name = "Algo", ProviderName = "HID" };
        var registry = new DeviceRegistry(new BrandClassifier(BrandCatalog.LoadEmbedded()));
        var text = DiagnosticReport.Build(new ScanResult(registry.Merge([snap]), [snap], []), "0.5.0", "Windows", DateTimeOffset.Now);
        Assert.Contains("----:----", text);
        Assert.Contains("Batería: n/d", text);
    }
}
