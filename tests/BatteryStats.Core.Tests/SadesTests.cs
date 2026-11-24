using BatteryStats.Core;
using BatteryStats.Providers.Windows.SinoWealth;

namespace BatteryStats.Core.Tests;

public class SadesTests
{
    [Fact]
    public void Receiver_gets_real_name_and_brand_but_no_battery()
    {
        var sades = new SadesProvider().BuildSnapshot(0x0150, "SADES Skyblade 97");
        var hid = new DeviceSnapshot
        {
            Key = "Usb:258A:0150", Name = "Gaming KB", ProviderName = "HID", Priority = 1,
            VendorId = 0x258A, VendorIdSource = VendorIdSource.Usb, ProductId = 0x0150, Transport = Transport.Usb,
        };

        var registry = new DeviceRegistry(new BrandClassifier(BrandCatalog.LoadEmbedded()));
        var d = Assert.Single(registry.Merge([hid, sades]));

        Assert.Equal("SADES Skyblade 97", d.Name);
        Assert.Equal("sades", d.Brand.Brand!.Id);
        Assert.Equal(DeviceKind.Keyboard, d.Kind);
        Assert.Null(d.Battery);                         // el teclado no informa batería por 2.4G
        Assert.Equal(SadesProvider.NoBatteryHint, d.Hint);
    }
}
