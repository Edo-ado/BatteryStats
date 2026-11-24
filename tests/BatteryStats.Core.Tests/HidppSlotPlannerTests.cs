using BatteryStats.Core;
using BatteryStats.Providers.Windows.Logitech;

namespace BatteryStats.Core.Tests;

public class HidppSlotPlannerTests
{
    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private const string Key = "Usb:046D:C539:";

    [Fact]
    public void First_scan_sweeps_everything_then_only_remembered_slot()
    {
        var p = new HidppSlotPlanner(new FakeClock(DateTimeOffset.UnixEpoch));

        var first = p.GetPlan(Key, Transport.Usb);
        Assert.True(first.IsFullSweep);
        Assert.Equal([0xFF, 1, 2, 3, 4, 5, 6], first.Indices);

        p.Report(Key, first, [1]);                       // el G502 responde en la ranura 1
        var next = p.GetPlan(Key, Transport.Usb);
        Assert.False(next.IsFullSweep);
        Assert.Equal([1], next.Indices);
    }

    [Fact]
    public void Periodic_full_sweep_discovers_new_devices()
    {
        var clock = new FakeClock(DateTimeOffset.UnixEpoch);
        var p = new HidppSlotPlanner(clock);
        var plan = p.GetPlan(Key, Transport.Usb);
        p.Report(Key, plan, [1]);

        clock.Now += HidppSlotPlanner.FullSweepEvery;
        var sweep = p.GetPlan(Key, Transport.Usb);
        Assert.True(sweep.IsFullSweep);

        p.Report(Key, sweep, [1, 2]);                    // apareció un teclado en la ranura 2
        Assert.Equal([1, 2], p.GetPlan(Key, Transport.Usb).Indices);
    }

    [Fact]
    public void Sleeping_device_keeps_its_slot_without_forcing_a_sweep()
    {
        var p = new HidppSlotPlanner(new FakeClock(DateTimeOffset.UnixEpoch));
        var plan = p.GetPlan(Key, Transport.Usb);
        p.Report(Key, plan, [1]);

        var partial = p.GetPlan(Key, Transport.Usb);
        p.Report(Key, partial, []);                      // el mouse duerme: no responde
        var again = p.GetPlan(Key, Transport.Usb);
        Assert.False(again.IsFullSweep);                 // no se pagan 2 s por escaneo mientras duerme
        Assert.Equal([1], again.Indices);
    }

    [Fact]
    public void Nothing_remembered_means_full_sweep()
    {
        var p = new HidppSlotPlanner(new FakeClock(DateTimeOffset.UnixEpoch));
        var plan = p.GetPlan(Key, Transport.Usb);
        p.Report(Key, plan, []);                         // receptor sin nada encendido en el primer barrido
        Assert.True(p.GetPlan(Key, Transport.Usb).IsFullSweep);
    }

    [Fact]
    public void Bluetooth_only_asks_the_device_itself()
    {
        var p = new HidppSlotPlanner();
        Assert.Equal([0xFF], p.GetPlan("BluetoothLE:046D:B023:AABB", Transport.BluetoothLE).Indices);
    }

    [Fact]
    public void Receivers_are_tracked_independently()
    {
        var p = new HidppSlotPlanner(new FakeClock(DateTimeOffset.UnixEpoch));
        var a = p.GetPlan("A", Transport.Usb);
        p.Report("A", a, [1]);
        Assert.True(p.GetPlan("B", Transport.Usb).IsFullSweep);
        Assert.False(p.GetPlan("A", Transport.Usb).IsFullSweep);
    }
}
