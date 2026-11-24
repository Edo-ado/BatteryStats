using BatteryStats.Core;

namespace BatteryStats.Providers.Windows.Razer;

/// <summary>Canal de feature reports hacia la interfaz de control de un dispositivo Razer.</summary>
public interface IRazerChannel : IDisposable
{
    /// <summary>Envía un feature report (91 bytes: ID 0x00 + 90 de datos).</summary>
    void SetFeature(byte[] report);
    /// <summary>Lee un feature report (91 bytes). Devuelve false si falla la lectura.</summary>
    bool GetFeature(byte[] buffer);
}

/// <summary>
/// Protocolo de los periféricos Razer tal como lo documenta OpenRazer (no verificado con hardware propio).
/// Reporte de 90 bytes (más el ID de reporte 0x00 en Windows):
///
///   [0] estado  [1] transaction id  [2..3] paquetes restantes  [4] tipo de protocolo (0)
///   [5] tamaño de datos  [6] clase de comando  [7] id de comando  [8..87] argumentos  [88] CRC  [89] reservado
///
/// CRC = XOR de los bytes 2..87. Estados de respuesta: 0x01 ocupado, 0x02 correcto, 0x03 fallo,
/// 0x04 tiempo agotado, 0x05 no soportado.
///
/// SOLO se usan consultas de lectura de la clase 0x07: 0x80 = nivel de batería (0–255), 0x84 = cargando (0/1).
/// </summary>
public static class RazerProtocol
{
    public const int ReportLength = 90;
    public const byte CommandClassMisc = 0x07;
    public const byte GetBatteryLevel = 0x80;
    public const byte GetChargingStatus = 0x84;

    public const byte StatusBusy = 0x01;
    public const byte StatusOk = 0x02;

    /// <summary>
    /// Cada familia de modelos usa un transaction id distinto (0x1F, 0x3F o 0xFF). Se prueban en este orden y
    /// se recuerda el que respondió.
    /// </summary>
    public static readonly byte[] TransactionIds = [0x1F, 0x3F, 0xFF];

    /// <summary>Construye una consulta (90 bytes, sin el ID de reporte).</summary>
    public static byte[] BuildQuery(byte transactionId, byte commandClass, byte commandId, byte dataSize = 0x02)
    {
        var r = new byte[ReportLength];
        r[0] = 0x00;            // estado: nuevo
        r[1] = transactionId;
        r[5] = dataSize;
        r[6] = commandClass;
        r[7] = commandId;
        r[88] = Crc(r);
        return r;
    }

    public static byte Crc(ReadOnlySpan<byte> report)
    {
        byte crc = 0;
        for (var i = 2; i < 88; i++) crc ^= report[i];
        return crc;
    }

    /// <summary>Valida una respuesta a <paramref name="query"/>: mismo comando, CRC correcto. Devuelve el estado.</summary>
    public static bool TryParse(ReadOnlySpan<byte> response, ReadOnlySpan<byte> query, out byte status, out byte arg1)
    {
        status = 0;
        arg1 = 0;
        if (response.Length < ReportLength) return false;
        if (response[6] != query[6] || response[7] != query[7]) return false; // respuesta a otro comando
        if (response[88] != Crc(response)) return false;
        status = response[0];
        arg1 = response[9];  // argumentos[1]
        return true;
    }

    /// <summary>Nivel 0–255 → porcentaje redondeado.</summary>
    public static int LevelToPercent(byte level) => (int)Math.Round(level * 100.0 / 255.0);
}

/// <summary>Sesión con un dispositivo: envía consultas con reintentos y recuerda su transaction id.</summary>
public sealed class RazerDevice(IRazerChannel channel, byte? knownTransactionId = null, Action<int>? sleep = null)
{
    private const int Attempts = 5;
    private const int WaitMs = 25;

    private readonly Action<int> _sleep = sleep ?? Thread.Sleep;

    public byte? TransactionId { get; private set; } = knownTransactionId;

    /// <summary>Envía una consulta y devuelve argumentos[1] si el dispositivo respondió correctamente.</summary>
    public byte? Query(byte commandClass, byte commandId)
    {
        IEnumerable<byte> ids = TransactionId is { } known ? [known] : RazerProtocol.TransactionIds;
        foreach (var tid in ids)
        {
            var query = RazerProtocol.BuildQuery(tid, commandClass, commandId);
            if (Exchange(query) is { } value)
            {
                TransactionId = tid;
                return value;
            }
        }
        return null;
    }

    public BatteryInfo? ReadBattery(string source)
    {
        if (Query(RazerProtocol.CommandClassMisc, RazerProtocol.GetBatteryLevel) is not { } level) return null;
        var charging = Query(RazerProtocol.CommandClassMisc, RazerProtocol.GetChargingStatus) switch
        {
            1 => ChargingState.Charging,
            0 => ChargingState.Discharging,
            _ => ChargingState.Unknown,
        };
        return new BatteryInfo(RazerProtocol.LevelToPercent(level), charging, source, DateTimeOffset.Now);
    }

    private byte? Exchange(byte[] query)
    {
        var report = new byte[RazerProtocol.ReportLength + 1]; // [0] = ID de reporte 0x00
        query.CopyTo(report, 1);
        try { channel.SetFeature(report); }
        catch (Exception) { return null; }

        var buffer = new byte[RazerProtocol.ReportLength + 1];
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            _sleep(WaitMs);
            Array.Clear(buffer);
            bool ok;
            try { ok = channel.GetFeature(buffer); }
            catch (Exception) { return null; }
            if (!ok) return null;

            if (!RazerProtocol.TryParse(buffer.AsSpan(1), query, out var status, out var arg1)) return null;
            if (status == RazerProtocol.StatusBusy) continue;          // sigue procesando: reintentar
            return status == RazerProtocol.StatusOk ? arg1 : null;     // fallo, no soportado, dormido…
        }
        return null;
    }
}
