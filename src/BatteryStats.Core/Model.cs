namespace BatteryStats.Core;

public enum DeviceKind { Other, Mouse, Keyboard, Headset, Speaker, Gamepad }

/// <summary>Cómo está conectado el dispositivo al PC.</summary>
public enum Transport { Unknown, Usb, BluetoothLE, BluetoothClassic }

public enum ChargingState { Unknown, Discharging, Charging, Full }

/// <summary>Origen del VID: USB-IF o "Company Identifier" de Bluetooth SIG.</summary>
public enum VendorIdSource { Unknown, Usb, BluetoothSig }

public sealed record BatteryInfo(
    int? Percent,
    ChargingState Charging,
    string Source,
    DateTimeOffset Timestamp)
{
    /// <summary>
    /// Nivel crudo del dispositivo cuando no se conoce su equivalencia en % (escalones propios de un fabricante).
    /// Se muestra como "Nivel N", nunca como porcentaje. Ningún proveedor lo usa todavía.
    /// </summary>
    public int? RawLevel { get; init; }

    /// <summary>
    /// false si el dato no se lee al escanear sino que es el último recibido de un dispositivo que solo informa
    /// por eventos. La interfaz muestra entonces su antigüedad. Ningún proveedor lo usa todavía.
    /// </summary>
    public bool IsLive { get; init; } = true;

    public bool HasAnyLevel => Percent is not null || RawLevel is not null;
}

/// <summary>Lo que un proveedor sabe de un dispositivo en un momento dado.</summary>
public sealed record DeviceSnapshot
{
    /// <summary>Clave estable dentro del proveedor (ruta, instance id, dirección BT...).</summary>
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string ProviderName { get; init; }
    public DeviceKind Kind { get; init; }
    public Transport Transport { get; init; }
    public ushort? VendorId { get; init; }
    public VendorIdSource VendorIdSource { get; init; }
    public ushort? ProductId { get; init; }
    public string? Manufacturer { get; init; }
    /// <summary>Dirección Bluetooth (12 hex, mayúsculas) si se conoce. Sirve para fusionar.</summary>
    public string? BluetoothAddress { get; init; }
    public BatteryInfo? Battery { get; init; }
    /// <summary>
    /// false si la fuente sabe que el dispositivo no está conectado ahora (p. ej. emparejado por Bluetooth
    /// pero apagado; Windows conserva su último % de batería). true si está conectado o no se sabe.
    /// </summary>
    public bool IsConnected { get; init; } = true;
    /// <summary>Indicación para el usuario cuando falta la batería (p. ej. dónde verla en el propio dispositivo).</summary>
    public string? Hint { get; init; }
    /// <summary>Prioridad del proveedor: mayor gana al fusionar la batería.</summary>
    public int Priority { get; init; }
}

public interface IBatteryProvider
{
    string Name { get; }
    /// <summary>Más alto = más específico/confiable (p. ej. HID++ de Logitech &gt; propiedad PnP genérica).</summary>
    int Priority { get; }
    Task<IReadOnlyList<DeviceSnapshot>> ScanAsync(CancellationToken ct = default);
}
