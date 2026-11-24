using HidSharp;
using HidSharp.Reports;
using Windows.Devices.Enumeration;

/// <summary>
/// Inspección de bajo nivel de un dispositivo HID para investigar protocolos de batería.
/// SOLO LECTURA: lista colecciones y reportes, lee feature reports (GET_FEATURE) y escucha reportes de
/// entrada. Nunca envía SET_REPORT ni escribe al dispositivo.
///   --hid-dump 258A            colecciones y reportes de todos los dispositivos con ese VID
///   --hid-dump 258A:0150 --listen 15 --feature
/// </summary>
internal static class HidDump
{
    private const string ContainerIdKey = "System.Devices.ContainerId";

    public static async Task RunAsync(string filter, int listenSeconds, bool readFeatures)
    {
        var parts = filter.Split(':');
        var vid = Convert.ToInt32(parts[0], 16);
        int? pid = parts.Length > 1 ? Convert.ToInt32(parts[1], 16) : null;

        var devices = DeviceList.Local.GetHidDevices(vid, pid).ToList();
        Console.WriteLine($"{devices.Count} colecciones HID para {filter}\n");

        foreach (var dev in devices)
        {
            Console.WriteLine(new string('-', 100));
            Console.WriteLine(dev.DevicePath);
            Console.WriteLine($"  Producto: {Try(dev.GetProductName)} | Fabricante: {Try(dev.GetManufacturer)} | Serie: {Try(dev.GetSerialNumber)}");
            Console.WriteLine($"  Long. máx: entrada {dev.GetMaxInputReportLength()}  salida {dev.GetMaxOutputReportLength()}  feature {dev.GetMaxFeatureReportLength()}");
            Console.WriteLine($"  ContainerId: {await ContainerIdAsync(dev.DevicePath)}");

            try
            {
                var desc = dev.GetReportDescriptor();
                foreach (var item in desc.DeviceItems)
                {
                    var usages = string.Join(", ", item.Usages.GetAllValues().Select(u => $"{u >> 16:X4}:{u & 0xFFFF:X4}"));
                    Console.WriteLine($"  Colección usages: {usages}");
                    foreach (var r in item.Reports)
                        Console.WriteLine($"    Reporte {r.ReportType,-7} ID 0x{r.ReportID:X2}  long {r.Length,3}  " +
                                          $"usages [{string.Join(", ", r.DataItems.SelectMany(d => d.Usages.GetAllValues()).Distinct().Take(8).Select(u => $"{u >> 16:X4}:{u & 0xFFFF:X4}"))}]");
                }

                if (readFeatures) ReadFeatures(dev, desc);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  (descriptor no disponible: {ex.GetType().Name})");
            }
        }

        if (listenSeconds > 0) Listen(vid, pid, listenSeconds);
    }

    private static void ReadFeatures(HidDevice dev, ReportDescriptor desc)
    {
        var featureIds = desc.FeatureReports.Select(r => r.ReportID).Distinct().ToList();
        if (featureIds.Count == 0) return;
        if (!dev.TryOpen(out var stream)) { Console.WriteLine("  (no se pudo abrir para GET_FEATURE)"); return; }
        using (stream)
        {
            foreach (var id in featureIds)
            {
                var buf = new byte[dev.GetMaxFeatureReportLength()];
                buf[0] = id;
                try
                {
                    stream.GetFeature(buf);
                    Console.WriteLine($"    GET_FEATURE 0x{id:X2}: {Hex(buf)}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"    GET_FEATURE 0x{id:X2}: error {ex.GetType().Name}");
                }
            }
        }
    }

    /// <summary>
    /// Escucha reportes de entrada de las colecciones de fabricante (no teclado/mouse: no captura teclas).
    /// Re-enumera cada 2 s por VID para registrar cuando el dispositivo aparece o desaparece (p. ej. si al
    /// enchufar el cable de carga el teclado cambia de modo y se presenta con otro PID).
    /// </summary>
    private static void Listen(int vid, int? pid, int seconds)
    {
        var until = DateTime.Now.AddSeconds(seconds);
        var start = DateTime.Now;
        var listening = new Dictionary<string, Thread>();
        var lastPids = new HashSet<string>();
        Console.WriteLine($"\nEscuchando {seconds} s todo lo que tenga VID {vid:X4} (las colecciones de teclado/mouse se omiten)…");

        var nextTick = 10;
        while (DateTime.Now < until)
        {
            var current = DeviceList.Local.GetHidDevices(vid).ToList();

            var pids = current.Select(d => $"{d.ProductID:X4}").ToHashSet();
            foreach (var added in pids.Except(lastPids))
                Console.WriteLine($"  [{Stamp(start)}] + aparece {vid:X4}:{added} ({current.First(d => $"{d.ProductID:X4}" == added).GetProductName()})");
            foreach (var removed in lastPids.Except(pids))
                Console.WriteLine($"  [{Stamp(start)}] - desaparece {vid:X4}:{removed}");
            lastPids = pids;

            foreach (var dev in current.Where(IsVendorCollection))
            {
                if (listening.TryGetValue(dev.DevicePath, out var t) && t.IsAlive) continue;
                var thread = new Thread(() => ListenOne(dev, until, start)) { IsBackground = true };
                listening[dev.DevicePath] = thread;
                thread.Start();
            }

            Thread.Sleep(2000);
            var elapsed = (int)(DateTime.Now - start).TotalSeconds;
            if (elapsed >= nextTick && DateTime.Now < until)
            {
                Console.WriteLine($"  ··· {elapsed} s");
                nextTick += 10;
            }
        }

        foreach (var t in listening.Values) t.Join(1000);
        Console.WriteLine("Fin de la escucha.");
    }

    private static void ListenOne(HidDevice dev, DateTime until, DateTime start)
    {
        if (!dev.TryOpen(out var s)) return;
        using (s)
        {
            var buf = new byte[Math.Max(1, dev.GetMaxInputReportLength())];
            while (DateTime.Now < until)
            {
                s.ReadTimeout = 500;
                try
                {
                    var n = s.Read(buf, 0, buf.Length);
                    if (n > 0) Console.WriteLine($"  [{Stamp(start)}] {dev.ProductID:X4} {Short(dev.DevicePath)}: {Hex(buf.AsSpan(0, n).ToArray())}");
                }
                catch (TimeoutException) { }
                catch (IOException) { return; } // desconectado
            }
        }
    }

    private static string Stamp(DateTime start) => $"{(DateTime.Now - start).TotalSeconds,5:F1} s";

    private static bool IsVendorCollection(HidDevice dev)
    {
        try
        {
            var usages = dev.GetReportDescriptor().DeviceItems.SelectMany(i => i.Usages.GetAllValues()).ToList();
            return usages.Count > 0 && usages.All(u => u >> 16 >= 0xFF00);
        }
        catch { return false; }
    }

    private static async Task<string> ContainerIdAsync(string path)
    {
        try
        {
            var di = await DeviceInformation.CreateFromIdAsync(path, [ContainerIdKey], DeviceInformationKind.DeviceInterface);
            return di.Properties.TryGetValue(ContainerIdKey, out var c) ? c?.ToString() ?? "-" : "-";
        }
        catch (Exception ex) { return $"error {ex.GetType().Name}"; }
    }

    private static string Short(string path)
    {
        var i = path.IndexOf("&col", StringComparison.OrdinalIgnoreCase);
        return i >= 0 ? path.Substring(i + 1, 5) : path.Length > 40 ? path[^40..] : path;
    }

    private static string Hex(byte[] b) => string.Join(" ", b.Select(x => x.ToString("X2")));

    private static string Try(Func<string> f) { try { return f(); } catch { return "-"; } }
}
