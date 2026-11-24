using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BatteryStats.Core;

public sealed record HistorySample(DateTimeOffset At, int Percent, bool Charging);

/// <summary>
/// Historial de batería en disco: un CSV por dispositivo ("segundos unix,porcentaje,cargando") en una carpeta
/// local. Solo se guarda el % y si carga; ningún otro dato. Se descartan las muestras de más de
/// <see cref="Retention"/>.
/// </summary>
public sealed class BatteryHistoryStore(string directory)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public string Directory => directory;

    public void Append(string deviceId, HistorySample s)
    {
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            using var stream = new FileStream(PathFor(deviceId), FileMode.Append, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream);
            writer.Write(Format(s) + "\n");
        }
        catch (IOException) { /* el historial nunca debe tumbar la app */ }
        catch (UnauthorizedAccessException) { }
    }

    public IReadOnlyList<HistorySample> Load(string deviceId, DateTimeOffset since)
    {
        var path = PathFor(deviceId);
        if (!File.Exists(path)) return [];
        var list = new List<HistorySample>();
        try
        {
            // FileShare.ReadWrite: se puede leer mientras el escaneo agrega una muestra (ninguno de los dos falla).
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
                if (TryParse(line, out var s) && s.At >= since) list.Add(s);
        }
        catch (IOException) { }
        return list;
    }

    public HistorySample? Last(string deviceId)
    {
        var all = Load(deviceId, DateTimeOffset.MinValue);
        return all.Count > 0 ? all[^1] : null;
    }

    /// <summary>Reescribe cada archivo sin las muestras más antiguas que la retención; borra los que quedan vacíos.</summary>
    public void Prune(DateTimeOffset now)
    {
        if (!System.IO.Directory.Exists(directory)) return;
        var cutoff = now - Retention;
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "*.csv"))
        {
            try
            {
                var keep = File.ReadLines(file).Where(l => TryParse(l, out var s) && s.At >= cutoff).ToList();
                if (keep.Count == 0) File.Delete(file);
                else File.WriteAllLines(file, keep);
            }
            catch (IOException) { }
        }
    }

    /// <summary>Nombre de archivo estable y válido a partir del Id (que puede tener ':' u otros caracteres).</summary>
    public string PathFor(string deviceId)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(deviceId)))[..16].ToLowerInvariant();
        return Path.Combine(directory, hash + ".csv");
    }

    private static string Format(HistorySample s) =>
        string.Create(CultureInfo.InvariantCulture, $"{s.At.ToUnixTimeSeconds()},{s.Percent},{(s.Charging ? 1 : 0)}");

    private static bool TryParse(string line, out HistorySample sample)
    {
        sample = null!;
        var p = line.Split(',');
        if (p.Length != 3
            || !long.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix)
            || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pct)
            || pct is < 0 or > 100)
            return false;
        sample = new HistorySample(DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime(), pct, p[2] == "1");
        return true;
    }
}

/// <summary>
/// Decide qué guardar tras cada escaneo: solo % reales y en vivo de dispositivos conectados, y solo cuando cambia el
/// % o el estado de carga, o cada <see cref="Heartbeat"/> para que el gráfico muestre que el valor se mantuvo.
/// Así, con escaneos cada 30 s, se guardan unas pocas líneas por hora.
/// </summary>
public sealed class BatteryHistoryRecorder(BatteryHistoryStore store, TimeProvider? clock = null)
{
    public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, HistorySample?> _last = new();

    /// <summary>Devuelve los Ids de los dispositivos para los que se guardó una muestra.</summary>
    public IReadOnlyList<string> Observe(IEnumerable<MergedDevice> devices)
    {
        var now = _clock.GetLocalNow();
        var written = new List<string>();

        foreach (var d in devices)
        {
            if (!d.IsConnected || d.Battery is not { Percent: { } p, IsLive: true } b) continue;
            var charging = b.Charging is ChargingState.Charging;

            if (!_last.TryGetValue(d.Id, out var last))
                _last[d.Id] = last = store.Last(d.Id);   // primera vez en esta sesión: lo último guardado

            var changed = last is null || last.Percent != p || last.Charging != charging;
            if (!changed && now - last!.At < Heartbeat) continue;

            var sample = new HistorySample(now, p, charging);
            store.Append(d.Id, sample);
            _last[d.Id] = sample;
            written.Add(d.Id);
        }
        return written;
    }
}
