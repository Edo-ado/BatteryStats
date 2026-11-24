using BatteryStats.Core;
using BatteryStats.Providers.Windows.Razer;

namespace BatteryStats.Core.Tests;

/// <summary>
/// Dispositivo Razer simulado según el protocolo de OpenRazer: responde a las consultas con un transaction id
/// concreto; con otros responde "fallo". Puede quedar "ocupado" algunas lecturas antes de responder.
/// </summary>
internal sealed class FakeRazer(byte acceptedTid, byte batteryLevel, byte charging, int busyReads = 0) : IRazerChannel
{
    private byte[]? _pending;
    private int _busyLeft;
    public List<byte[]> Sent { get; } = [];

    public void SetFeature(byte[] report)
    {
        Sent.Add(report[1..]);
        var q = report[1..];
        var r = (byte[])q.Clone();
        if (q[1] != acceptedTid)
            r[0] = 0x03;                                          // fallo
        else
        {
            r[0] = RazerProtocol.StatusOk;
            r[9] = q[7] switch
            {
                RazerProtocol.GetBatteryLevel => batteryLevel,
                RazerProtocol.GetChargingStatus => charging,
                _ => 0,
            };
        }
        r[88] = RazerProtocol.Crc(r);
        _pending = r;
        _busyLeft = busyReads;
    }

    public bool GetFeature(byte[] buffer)
    {
        if (_pending is null) return false;
        if (_busyLeft-- > 0)
        {
            var busy = (byte[])_pending.Clone();
            busy[0] = RazerProtocol.StatusBusy;
            busy[88] = RazerProtocol.Crc(busy);
            busy.CopyTo(buffer, 1);
            return true;
        }
        _pending.CopyTo(buffer, 1);
        return true;
    }

    public void Dispose() { }
}

public class RazerTests
{
    [Fact]
    public void Battery_query_matches_the_documented_frame()
    {
        // Consulta de batería con tid 0xFF: 00 FF 00 00 00 02 07 80 … CRC 0x85 (02 ^ 07 ^ 80).
        var q = RazerProtocol.BuildQuery(0xFF, RazerProtocol.CommandClassMisc, RazerProtocol.GetBatteryLevel);
        Assert.Equal(90, q.Length);
        Assert.Equal([0x00, 0xFF, 0x00, 0x00, 0x00, 0x02, 0x07, 0x80], q[..8]);
        Assert.Equal(0x85, q[88]);
        Assert.All(q[8..88], b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(255, 100)]
    [InlineData(128, 50)]
    [InlineData(0, 0)]
    public void Level_to_percent(byte level, int percent) => Assert.Equal(percent, RazerProtocol.LevelToPercent(level));

    [Fact]
    public void Finds_the_transaction_id_and_reads_battery_and_charging()
    {
        var fake = new FakeRazer(acceptedTid: 0x3F, batteryLevel: 191, charging: 1);
        var dev = new RazerDevice(fake, sleep: _ => { });

        var b = dev.ReadBattery("Razer")!;
        Assert.Equal(75, b.Percent);
        Assert.Equal(ChargingState.Charging, b.Charging);
        Assert.Equal((byte)0x3F, dev.TransactionId);
    }

    [Fact]
    public void Remembered_transaction_id_is_used_directly_next_time()
    {
        var fake = new FakeRazer(acceptedTid: 0xFF, batteryLevel: 255, charging: 0);
        var dev = new RazerDevice(fake, sleep: _ => { });
        dev.ReadBattery("Razer");
        fake.Sent.Clear();

        dev.ReadBattery("Razer");
        Assert.All(fake.Sent, q => Assert.Equal(0xFF, q[1]));   // ya no prueba 0x1F ni 0x3F
    }

    [Fact]
    public void Known_transaction_id_from_a_previous_scan_is_used_first()
    {
        var fake = new FakeRazer(acceptedTid: 0xFF, batteryLevel: 255, charging: 0);
        new RazerDevice(fake, knownTransactionId: 0xFF, sleep: _ => { }).ReadBattery("Razer");
        Assert.All(fake.Sent, q => Assert.Equal(0xFF, q[1]));
    }

    [Fact]
    public void Busy_status_is_retried()
    {
        var fake = new FakeRazer(acceptedTid: 0x1F, batteryLevel: 51, charging: 0, busyReads: 2);
        var b = new RazerDevice(fake, sleep: _ => { }).ReadBattery("Razer")!;
        Assert.Equal(20, b.Percent);
    }

    [Fact]
    public void Device_that_never_answers_ok_gives_no_battery()
    {
        var fake = new FakeRazer(acceptedTid: 0x00, batteryLevel: 200, charging: 0);  // ningún tid conocido
        Assert.Null(new RazerDevice(fake, sleep: _ => { }).ReadBattery("Razer"));
    }

    [Fact]
    public void Only_read_commands_are_ever_sent()
    {
        var fake = new FakeRazer(acceptedTid: 0x3F, batteryLevel: 100, charging: 0);
        new RazerDevice(fake, sleep: _ => { }).ReadBattery("Razer");
        Assert.All(fake.Sent, q =>
        {
            Assert.Equal(RazerProtocol.CommandClassMisc, q[6]);
            Assert.Contains(q[7], new[] { RazerProtocol.GetBatteryLevel, RazerProtocol.GetChargingStatus });
        });
    }

    [Fact]
    public void Corrupted_response_is_rejected()
    {
        var q = RazerProtocol.BuildQuery(0xFF, 0x07, 0x80);
        var r = (byte[])q.Clone();
        r[0] = RazerProtocol.StatusOk;
        r[9] = 200;
        r[88] = (byte)(RazerProtocol.Crc(r) ^ 0x01);              // CRC incorrecto
        Assert.False(RazerProtocol.TryParse(r, q, out _, out _));
    }
}
