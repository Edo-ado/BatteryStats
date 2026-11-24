using BatteryStats.Core;

namespace BatteryStats.Providers.Windows.Logitech;

/// <summary>Un dispositivo HID++ 2.0 concreto (detrás de un receptor o conectado directo).</summary>
public sealed class HidppDevice(HidppClient client, byte index)
{
    public const ushort FeatureRoot = 0x0000;
    public const ushort FeatureDeviceNameType = 0x0005;
    public const ushort FeatureBatteryStatus = 0x1000;
    public const ushort FeatureBatteryVoltage = 0x1001;
    public const ushort FeatureUnifiedBattery = 0x1004;

    private const byte PingData = 0x5A;
    private readonly Dictionary<ushort, byte?> _featureIndex = new();

    public byte Index => index;

    /// <summary>Versión de protocolo (Root.ping). null = no responde (apagado, ranura vacía o HID++ 1.0).</summary>
    public (byte Major, byte Minor)? Ping()
    {
        var r = client.Request(index, 0x00, 0x1, 0, 0, PingData);
        if (r is null || r[2] != PingData) return null;
        return (r[0], r[1]);
    }

    /// <summary>Root.getFeature: traduce un ID de feature a su índice en este dispositivo.</summary>
    public byte? GetFeatureIndex(ushort featureId)
    {
        if (_featureIndex.TryGetValue(featureId, out var cached)) return cached;
        var r = client.Request(index, 0x00, 0x0, (byte)(featureId >> 8), (byte)featureId);
        byte? idx = r is null || r[0] == 0 ? null : r[0];
        _featureIndex[featureId] = idx;
        return idx;
    }

    public string? GetName()
    {
        if (GetFeatureIndex(FeatureDeviceNameType) is not { } f) return null;
        var count = client.Request(index, f, 0x0);
        if (count is null || count[0] == 0) return null;

        var name = new List<byte>();
        while (name.Count < count[0])
        {
            var chunk = client.Request(index, f, 0x1, (byte)name.Count);
            if (chunk is null) break;
            var take = chunk.TakeWhile(b => b != 0).Take(count[0] - name.Count).ToList();
            if (take.Count == 0) break;
            name.AddRange(take);
        }
        return name.Count == 0 ? null : System.Text.Encoding.UTF8.GetString(name.ToArray()).Trim();
    }

    /// <summary>DeviceNameType.getType (0 teclado, 2 numpad, 3 mouse, 4 touchpad, 5 trackball, 7 receptor).</summary>
    public byte? GetRawType()
    {
        if (GetFeatureIndex(FeatureDeviceNameType) is not { } f) return null;
        return client.Request(index, f, 0x2)?[0];
    }

    public static DeviceKind MapType(byte? type) => type switch
    {
        0 or 2 => DeviceKind.Keyboard,
        3 or 4 or 5 => DeviceKind.Mouse,
        _ => DeviceKind.Other,
    };

    /// <summary>Prueba las features de batería de la más moderna a la más antigua.</summary>
    public BatteryInfo? GetBattery(string source)
    {
        var now = DateTimeOffset.Now;

        if (GetFeatureIndex(FeatureUnifiedBattery) is { } fu)
        {
            var caps = client.Request(index, fu, 0x0);
            var st = client.Request(index, fu, 0x1);
            if (st is not null) return ParseUnifiedBattery(caps, st, $"{source} · Unified Battery", now);
        }

        if (GetFeatureIndex(FeatureBatteryVoltage) is { } fv)
        {
            var r = client.Request(index, fv, 0x0);
            if (r is not null) return ParseBatteryVoltage(r, $"{source} · voltaje (estimado)", now);
        }

        if (GetFeatureIndex(FeatureBatteryStatus) is { } fs)
        {
            var r = client.Request(index, fs, 0x0);
            if (r is not null) return ParseBatteryStatus(r, $"{source} · Battery Status", now);
        }

        return null;
    }

    // ---- Decodificadores puros (probados en tests) ----

    /// <summary>0x1004 get_status: [soc %, nivel (bit0 crítico, 1 bajo, 2 bueno, 3 lleno), carga, energía externa].</summary>
    public static BatteryInfo ParseUnifiedBattery(byte[]? caps, byte[] st, string source, DateTimeOffset now)
    {
        var supportsPercent = caps is null ? st[0] > 0 : (caps[1] & 0x02) != 0;
        int? percent = supportsPercent ? Math.Clamp((int)st[0], 0, 100) : LevelToPercent(st[1]);
        var charging = st[2] switch
        {
            0 => ChargingState.Discharging,
            1 or 2 => ChargingState.Charging,
            3 => ChargingState.Full,
            _ => ChargingState.Unknown,
        };
        return new BatteryInfo(percent, charging, source, now);
    }

    private static int? LevelToPercent(byte level) =>
        (level & 0x08) != 0 ? 100 : (level & 0x04) != 0 ? 50 : (level & 0x02) != 0 ? 20 : (level & 0x01) != 0 ? 5 : null;

    /// <summary>0x1001 GetBatteryVoltage: [voltaje mV (BE, 2 bytes), flags]. bit7 = cargando; (flags &amp; 3) == 1 = carga completa.</summary>
    public static BatteryInfo ParseBatteryVoltage(byte[] r, string source, DateTimeOffset now)
    {
        var mv = r[0] << 8 | r[1];
        var flags = r[2];
        var charging = (flags & 0x80) == 0 ? ChargingState.Discharging
            : (flags & 0x03) == 1 ? ChargingState.Full
            : ChargingState.Charging;
        return new BatteryInfo(VoltageToPercent(mv), charging, source, now);
    }

    // Curva aproximada de una celda Li-Po (misma aproximación que usa Solaar). El % por voltaje es una estimación.
    private static readonly (int Mv, int Pct)[] Curve =
    [
        (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50),
        (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3579, 2), (3500, 0),
    ];

    public static int VoltageToPercent(int mv)
    {
        if (mv >= Curve[0].Mv) return 100;
        for (var i = 1; i < Curve.Length; i++)
        {
            if (mv >= Curve[i].Mv)
            {
                var (hiMv, hiPct) = Curve[i - 1];
                var (loMv, loPct) = Curve[i];
                return loPct + (int)Math.Round((double)(mv - loMv) * (hiPct - loPct) / (hiMv - loMv));
            }
        }
        return 0;
    }

    /// <summary>0x1000 GetBatteryLevelStatus: [nivel %, siguiente nivel, estado].</summary>
    public static BatteryInfo ParseBatteryStatus(byte[] r, string source, DateTimeOffset now)
    {
        var charging = r[2] switch
        {
            0 => ChargingState.Discharging,
            1 or 2 or 4 => ChargingState.Charging,
            3 => ChargingState.Full,
            _ => ChargingState.Unknown,
        };
        int? percent = r[0] > 0 ? Math.Clamp((int)r[0], 0, 100) : charging == ChargingState.Full ? 100 : null;
        return new BatteryInfo(percent, charging, source, now);
    }
}
