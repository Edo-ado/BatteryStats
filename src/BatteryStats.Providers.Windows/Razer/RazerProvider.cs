using System.Collections.Concurrent;
using BatteryStats.Core;
using HidSharp;

namespace BatteryStats.Providers.Windows.Razer;

/// <summary>
/// EXPERIMENTAL — batería de periféricos Razer (VID 1532) según el protocolo de OpenRazer. No se ha verificado con
/// un dispositivo real, por eso viene desactivado (<see cref="Enabled"/>) y se activa desde Ajustes.
/// Solo envía consultas de lectura (nivel de batería y estado de carga).
/// </summary>
public sealed class RazerProvider : IBatteryProvider
{
    public const ushort RazerVid = 0x1532;
    private const int ControlReportLength = RazerProtocol.ReportLength + 1; // + ID de reporte

    /// <summary>Desactivado por defecto: lo activa la opción experimental de Ajustes (o --razer en el diagnóstico).</summary>
    public static volatile bool Enabled;

    // Se recuerda el transaction id que respondió en cada interfaz de control.
    private readonly ConcurrentDictionary<string, byte> _transactionIds = new();

    public string Name => "Razer (experimental)";
    public int Priority => 30;

    public Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default) =>
        Enabled ? Task.Run<IReadOnlyList<DeviceSnapshot>>(() => Scan(ct), ct) : Task.FromResult<IReadOnlyList<DeviceSnapshot>>([]);

    private List<DeviceSnapshot> Scan(CancellationToken ct)
    {
        var result = new List<DeviceSnapshot>();
        var done = new HashSet<string>();

        foreach (var dev in DeviceList.Local.GetHidDevices(RazerVid))
        {
            ct.ThrowIfCancellationRequested();
            if (!IsControlInterface(dev)) continue;

            var parsed = HardwareIdParser.Parse(dev.DevicePath);
            var transport = parsed.Transport == Transport.Unknown ? Transport.Usb : parsed.Transport;
            var key = $"{transport}:{RazerVid:X4}:{dev.ProductID:X4}";
            if (done.Contains(key)) continue;   // un dispositivo puede exponer varias interfaces de control

            if (!dev.TryOpen(out var stream)) continue;
            using var channel = new HidStreamChannel(stream);
            var razer = new RazerDevice(channel,
                _transactionIds.TryGetValue(dev.DevicePath, out var tid) ? tid : null);

            var battery = razer.ReadBattery(Name);
            if (battery is null) continue;      // por cable, dormido o no soportado: lo identifica el proveedor HID
            if (razer.TransactionId is { } used) _transactionIds[dev.DevicePath] = used;
            done.Add(key);

            var name = TryGet(dev.GetProductName) ?? $"Razer {dev.ProductID:X4}";
            result.Add(new DeviceSnapshot
            {
                Key = key,                       // misma clave lógica que el proveedor HID → se fusionan
                Name = name,
                ProviderName = Name,
                Priority = Priority,
                Kind = DeviceKindClassifier.FromName(name),
                Transport = transport,
                VendorId = RazerVid,
                VendorIdSource = VendorIdSource.Usb,
                ProductId = (ushort)dev.ProductID,
                Manufacturer = "Razer",
                BluetoothAddress = parsed.BluetoothAddress,
                Battery = battery,
            });
        }
        return result;
    }

    private static bool IsControlInterface(HidDevice dev)
    {
        try { return dev.GetMaxFeatureReportLength() >= ControlReportLength; }
        catch { return false; }
    }

    private static string? TryGet(Func<string> f)
    {
        try { var s = f(); return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }
        catch { return null; }
    }

    private sealed class HidStreamChannel(HidStream stream) : IRazerChannel
    {
        public void SetFeature(byte[] report) => stream.SetFeature(report);

        public bool GetFeature(byte[] buffer)
        {
            try { stream.GetFeature(buffer); return true; }
            catch (IOException) { return false; }
        }

        public void Dispose() => stream.Dispose();
    }
}
