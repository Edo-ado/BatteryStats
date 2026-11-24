using BatteryStats.Core;
using HidSharp;

namespace BatteryStats.Providers.Windows.Logitech;

/// <summary>
/// Batería, estado de carga, nombre y tipo de dispositivos Logitech vía HID++ 2.0.
/// Funciona con receptores Unifying, Bolt y Lightspeed (índices 1..6) y con dispositivos
/// conectados directo por Bluetooth o cable (índice 0xFF).
/// </summary>
public sealed class LogitechHidppProvider : IBatteryProvider
{
    public const ushort LogitechVid = 0x046D;
    private const uint VendorLongUsage = 0xFF00_0002; // colección HID++ "long" (usage page 0xFF00, usage 2)
    private const byte ReceiverType = 7;

    // Recuerda en qué ranuras respondió cada receptor: evita ~2 s de timeouts por escaneo (ver HidppSlotPlanner).
    private readonly HidppSlotPlanner _planner = new();

    public string Name => "Logitech HID++";
    public int Priority => 30;

    public Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<DeviceSnapshot>>(() => Scan(ct), ct);

    private List<DeviceSnapshot> Scan(CancellationToken ct)
    {
        var result = new List<DeviceSnapshot>();
        var seen = new HashSet<string>();

        foreach (var dev in DeviceList.Local.GetHidDevices(LogitechVid))
        {
            ct.ThrowIfCancellationRequested();
            if (!IsHidppLongCollection(dev)) continue;

            var parsed = HardwareIdParser.Parse(dev.DevicePath);
            var transport = parsed.Transport == Transport.Unknown ? Transport.Usb : parsed.Transport;
            var baseKey = $"{transport}:{dev.VendorID:X4}:{dev.ProductID:X4}:{parsed.BluetoothAddress}";
            if (!seen.Add(baseKey)) continue;

            if (!dev.TryOpen(out var stream)) continue;
            using var channel = new HidStreamTransport(stream);
            var client = new HidppClient(channel);

            // Por USB puede ser un receptor (1..6) o un dispositivo por cable (0xFF). Por Bluetooth siempre 0xFF.
            var plan = _planner.GetPlan(baseKey, transport);
            var responded = new List<byte>();
            var found = 0;

            foreach (var idx in plan.Indices)
            {
                ct.ThrowIfCancellationRequested();
                var d = new HidppDevice(client, idx);
                if (d.Ping() is not { Major: >= 2 }) continue; // apagado, ranura vacía o receptor HID++ 1.0

                var type = d.GetRawType();
                if (type == ReceiverType) continue;
                responded.Add(idx);

                var name = d.GetName();
                var battery = d.GetBattery(Name);
                if (name is null && battery is null) continue;

                result.Add(new DeviceSnapshot
                {
                    Key = $"{baseKey}:{idx:X2}",
                    Name = name ?? $"Logitech {dev.ProductID:X4}",
                    ProviderName = Name,
                    Priority = Priority,
                    Kind = DeviceKindClassifier.ResolveNameFirst(HidppDevice.MapType(type), name),
                    Transport = transport,
                    // VID/PID del receptor o del dispositivo: permite fusionarse con la entrada HID "USB Receiver".
                    VendorId = (ushort)dev.VendorID,
                    VendorIdSource = VendorIdSource.Usb,
                    ProductId = (ushort)dev.ProductID,
                    Manufacturer = "Logitech",
                    BluetoothAddress = parsed.BluetoothAddress,
                    Battery = battery,
                });
                found++;
            }

            _planner.Report(baseKey, plan, responded);

            // Receptor enchufado pero sin ningún dispositivo encendido: se marca como no conectado para
            // que la entrada HID "USB Receiver" no aparezca como si fuera un mouse activo.
            if (IsIdleReceiver(found, transport, TryGetProduct(dev)))
            {
                result.Add(new DeviceSnapshot
                {
                    Key = $"{baseKey}:sin-dispositivo",
                    Name = "Receptor Logitech",
                    ProviderName = Name,
                    Priority = Priority,
                    Transport = transport,
                    VendorId = (ushort)dev.VendorID,
                    VendorIdSource = VendorIdSource.Usb,
                    ProductId = (ushort)dev.ProductID,
                    IsConnected = false,
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Solo un RECEPTOR (Unifying, Bolt, Lightspeed: se identifican como "USB Receiver") sin respuesta en ningún
    /// índice se considera "sin dispositivo". Un Logitech por cable o un headset que no hable HID++ 2.0, o un
    /// timeout puntual con G HUB abierto, no deben ocultar el dispositivo: se sigue mostrando sin batería.
    /// </summary>
    public static bool IsIdleReceiver(int devicesFound, Transport transport, string? productName) =>
        devicesFound == 0
        && transport == Transport.Usb
        && productName is not null
        && productName.Contains("Receiver", StringComparison.OrdinalIgnoreCase);

    private static string? TryGetProduct(HidDevice dev)
    {
        try { return dev.GetProductName(); }
        catch { return null; }
    }

    private static bool IsHidppLongCollection(HidDevice dev)
    {
        try
        {
            if (dev.GetMaxOutputReportLength() != HidppClient.LongReportLength) return false;
        }
        catch { return false; }

        var usages = HidProvider.TryGetUsages(dev).ToList();
        return usages.Count == 0 || usages.Contains(VendorLongUsage) || usages.Any(u => u >> 16 == 0xFF00);
    }

    private sealed class HidStreamTransport(HidStream stream) : IHidppTransport
    {
        private readonly byte[] _buffer = new byte[Math.Max(stream.Device.GetMaxInputReportLength(), HidppClient.LongReportLength)];

        public void Write(byte[] report) => stream.Write(report);

        public byte[]? Read(int timeoutMs)
        {
            stream.ReadTimeout = Math.Max(1, timeoutMs);
            try
            {
                var n = stream.Read(_buffer, 0, _buffer.Length);
                return n > 0 ? _buffer[..n] : null;
            }
            catch (TimeoutException) { return null; }
            catch (IOException) { return null; }
        }

        public void Dispose() => stream.Dispose();
    }
}
