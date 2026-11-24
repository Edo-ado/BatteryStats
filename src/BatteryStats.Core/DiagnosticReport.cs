using System.Globalization;
using System.Text;

namespace BatteryStats.Core;

/// <summary>
/// Informe de texto para dar soporte a dispositivos nuevos: qué fuentes se consultaron, qué vio cada una y cómo se
/// fusionó. Solo incluye datos de identificación y batería (nunca lo que se escribe en los teclados).
/// </summary>
public static class DiagnosticReport
{
    public static string Build(ScanResult result, string appVersion, string osVersion, DateTimeOffset now)
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;

        sb.AppendLine("BatteryStats — informe de diagnóstico");
        sb.AppendLine($"Versión: {appVersion}");
        sb.AppendLine($"Sistema: {osVersion}");
        sb.AppendLine($"Fecha:   {now.ToString("yyyy-MM-dd HH:mm:ss zzz", ci)}");
        sb.AppendLine();

        sb.AppendLine("== Fuentes ==");
        foreach (var r in result.Runs)
            sb.AppendLine($"{r.Provider,-30} {r.DeviceCount,3} disp. {r.Elapsed.TotalMilliseconds,7:F0} ms  {(r.Error is null ? "OK" : "ERROR " + r.Error)}");
        sb.AppendLine();

        sb.AppendLine($"== Dispositivos ({result.Devices.Count}) ==");
        foreach (var d in result.Devices)
        {
            sb.AppendLine($"- {d.Name}");
            sb.AppendLine($"    Tipo: {d.Kind}   Conexión: {d.Transport}   Conectado: {(d.IsConnected ? "sí" : "no")}");
            sb.AppendLine($"    VID:PID: {Hex(d.VendorId)}:{Hex(d.ProductId)} ({d.VendorIdSource})");
            sb.AppendLine($"    Marca: {d.Brand.Category} {d.Brand.Brand?.Name} — {d.Brand.Reason}{(d.Brand.ChipVendor is { } c ? $" (chip {c})" : "")}");
            sb.AppendLine($"    Batería: {BatteryText(d.Battery)}");
            if (d.Hint is { } h) sb.AppendLine($"    Pista: {h}");
            sb.AppendLine($"    Id: {d.Id}");
        }
        sb.AppendLine();

        sb.AppendLine($"== Datos crudos por fuente ({result.Raw.Count}) ==");
        foreach (var s in result.Raw.OrderBy(s => s.ProviderName).ThenBy(s => s.Name))
        {
            sb.AppendLine($"[{s.ProviderName}] {s.Name} | {s.Transport} | VID {Hex(s.VendorId)} ({s.VendorIdSource}) PID {Hex(s.ProductId)} " +
                          $"| BT {s.BluetoothAddress ?? "-"} | bat {BatteryText(s.Battery)} | conectado={s.IsConnected} | prio {s.Priority}");
            sb.AppendLine($"    clave: {s.Key}");
        }

        return sb.ToString();
    }

    private static string Hex(ushort? v) => v is { } x ? x.ToString("X4", CultureInfo.InvariantCulture) : "----";

    private static string BatteryText(BatteryInfo? b) => b switch
    {
        null => "n/d",
        { Percent: { } p } => $"{p}% {b.Charging} ({b.Source}, {(b.IsLive ? "en vivo" : "último dato")} {b.Timestamp:HH:mm:ss})",
        { RawLevel: { } n } => $"nivel {n} {b.Charging} ({b.Source})",
        _ => $"{b.Charging} ({b.Source})",
    };
}
