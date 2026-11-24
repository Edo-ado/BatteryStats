namespace BatteryStats.Core;

public enum BatteryAlertKind { Low, Full }

public sealed record BatteryAlert(BatteryAlertKind Kind, string DeviceId, string DeviceName, int Percent);

/// <summary>
/// Decide cuándo avisar de batería baja o carga completa. Avisa una sola vez por cruce:
/// - Baja: al bajar de <see cref="LowThreshold"/> sin estar cargando. Se rearma al subir de umbral + margen o al cargar.
/// - Completa: al llegar a 100 % o al estado "Full" mientras carga. Se rearma al desconectar o bajar de 95 %.
/// Solo usa % reales de dispositivos conectados. En el primer escaneo no avisa de lo que ya estaba así
/// (no queremos un aviso cada vez que se abre la app), salvo batería baja, que sí es útil al arrancar.
/// </summary>
public sealed class BatteryAlertTracker
{
    private const int RearmMargin = 5;
    private const int FullRearmBelow = 95;

    private readonly HashSet<string> _lowNotified = [];
    private readonly HashSet<string> _fullNotified = [];
    private bool _firstScan = true;

    public int LowThreshold { get; set; } = 20;
    public bool NotifyLow { get; set; } = true;
    public bool NotifyFull { get; set; } = true;

    public IReadOnlyList<BatteryAlert> Evaluate(IEnumerable<MergedDevice> devices)
    {
        var alerts = new List<BatteryAlert>();

        foreach (var d in devices)
        {
            if (!d.IsConnected || d.Battery is not { Percent: { } p } b || !b.IsLive) continue;
            var charging = b.Charging is ChargingState.Charging;
            var full = b.Charging is ChargingState.Full || (charging && p >= 100);

            // Batería baja
            if (charging || p > LowThreshold + RearmMargin) _lowNotified.Remove(d.Id);
            else if (p <= LowThreshold && !charging && _lowNotified.Add(d.Id) && NotifyLow)
                alerts.Add(new BatteryAlert(BatteryAlertKind.Low, d.Id, d.Name, p));

            // Carga completa
            if (full)
            {
                if (_fullNotified.Add(d.Id) && NotifyFull && !_firstScan)
                    alerts.Add(new BatteryAlert(BatteryAlertKind.Full, d.Id, d.Name, p));
            }
            else if (!charging || p < FullRearmBelow)
            {
                _fullNotified.Remove(d.Id);
            }
        }

        _firstScan = false;
        return alerts;
    }
}
