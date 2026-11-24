using BatteryStats.Core;
using HidSharp;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// Enumera dispositivos HID (USB por cable, receptores 2.4 GHz y HID Bluetooth) para identificarlos:
/// VID/PID, fabricante, producto y tipo (por Usage Page/Usage). No lee batería: eso lo hacen los
/// proveedores específicos de cada marca (Logitech HID++, Razer, ...), que tendrán más prioridad.
/// </summary>
public sealed class HidProvider : IBatteryProvider
{
    private const uint GenericDesktopMouse = 0x0001_0002;
    private const uint GenericDesktopKeyboard = 0x0001_0006;
    private const uint GenericDesktopGamepad = 0x0001_0005;
    private const uint GenericDesktopJoystick = 0x0001_0004;
    private const uint ConsumerControl = 0x000C_0001;
    private const ushort TelephonyPage = 0x000B;

    public string Name => "HID";
    public int Priority => 1;

    /// <summary>ContainerId que Windows asigna al propio PC: todo lo que cuelga de él es hardware interno.</summary>
    private static readonly Guid ThisComputerContainer = new("00000000-0000-0000-ffff-ffffffffffff");
    private const string ContainerIdKey = "System.Devices.ContainerId";

    public async Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default)
    {
        var groups = new Dictionary<string, Acc>();

        foreach (var dev in DeviceList.Local.GetHidDevices())
        {
            ct.ThrowIfCancellationRequested();
            if (IsInternal(dev)) continue;
            var parsed = HardwareIdParser.Parse(dev.DevicePath);
            var transport = parsed.Transport == Transport.Unknown ? Transport.Usb : parsed.Transport;
            var vid = (ushort)dev.VendorID;
            var pid = (ushort)dev.ProductID;

            // Un dispositivo físico expone varias interfaces/colecciones HID: se agrupan por VID/PID/transporte.
            var key = $"{transport}:{vid:X4}:{pid:X4}";
            if (!groups.TryGetValue(key, out var acc))
                groups[key] = acc = new Acc(key, vid, pid, transport, parsed.BluetoothAddress);

            acc.Path ??= dev.DevicePath;
            acc.Product ??= TryGet(dev.GetProductName);
            acc.Manufacturer ??= TryGet(dev.GetManufacturer);
            foreach (var usage in TryGetUsages(dev)) acc.Usages.Add(usage);
        }

        var external = new List<Acc>();
        foreach (var a in groups.Values)
            if (!await ShouldExcludeAsync(a.Path, ct)) external.Add(a);

        return external.Select(a => new DeviceSnapshot
        {
            Key = a.Key,
            Name = a.Product ?? $"HID {a.Vid:X4}:{a.Pid:X4}",
            ProviderName = Name,
            Priority = Priority,
            Kind = DeviceKindClassifier.ResolveNameFirst(KindFromUsages(a.Usages), a.Product),
            Transport = a.Transport,
            VendorId = a.Vid,
            VendorIdSource = VendorIdSource.Usb,
            ProductId = a.Pid,
            Manufacturer = a.Manufacturer,
            BluetoothAddress = a.Address,
        }).ToList();
    }

    // Buses físicos de los que puede colgar un periférico HID.
    private static readonly string[] PhysicalBuses = ["USB\\", "BTHENUM\\", "BTHLEDEVICE\\", "BTHLE\\"];
    private const string InstanceIdKey = "System.Devices.DeviceInstanceId";
    private const string ParentKey = "System.Devices.Parent";

    /// <summary>
    /// Excluye lo que no es un periférico:
    /// - hardware interno del PC (ContainerId del propio equipo), p. ej. el teclado del portátil GIGABYTE 0414:8105;
    /// - dispositivos virtuales cuyo padre no es un bus USB/Bluetooth, p. ej. "Logitech G HUB Virtual Keyboard"
    ///   (046D:C232, padre LGHUBDevice\… bajo ROOT\SYSTEM) o los touchpads I2C (padre ACPI\…).
    /// Ante cualquier duda (consulta fallida) se muestra.
    /// </summary>
    private static async Task<bool> ShouldExcludeAsync(string? path, CancellationToken ct)
    {
        if (path is null) return false;
        try
        {
            var iface = await global::Windows.Devices.Enumeration.DeviceInformation
                .CreateFromIdAsync(path, [ContainerIdKey, InstanceIdKey], global::Windows.Devices.Enumeration.DeviceInformationKind.DeviceInterface)
                .AsTask(ct);

            if (iface.Properties.TryGetValue(ContainerIdKey, out var c) && c is Guid g && g == ThisComputerContainer)
                return true;

            if (iface.Properties.TryGetValue(InstanceIdKey, out var i) && i is string instanceId)
            {
                var node = await global::Windows.Devices.Enumeration.DeviceInformation
                    .CreateFromIdAsync(instanceId, [ParentKey], global::Windows.Devices.Enumeration.DeviceInformationKind.Device)
                    .AsTask(ct);
                if (node.Properties.TryGetValue(ParentKey, out var p) && p is string parent && parent.Length > 0)
                    return !PhysicalBuses.Any(b => parent.StartsWith(b, StringComparison.OrdinalIgnoreCase));
            }
            return false;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Usages de nivel superior (página &lt;&lt; 16 | usage), útiles también para diagnóstico.</summary>
    public static IEnumerable<uint> TryGetUsages(HidDevice dev)
    {
        try
        {
            return dev.GetReportDescriptor().DeviceItems.SelectMany(i => i.Usages.GetAllValues()).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static DeviceKind KindFromUsages(HashSet<uint> u)
    {
        if (u.Contains(GenericDesktopMouse)) return DeviceKind.Mouse;
        if (u.Contains(GenericDesktopKeyboard)) return DeviceKind.Keyboard;
        if (u.Contains(GenericDesktopGamepad) || u.Contains(GenericDesktopJoystick)) return DeviceKind.Gamepad;
        if (u.Any(x => x >> 16 == TelephonyPage)) return DeviceKind.Headset;
        if (u.Contains(ConsumerControl)) return DeviceKind.Other; // teclados multimedia y headsets: no concluyente
        return DeviceKind.Other;
    }

    /// <summary>Touchpads y teclados internos de portátil (I2C/ACPI): no son periféricos.</summary>
    private static bool IsInternal(HidDevice dev)
    {
        var path = dev.DevicePath.ToUpperInvariant();
        if (path.Contains("I2C") || path.Contains("ACPI") || path.Contains("CONVERTEDDEVICE")) return true;
        var product = TryGet(dev.GetProductName);
        return product is not null && product.Contains("I2C", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryGet(Func<string> f)
    {
        try { var s = f(); return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }
        catch { return null; }
    }

    private sealed class Acc(string key, ushort vid, ushort pid, Transport transport, string? address)
    {
        public string Key { get; } = key;
        public ushort Vid { get; } = vid;
        public ushort Pid { get; } = pid;
        public Transport Transport { get; } = transport;
        public string? Address { get; } = address;
        public string? Path { get; set; }
        public string? Product { get; set; }
        public string? Manufacturer { get; set; }
        public HashSet<uint> Usages { get; } = [];
    }
}
