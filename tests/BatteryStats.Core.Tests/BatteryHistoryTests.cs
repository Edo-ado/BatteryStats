using BatteryStats.Core;

namespace BatteryStats.Core.Tests;

public sealed class BatteryHistoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bs-hist-{Guid.NewGuid():N}");

    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Local;
    }

    private static MergedDevice Dev(int? percent, ChargingState charging = ChargingState.Discharging,
        bool connected = true, bool live = true, string id = "Logitech HID++:Usb:046D:C539::01")
    {
        var battery = new BatteryInfo(percent, charging, "t", DateTimeOffset.Now) { IsLive = live };
        var snap = new DeviceSnapshot { Key = id, Name = "G502", ProviderName = "t", IsConnected = connected, Battery = battery };
        return new MergedDevice(id, "G502", DeviceKind.Mouse, Transport.Usb, null, VendorIdSource.Unknown, null, null,
            battery, BrandMatch.Unknown, [snap]);
    }

    [Fact]
    public void Records_only_on_change_or_heartbeat()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
        var store = new BatteryHistoryStore(_dir);
        var rec = new BatteryHistoryRecorder(store, clock);

        Assert.Single(rec.Observe([Dev(90)]));                 // primera muestra
        clock.Now += TimeSpan.FromSeconds(30);
        Assert.Empty(rec.Observe([Dev(90)]));                  // sin cambios
        clock.Now += TimeSpan.FromSeconds(30);
        Assert.Single(rec.Observe([Dev(89)]));                 // cambió el %
        clock.Now += TimeSpan.FromSeconds(30);
        Assert.Single(rec.Observe([Dev(89, ChargingState.Charging)])); // cambió la carga
        clock.Now += BatteryHistoryRecorder.Heartbeat;
        Assert.Single(rec.Observe([Dev(89, ChargingState.Charging)])); // latido cada 15 min

        var all = store.Load("Logitech HID++:Usb:046D:C539::01", DateTimeOffset.MinValue);
        Assert.Equal([90, 89, 89, 89], all.Select(s => s.Percent));
        Assert.Equal([false, false, true, true], all.Select(s => s.Charging));
    }

    [Fact]
    public void Ignores_disconnected_non_live_and_level_only_devices()
    {
        var rec = new BatteryHistoryRecorder(new BatteryHistoryStore(_dir));
        Assert.Empty(rec.Observe([Dev(50, connected: false)]));
        Assert.Empty(rec.Observe([Dev(50, live: false)]));
        Assert.Empty(rec.Observe([Dev(null)]));
    }

    [Fact]
    public void Continues_from_the_last_saved_sample_after_a_restart()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
        var store = new BatteryHistoryStore(_dir);
        new BatteryHistoryRecorder(store, clock).Observe([Dev(70)]);

        clock.Now += TimeSpan.FromMinutes(1);
        var afterRestart = new BatteryHistoryRecorder(store, clock);  // la app se reinició
        Assert.Empty(afterRestart.Observe([Dev(70)]));                 // no duplica el mismo valor
    }

    [Fact]
    public void Load_filters_by_date_and_prune_drops_old_samples()
    {
        var store = new BatteryHistoryStore(_dir);
        var now = DateTimeOffset.Now;
        store.Append("x", new HistorySample(now - TimeSpan.FromDays(40), 80, false));
        store.Append("x", new HistorySample(now - TimeSpan.FromDays(2), 60, false));
        store.Append("x", new HistorySample(now - TimeSpan.FromHours(1), 50, true));

        Assert.Single(store.Load("x", now - TimeSpan.FromHours(24)));
        store.Prune(now);
        Assert.Equal([60, 50], store.Load("x", DateTimeOffset.MinValue).Select(s => s.Percent));
    }

    [Fact]
    public void Corrupt_lines_are_skipped_and_ids_map_to_safe_file_names()
    {
        var store = new BatteryHistoryStore(_dir);
        var id = "bt:FF19001B45C6";
        store.Append(id, new HistorySample(DateTimeOffset.Now, 42, false));
        File.AppendAllText(store.PathFor(id), "basura\n1,200,0\n");     // línea rota y % imposible

        Assert.Equal([42], store.Load(id, DateTimeOffset.MinValue).Select(s => s.Percent));
        Assert.DoesNotContain(':', Path.GetFileName(store.PathFor(id)));
    }

    [Fact]
    public void Reading_while_the_file_is_open_for_writing_does_not_fail_or_lose_samples()
    {
        var store = new BatteryHistoryStore(_dir);
        store.Append("x", new HistorySample(DateTimeOffset.Now, 70, false));

        // Simula un escaneo escribiendo en el mismo momento en que la ficha lee.
        using (var writing = new FileStream(store.PathFor("x"), FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            Assert.Single(store.Load("x", DateTimeOffset.MinValue));
        }

        // Y escribir mientras alguien lee tampoco pierde la muestra.
        using (var reading = new FileStream(store.PathFor("x"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            store.Append("x", new HistorySample(DateTimeOffset.Now, 69, false));
        }
        Assert.Equal([70, 69], store.Load("x", DateTimeOffset.MinValue).Select(s => s.Percent));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
