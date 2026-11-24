namespace BatteryStats.Providers.Windows.Logitech;

/// <summary>Canal de bajo nivel hacia una colección HID++ "long" (reporte 0x11, 20 bytes).</summary>
public interface IHidppTransport : IDisposable
{
    void Write(byte[] report);
    /// <summary>Devuelve el siguiente reporte de entrada, o null si se agotó el tiempo.</summary>
    byte[]? Read(int timeoutMs);
}

/// <summary>
/// Cliente HID++ 2.0 mínimo. Formato de petición (reporte largo):
/// [0x11, índiceDispositivo, índiceFeature, (función &lt;&lt; 4) | softwareId, parámetros(16)].
/// Índice 0xFF = el propio dispositivo (Bluetooth/cable) o el receptor; 1..6 = dispositivos emparejados al receptor.
/// </summary>
public sealed class HidppClient(IHidppTransport transport, int timeoutMs = 300)
{
    public const byte LongReportId = 0x11;
    public const byte ShortReportId = 0x10;
    public const int LongReportLength = 20;

    // Distinto de 0 para no confundir respuestas con notificaciones espontáneas del dispositivo.
    // G HUB / Options+ usan otros IDs, así que sus respuestas también se descartan.
    private const byte SoftwareId = 0x0A;

    /// <summary>Envía una petición y devuelve los 16 bytes de parámetros de la respuesta, o null (error/timeout).</summary>
    public byte[]? Request(byte deviceIndex, byte featureIndex, byte function, params byte[] args)
    {
        var req = new byte[LongReportLength];
        req[0] = LongReportId;
        req[1] = deviceIndex;
        req[2] = featureIndex;
        req[3] = (byte)((function << 4) | SoftwareId);
        Array.Copy(args, 0, req, 4, Math.Min(args.Length, LongReportLength - 4));

        try { transport.Write(req); }
        catch (Exception) { return null; }

        var deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) return null;

            var r = transport.Read((int)remaining);
            if (r is null) return null;
            if (r.Length < 7 || r[1] != deviceIndex) continue;

            // Error HID++ 2.0: [0x11, dev, 0xFF, featIdx, fnSw, código]
            if (r[2] == 0xFF && r[3] == featureIndex && r[4] == req[3]) return null;
            // Error HID++ 1.0: [0x10, dev, 0x8F, subId, dirección, código]
            if (r[0] == ShortReportId && r[2] == 0x8F && r[3] == featureIndex) return null;

            if (r[0] == LongReportId && r[2] == featureIndex && r[3] == req[3])
                return r[4..];
        }
    }
}
