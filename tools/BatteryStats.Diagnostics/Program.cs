// Herramienta de la Fase 0: muestra qué detecta cada proveedor en ESTE PC y con qué método se obtuvo la batería.
// Uso:
//   dotnet run --project tools/BatteryStats.Diagnostics             -> resumen de dispositivos fusionados
//   dotnet run --project tools/BatteryStats.Diagnostics -- --raw    -> además, lo que reportó cada proveedor
//   dotnet run --project tools/BatteryStats.Diagnostics -- --all    -> incluye dispositivos HID sin tipo reconocido
using System.Text;
using BatteryStats.Core;
using BatteryStats.Providers.Windows;

Console.OutputEncoding = Encoding.UTF8;

var dumpIdx = Array.IndexOf(args, "--hid-dump");
if (dumpIdx >= 0 && dumpIdx + 1 < args.Length)
{
    var listenIdx = Array.IndexOf(args, "--listen");
    var seconds = listenIdx >= 0 && listenIdx + 1 < args.Length ? int.Parse(args[listenIdx + 1]) : 0;
    await HidDump.RunAsync(args[dumpIdx + 1], seconds, args.Contains("--feature"));
    return;
}
var showRaw = args.Contains("--raw");
var showAll = args.Contains("--all");

Console.WriteLine("BatteryStats — diagnóstico de dispositivos");
Console.WriteLine($"{Environment.OSVersion}  |  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
Console.WriteLine(new string('=', 100));

// --razer: activa el proveedor experimental de Razer (desactivado por defecto).
BatteryStats.Providers.Windows.Razer.RazerProvider.Enabled = args.Contains("--razer");
var scanner = WindowsProviders.CreateScanner();
var result = await scanner.ScanAsync();

// --repeat N: repite el escaneo en el mismo proceso para medir el efecto de las cachés (p. ej. ranuras HID++).
var repeatIdx = Array.IndexOf(args, "--repeat");
if (repeatIdx >= 0 && repeatIdx + 1 < args.Length && int.TryParse(args[repeatIdx + 1], out var repeat))
{
    Console.WriteLine("\nTiempos por escaneo (ms):");
    Console.WriteLine("  #1  " + string.Join("  ", result.Runs.Select(r => $"{r.Provider}={r.Elapsed.TotalMilliseconds:F0}")));
    for (var i = 2; i <= repeat; i++)
    {
        result = await scanner.ScanAsync();
        Console.WriteLine($"  #{i}  " + string.Join("  ", result.Runs.Select(r => $"{r.Provider}={r.Elapsed.TotalMilliseconds:F0}")));
    }
}

Console.WriteLine("\nProveedores:");
foreach (var r in result.Runs)
    Console.WriteLine($"  {r.Provider,-30} {r.DeviceCount,4} disp.  {r.Elapsed.TotalMilliseconds,7:F0} ms  {(r.Error is null ? "OK" : "ERROR " + r.Error)}");

var devices = result.Devices.Where(d => showAll || d.Kind != DeviceKind.Other || d.Battery is not null).ToList();
Console.WriteLine($"\nConectados: {devices.Count(d => d.IsConnected)}  ·  emparejados sin conexión: {devices.Count(d => !d.IsConnected)}");

Console.WriteLine($"\nDispositivos ({devices.Count} de {result.Devices.Count}; usa --all para ver todos):\n");
Console.WriteLine($"  {"Tipo",-9} {"Nombre",-34} {"Conexión",-17} {"VID:PID",-10} {"Batería",-8} {"Estado",-12} {"Marca",-22} Fuente batería");
Console.WriteLine("  " + new string('-', 120));
foreach (var d in devices)
{
    var vidpid = d.VendorId is null ? "-" : $"{d.VendorId:X4}:{d.ProductId:X4}";
    var batt = d.Battery switch
    {
        { Percent: { } p } => $"{p}%",
        { RawLevel: { } n } => $"N{n}",
        _ => "n/d",
    } + (d.Battery?.Charging == ChargingState.Charging ? "+" : "");
    var brand = d.Brand.Category switch
    {
        BrandCategory.Known => d.Brand.Brand!.Name,
        BrandCategory.Generic => "Genérico" + (d.Brand.ChipVendor is { } c ? $" ({c})" : ""),
        _ => "No reconocida",
    };
    Console.WriteLine($"  {d.Kind,-9} {Trunc(d.Name, 34),-34} {d.Transport,-17} {vidpid,-10} {batt,-8} {(d.IsConnected ? "conectado" : "desconect."),-12} {Trunc(brand, 22),-22} {d.Battery?.Source ?? "-"}{(d.Battery is { IsLive: false } b ? $" ({b.Timestamp:HH:mm})" : "")}");
}

if (showRaw)
{
    Console.WriteLine("\nDatos crudos por proveedor:");
    foreach (var s in result.Raw.OrderBy(s => s.ProviderName))
        Console.WriteLine($"  [{s.ProviderName}] {s.Name} | {s.Transport} | VID {s.VendorId:X4} ({s.VendorIdSource}) PID {s.ProductId:X4} | BT {s.BluetoothAddress ?? "-"} | bat {s.Battery?.Percent?.ToString() ?? "-"} | {(s.IsConnected ? "conectado" : "desconectado")} | {s.Key}");
}

Console.WriteLine("\nPara compartir el resultado: dotnet run --project tools/BatteryStats.Diagnostics -- --raw > diagnostico.txt");

static string Trunc(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
