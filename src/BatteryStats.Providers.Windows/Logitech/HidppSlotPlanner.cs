using System.Collections.Concurrent;
using BatteryStats.Core;

namespace BatteryStats.Providers.Windows.Logitech;

/// <summary>
/// Decide en qué índices HID++ preguntar en cada escaneo de un receptor/dispositivo Logitech.
///
/// Preguntar en una ranura vacía cuesta un timeout (~300 ms): barrer siempre 0xFF + 1..6 tarda ~2 s con un
/// receptor Lightspeed. Así que se recuerda qué índices respondieron y solo se pregunta ahí, con un barrido
/// completo cuando toca:
/// - la primera vez que se ve el receptor;
/// - cada <see cref="FullSweepEvery"/> (para descubrir dispositivos nuevos emparejados al receptor);
/// - cuando no hay nada recordado (p. ej. el mouse estaba apagado en el último barrido).
/// Si las ranuras recordadas no responden (mouse dormido) NO se fuerza un barrido: se espera al siguiente
/// programado, para no pagar los 2 s en cada escaneo mientras el dispositivo duerme.
/// </summary>
public sealed class HidppSlotPlanner(TimeProvider? clock = null)
{
    public static readonly TimeSpan FullSweepEvery = TimeSpan.FromMinutes(5);

    private static readonly byte[] UsbSweep = [0xFF, 1, 2, 3, 4, 5, 6];
    private static readonly byte[] DirectOnly = [0xFF];

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, State> _states = new();

    private sealed record State(byte[] Responded, DateTimeOffset LastFullSweep);

    public sealed record Plan(IReadOnlyList<byte> Indices, bool IsFullSweep);

    public Plan GetPlan(string receiverKey, Transport transport)
    {
        // Por Bluetooth solo existe el propio dispositivo (0xFF): no hay nada que optimizar.
        if (transport != Transport.Usb) return new Plan(DirectOnly, IsFullSweep: true);

        if (!_states.TryGetValue(receiverKey, out var s)
            || s.Responded.Length == 0
            || _clock.GetUtcNow() - s.LastFullSweep >= FullSweepEvery)
            return new Plan(UsbSweep, IsFullSweep: true);

        return new Plan(s.Responded, IsFullSweep: false);
    }

    /// <summary>Registra qué índices respondieron en el escaneo hecho con <paramref name="plan"/>.</summary>
    public void Report(string receiverKey, Plan plan, IEnumerable<byte> responded)
    {
        var now = _clock.GetUtcNow();
        var answered = responded.Distinct().OrderBy(i => i).ToArray();

        _states.AddOrUpdate(receiverKey,
            _ => new State(answered, now),
            (_, old) => plan.IsFullSweep
                ? new State(answered, now)
                // Escaneo parcial: se conservan las ranuras recordadas aunque esta vez no respondan (dormido).
                : old with { Responded = answered.Length > 0 ? old.Responded.Union(answered).ToArray() : old.Responded });
    }
}
