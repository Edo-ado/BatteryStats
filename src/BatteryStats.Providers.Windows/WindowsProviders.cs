using BatteryStats.Core;

namespace BatteryStats.Providers.Windows;

public static class WindowsProviders
{
    /// <summary>Proveedores disponibles hoy. Los de marca (Logitech HID++, Razer, ...) se agregan aquí.</summary>
    public static IReadOnlyList<IBatteryProvider> CreateDefault() =>
    [
        new Logitech.LogitechHidppProvider(),
        new Razer.RazerProvider(),   // experimental: no hace nada si RazerProvider.Enabled es false
        new SinoWealth.SadesProvider(),
        new BleGattProvider(),
        new PnpBatteryProvider(),
        new HidProvider(),
    ];

    public static BatteryScanner CreateScanner()
    {
        var catalog = BrandCatalog.LoadEmbedded();
        return new BatteryScanner(CreateDefault(), new DeviceRegistry(new BrandClassifier(catalog)));
    }
}
