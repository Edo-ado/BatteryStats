using BatteryStats.Core;
using HidSharp;

namespace BatteryStats.Providers.Windows.SinoWealth;

/// <summary>
/// Teclados SADES con receptor 2.4G Sino Wealth. Por USB el receptor solo dice "Gaming KB" / "SINOWEALTH";
/// este proveedor le da su nombre y marca reales.
///
/// NO publica batería: el teclado no envía su nivel ni su estado de carga al PC por 2.4G. Lo muestra solo en sus
/// propias luces al pulsar la combinación de batería. Las tramas que envía al reconectarse (`13 0A …`) no
/// reflejan la batería (marcaban "4" con el teclado indicando 6) y su indicador de carga queda desfasado al
/// quitar el cable. Investigación completa en docs/01-investigacion-tecnologias.md.
/// </summary>
public sealed class SadesProvider : IBatteryProvider
{
    public const string NoBatteryHint =
        "Este teclado no envía su batería al PC por 2.4G. Pulsa su combinación de batería para verla en el teclado.";

    public string Name => "SADES";
    public int Priority => 25;

    public Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default)
    {
        var result = new List<DeviceSnapshot>();
        foreach (var (pid, model) in SinoWealthModels.Receivers)
            if (DeviceList.Local.GetHidDevices(SinoWealthModels.Vid, pid).Any())
                result.Add(BuildSnapshot(pid, model));
        return Task.FromResult<IReadOnlyList<DeviceSnapshot>>(result);
    }

    /// <summary>Snapshot para un receptor presente (público para pruebas).</summary>
    public DeviceSnapshot BuildSnapshot(ushort pid, string model) => new()
    {
        // Misma clave lógica que la entrada HID (transporte, VID, PID) para fusionarse con "Gaming KB".
        Key = $"Usb:{SinoWealthModels.Vid:X4}:{pid:X4}",
        Name = model,
        ProviderName = Name,
        Priority = Priority,
        Kind = DeviceKind.Keyboard,
        Transport = Transport.Usb,
        VendorId = SinoWealthModels.Vid,
        VendorIdSource = VendorIdSource.Usb,
        ProductId = pid,
        Hint = NoBatteryHint,
    };
}

/// <summary>Receptores conocidos de teclados SADES (chip Sino Wealth).</summary>
public static class SinoWealthModels
{
    public const ushort Vid = 0x258A;

    public static readonly IReadOnlyDictionary<ushort, string> Receivers = new Dictionary<ushort, string>
    {
        [0x0150] = "SADES Skyblade 97",
    };
}
