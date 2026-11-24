namespace BatteryStats.Core;

/// <summary>Un dispositivo físico tras fusionar lo que reportan todos los proveedores.</summary>
public sealed record MergedDevice(
    string Id,
    string Name,
    DeviceKind Kind,
    Transport Transport,
    ushort? VendorId,
    VendorIdSource VendorIdSource,
    ushort? ProductId,
    string? Manufacturer,
    BatteryInfo? Battery,
    BrandMatch Brand,
    IReadOnlyList<DeviceSnapshot> Sources)
{
    /// <summary>Conectado salvo que alguna fuente sepa que no lo está.</summary>
    public bool IsConnected => Sources.All(s => s.IsConnected);

    /// <summary>Pista de la fuente más prioritaria que tenga una.</summary>
    public string? Hint => Sources.OrderByDescending(s => s.Priority).Select(s => s.Hint).FirstOrDefault(h => h is not null);
}

/// <summary>
/// Fusiona los snapshots de varios proveedores en dispositivos únicos.
/// Un mismo mouse puede aparecer como HID, como nodo PnP Bluetooth y como dispositivo GATT.
/// Claves de fusión (en orden): dirección BT → (transporte, VID, PID) → nombre normalizado.
/// </summary>
public sealed class DeviceRegistry(BrandClassifier classifier)
{
    public IReadOnlyList<MergedDevice> Merge(IEnumerable<DeviceSnapshot> snapshots)
    {
        var groups = new List<List<DeviceSnapshot>>();

        foreach (var s in snapshots)
        {
            // Un grupo acepta el snapshot si coincide con alguno y no choca con ninguno
            // (p. ej. dos dispositivos detrás del mismo receptor comparten VID/PID pero son distintos).
            var group = groups.FirstOrDefault(g => g.Any(o => SameDevice(o, s)) && !g.Any(o => Conflicts(o, s)));
            if (group is null) groups.Add([s]);
            else group.Add(s);
        }

        return groups.Select(Build)
            .OrderByDescending(d => d.Battery?.Percent is not null)
            .ThenBy(d => d.Kind == DeviceKind.Other)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Un mismo proveedor nunca reporta dos veces el mismo dispositivo con claves distintas.</summary>
    internal static bool Conflicts(DeviceSnapshot a, DeviceSnapshot b) =>
        a.ProviderName == b.ProviderName && a.Key != b.Key;

    internal static bool SameDevice(DeviceSnapshot a, DeviceSnapshot b)
    {
        if (a.ProviderName == b.ProviderName) return a.Key == b.Key;

        if (a.BluetoothAddress is not null && b.BluetoothAddress is not null)
            return a.BluetoothAddress == b.BluetoothAddress;

        if (a.VendorId is not null && a.ProductId is not null &&
            a.VendorId == b.VendorId && a.ProductId == b.ProductId && a.VendorIdSource == b.VendorIdSource)
            return a.Transport == b.Transport || a.Transport == Transport.Unknown || b.Transport == Transport.Unknown;

        // Último recurso: mismo nombre y mismo transporte (evita fusionar el "Mouse" USB con un "Mouse" BT).
        var na = Normalize(a.Name);
        return na.Length > 3 && na == Normalize(b.Name) && a.Transport == b.Transport;
    }

    private MergedDevice Build(List<DeviceSnapshot> g)
    {
        var byPriority = g.OrderByDescending(s => s.Priority).ToList();

        // Preferencia: % real > nivel crudo > cualquier dato (p. ej. solo estado de carga).
        var battery = byPriority.Select(s => s.Battery).FirstOrDefault(b => b?.Percent is not null)
                      ?? byPriority.Select(s => s.Battery).FirstOrDefault(b => b?.RawLevel is not null)
                      ?? byPriority.Select(s => s.Battery).FirstOrDefault(b => b is not null);

        var name = byPriority.Select(s => s.Name).Where(IsMeaningfulName).FirstOrDefault() ?? byPriority[0].Name;

        var withVid = byPriority.FirstOrDefault(s => s.VendorId is not null);
        var kind = byPriority.Select(s => s.Kind).FirstOrDefault(k => k != DeviceKind.Other);
        var merged = new MergedDevice(
            // Id estable entre escaneos (se usa para recordar qué dispositivos están fijados en la bandeja).
            Id: g.Select(s => s.BluetoothAddress).FirstOrDefault(a => a is not null) is { } addr
                ? $"bt:{addr}"
                : $"{byPriority[0].ProviderName}:{byPriority[0].Key}",
            Name: name,
            Kind: DeviceKindClassifier.Resolve(kind, name),
            Transport: byPriority.Select(s => s.Transport).FirstOrDefault(t => t != Transport.Unknown),
            VendorId: withVid?.VendorId,
            VendorIdSource: withVid?.VendorIdSource ?? VendorIdSource.Unknown,
            ProductId: withVid?.ProductId,
            Manufacturer: byPriority.Select(s => s.Manufacturer).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)),
            Battery: battery,
            Brand: BrandMatch.Unknown,
            Sources: g);

        var probe = new DeviceSnapshot
        {
            Key = merged.Id, Name = merged.Name, ProviderName = "registry",
            VendorId = merged.VendorId, VendorIdSource = merged.VendorIdSource,
            ProductId = merged.ProductId, Manufacturer = merged.Manufacturer,
        };
        return merged with { Brand = classifier.Classify(probe) };
    }

    // Descarta nombres genéricos de Windows cuando hay uno mejor ("HID-compliant mouse", "USB Input Device"...).
    private static bool IsMeaningfulName(string? n)
    {
        if (string.IsNullOrWhiteSpace(n)) return false;
        var l = n.ToLowerInvariant();
        return !(l.Contains("hid-compliant") || l.Contains("compatible con hid") || l.Contains("usb input device")
                 || l.Contains("dispositivo de entrada usb") || l.StartsWith("hid "));
    }

    private static string Normalize(string? s) =>
        new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
