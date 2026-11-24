using System.Diagnostics;

namespace BatteryStats.Core;

public sealed record ProviderRun(string Provider, int DeviceCount, TimeSpan Elapsed, string? Error);

public sealed record ScanResult(IReadOnlyList<MergedDevice> Devices, IReadOnlyList<DeviceSnapshot> Raw, IReadOnlyList<ProviderRun> Runs);

/// <summary>Ejecuta todos los proveedores en paralelo, aislando fallos y tiempos de espera de cada uno.</summary>
public sealed class BatteryScanner(IEnumerable<IBatteryProvider> providers, DeviceRegistry registry)
{
    private readonly IReadOnlyList<IBatteryProvider> _providers = providers.ToList();

    public TimeSpan ProviderTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public async Task<ScanResult> ScanAsync(CancellationToken ct = default)
    {
        var tasks = _providers.Select(p => RunOne(p, ct)).ToList();
        var results = await Task.WhenAll(tasks);

        var raw = results.SelectMany(r => r.Snapshots).ToList();
        return new ScanResult(registry.Merge(raw), raw, results.Select(r => r.Run).ToList());
    }

    private async Task<(IReadOnlyList<DeviceSnapshot> Snapshots, ProviderRun Run)> RunOne(IBatteryProvider p, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ProviderTimeout);
            var list = await Task.Run(() => p.ScanAsync(cts.Token), cts.Token).WaitAsync(ProviderTimeout, ct);
            return (list, new ProviderRun(p.Name, list.Count, sw.Elapsed, null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return ([], new ProviderRun(p.Name, 0, sw.Elapsed, $"{ex.GetType().Name}: {ex.Message}"));
        }
    }
}
