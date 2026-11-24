using System.Collections.Concurrent;
using BatteryStats.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// Identifica los dispositivos BLE conectados: tipo (Appearance) y PnP ID (0x2A50 del Device Information
/// Service) para la marca.
///
/// NO aporta batería. La lectura directa del Battery Service (0x2A19) no es fiable: el SADES K2 responde siempre
/// 100 % mientras Windows (propiedad PnP, la de Configuración → Bluetooth) indica 63 % y el teclado muestra 6/10.
/// Windows ya lee la batería de los dispositivos BLE por su cuenta; la fuente de batería es PnpBatteryProvider.
///
/// La identidad no cambia, así que se lee UNA vez por dispositivo y se recuerda: conectarse y leer el GATT en cada
/// escaneo costaba 0,5–0,75 s (docs/04-recursos.md). Los que no tienen PnP ID se reintentan cada 10 minutos.
/// </summary>
public sealed class BleGattProvider : IBatteryProvider
{
    private static readonly Guid DeviceInformationService = new("0000180a-0000-1000-8000-00805f9b34fb");
    private static readonly Guid PnpIdCharacteristic = new("00002a50-0000-1000-8000-00805f9b34fb");
    private static readonly TimeSpan PerDeviceTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryWithoutIdentity = TimeSpan.FromMinutes(10);

    // Clave: Id del endpoint de asociación (incluye adaptador y dirección del dispositivo, estable).
    // Valor: la identidad leída (null = el dispositivo no expone PnP ID) y cuándo se leyó.
    private readonly ConcurrentDictionary<string, (DeviceSnapshot? Identity, DateTimeOffset ReadAt)> _identities = new();

    public string Name => "BLE GATT (identidad)";
    public int Priority => 5;

    public async Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default)
    {
        // Solo los BLE conectados ahora; el selector es de "association endpoints" y requiere ese tipo.
        var selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
        var paired = await DeviceInformation.FindAllAsync(selector, [], DeviceInformationKind.AssociationEndpoint).AsTask(ct);
        var result = new List<DeviceSnapshot>();

        foreach (var di in paired)
        {
            ct.ThrowIfCancellationRequested();
            if (_identities.TryGetValue(di.Id, out var known)
                && (known.Identity is not null || DateTimeOffset.Now - known.ReadAt < RetryWithoutIdentity))
            {
                if (known.Identity is not null) result.Add(known.Identity);
                continue;
            }

            try
            {
                var snap = await ReadDevice(di, ct).WaitAsync(PerDeviceTimeout, ct);
                _identities[di.Id] = (snap, DateTimeOffset.Now);
                if (snap is not null) result.Add(snap);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Un dispositivo que no responde no debe tumbar el escaneo del resto.
            }
        }

        return result;
    }

    private async Task<DeviceSnapshot?> ReadDevice(DeviceInformation di, CancellationToken ct)
    {
        using var dev = await BluetoothLEDevice.FromIdAsync(di.Id).AsTask(ct);
        if (dev is null || dev.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;

        ushort? vid = null, pid = null;
        var source = VendorIdSource.Unknown;
        var dis = await dev.GetGattServicesForUuidAsync(DeviceInformationService, BluetoothCacheMode.Cached).AsTask(ct);
        if (dis.Status == GattCommunicationStatus.Success && dis.Services.Count > 0)
        {
            using var svc = dis.Services[0];
            // PnP ID: [0]=origen (1 SIG, 2 USB), [1..2]=VID LE, [3..4]=PID LE, [5..6]=versión.
            var pnp = await ReadCharacteristic(svc, PnpIdCharacteristic, ct);
            if (pnp is { Length: >= 5 })
            {
                source = pnp[0] switch { 1 => VendorIdSource.BluetoothSig, 2 => VendorIdSource.Usb, _ => VendorIdSource.Unknown };
                vid = (ushort)(pnp[1] | pnp[2] << 8);
                pid = (ushort)(pnp[3] | pnp[4] << 8);
            }
        }

        if (vid is null) return null;

        return new DeviceSnapshot
        {
            Key = di.Id,
            Name = string.IsNullOrWhiteSpace(dev.Name) ? di.Name : dev.Name,
            ProviderName = Name,
            Priority = Priority,
            Kind = DeviceKindClassifier.Resolve(KindFromAppearance(dev.Appearance), dev.Name),
            Transport = Transport.BluetoothLE,
            VendorId = vid,
            VendorIdSource = source,
            ProductId = pid,
            BluetoothAddress = dev.BluetoothAddress.ToString("X12"),
        };
    }

    private static async Task<byte[]?> ReadCharacteristic(GattDeviceService svc, Guid uuid, CancellationToken ct)
    {
        var chars = await svc.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask(ct);
        if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) return null;

        var read = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
        if (read.Status != GattCommunicationStatus.Success) return null;

        var bytes = new byte[read.Value.Length];
        using var reader = DataReader.FromBuffer(read.Value);
        reader.ReadBytes(bytes);
        return bytes;
    }

    // Valores de Appearance de Bluetooth SIG (categoría HID 0x03C0).
    private static DeviceKind KindFromAppearance(BluetoothLEAppearance? a) => a?.RawValue switch
    {
        0x03C1 => DeviceKind.Keyboard,
        0x03C2 => DeviceKind.Mouse,
        0x03C3 or 0x03C4 => DeviceKind.Gamepad,
        _ => DeviceKind.Other,
    };
}
