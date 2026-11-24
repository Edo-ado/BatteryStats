using BatteryStats.Core;
using Windows.Devices.Enumeration;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// Lee la batería que Windows ya guarda en el nodo PnP del dispositivo (la misma que muestra
/// Configuración → Bluetooth). Cubre auriculares/parlantes Bluetooth clásico (indicador HFP) y
/// muchos dispositivos BLE. No informa estado de carga.
/// </summary>
public sealed class PnpBatteryProvider : IBatteryProvider
{
    public const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";   // DEVPKEY_Bluetooth_Battery
    private const string IsPresentKey = "{540B947E-8B40-45BC-A8A2-6A0B894CBDA2} 5"; // DEVPKEY_Device_IsPresent
    private const string HardwareIdsKey = "System.Devices.HardwareIds";
    private const string ClassGuidKey = "System.Devices.ClassGuid";

    // AQS: instance id que empieza por "BTH" (BTHENUM\…, BTHLE\…, BTHLEDEVICE\…).
    private const string BluetoothNodesAqs = "System.Devices.DeviceInstanceId:~<\"BTH\"";

    // GUIDs de clase de dispositivo de Windows.
    private static readonly Guid MouseClass = new("4d36e96f-e325-11ce-bfc1-08002be10318");
    private static readonly Guid KeyboardClass = new("4d36e96b-e325-11ce-bfc1-08002be10318");
    private static readonly Guid MediaClass = new("4d36e96c-e325-11ce-bfc1-08002be10318");
    private static readonly Guid AudioEndpointClass = new("c166523c-fe0c-4a94-a586-f1a80cfbbf3e");

    public string Name => "PnP (batería de Windows)";
    public int Priority => 10;

    public async Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default)
    {
        string[] props = [BatteryKey, IsPresentKey, HardwareIdsKey, ClassGuidKey];

        // Solo nodos Bluetooth (BTHENUM\… clásico, BTHLE\… LE): son los únicos con esta propiedad de batería.
        // Enumerar todos los nodos del sistema costaba ~0,6 s por escaneo (docs/04-recursos.md). Si Windows
        // rechazara el filtro, se vuelve a la enumeración completa para no perder dispositivos.
        DeviceInformationCollection all;
        try
        {
            all = await DeviceInformation.FindAllAsync(BluetoothNodesAqs, props, DeviceInformationKind.Device).AsTask(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            all = await DeviceInformation.FindAllAsync("", props, DeviceInformationKind.Device).AsTask(ct);
        }
        var connected = await BluetoothConnections.GetConnectedAddressesAsync(ct);
        var now = DateTimeOffset.Now;
        var result = new List<DeviceSnapshot>();

        foreach (var di in all)
        {
            if (!di.Properties.TryGetValue(BatteryKey, out var raw) || raw is null) continue;
            if (di.Properties.TryGetValue(IsPresentKey, out var present) && present is bool p && !p) continue;

            var hwIds = di.Properties.TryGetValue(HardwareIdsKey, out var h) && h is string[] arr ? arr : [];
            var parsed = HardwareIdParser.Parse([di.Id, .. hwIds]);
            var classGuid = di.Properties.TryGetValue(ClassGuidKey, out var cg) && cg is Guid g ? g : Guid.Empty;

            result.Add(new DeviceSnapshot
            {
                Key = di.Id,
                Name = CleanName(di.Name),
                ProviderName = Name,
                Priority = Priority,
                Kind = DeviceKindClassifier.Resolve(KindFromClass(classGuid), di.Name),
                Transport = parsed.Transport,
                VendorId = parsed.VendorId,
                VendorIdSource = parsed.Source,
                ProductId = parsed.ProductId,
                BluetoothAddress = parsed.BluetoothAddress,
                // Emparejado pero apagado: Windows sigue guardando su último % de batería.
                IsConnected = connected is null || parsed.BluetoothAddress is null || connected.Contains(parsed.BluetoothAddress),
                // DEVPKEY_Device_Manufacturer es el autor del driver ("Microsoft"), no la marca: se ignora.
                Battery = new BatteryInfo(Math.Clamp(Convert.ToInt32(raw), 0, 100), ChargingState.Unknown, Name, now),
            });
        }

        return result;
    }

    // El nodo con batería de un headset BT clásico es el del perfil manos libres: "Redmi Buds 5 Hands-Free AG".
    private static readonly string[] NameSuffixes = [" Hands-Free AG", " Hands-Free", " Manos libres AG", " Manos libres", " Stereo", " Estéreo"];

    public static string CleanName(string name)
    {
        foreach (var suffix in NameSuffixes)
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return name[..^suffix.Length].Trim();
        return name.Trim();
    }

    private static DeviceKind KindFromClass(Guid g) =>
        g == MouseClass ? DeviceKind.Mouse
        : g == KeyboardClass ? DeviceKind.Keyboard
        : g == MediaClass || g == AudioEndpointClass ? DeviceKind.Headset
        : DeviceKind.Other;
}
