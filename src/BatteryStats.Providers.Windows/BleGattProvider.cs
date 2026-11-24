using BatteryStats.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// Lee el Battery Service estándar (0x180F / 0x2A19) de los dispositivos BLE emparejados y conectados,
/// y el PnP ID (0x2A50) del Device Information Service para identificar la marca.
/// Es respaldo de la propiedad PnP: aporta datos cuando Windows no guarda la batería, y el PnP ID para la marca.
/// </summary>
public sealed class BleGattProvider : IBatteryProvider
{
    private static readonly Guid DeviceInformationService = new("0000180a-0000-1000-8000-00805f9b34fb");
    private static readonly Guid PnpIdCharacteristic = new("00002a50-0000-1000-8000-00805f9b34fb");
    private static readonly TimeSpan PerDeviceTimeout = TimeSpan.FromSeconds(5);

    public string Name => "BLE GATT (Battery Service)";
    // Por debajo de PnP (10): en la práctica el % que guarda Windows es el que ve el usuario en Configuración,
    // y algunos periféricos baratos responden siempre 100 % a la lectura directa (visto con el SADES K2).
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
            try
            {
                var snap = await ReadDevice(di, ct).WaitAsync(PerDeviceTimeout, ct);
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

        int? percent = null;
        var batt = await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached).AsTask(ct);
        if (batt.Status == GattCommunicationStatus.Success && batt.Services.Count > 0)
        {
            using var svc = batt.Services[0];
            var bytes = await ReadCharacteristic(svc, GattCharacteristicUuids.BatteryLevel, ct);
            if (bytes is { Length: > 0 }) percent = Math.Clamp((int)bytes[0], 0, 100);
            foreach (var s in batt.Services.Skip(1)) s.Dispose();
        }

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

        if (percent is null && vid is null) return null;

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
            Battery = percent is null ? null : new BatteryInfo(percent, ChargingState.Unknown, Name, DateTimeOffset.Now),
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
