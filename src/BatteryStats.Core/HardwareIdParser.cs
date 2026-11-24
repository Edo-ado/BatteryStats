using System.Text.RegularExpressions;

namespace BatteryStats.Core;

/// <summary>
/// Extrae VID/PID, origen del VID, transporte y dirección BT desde Hardware IDs / rutas de Windows.
/// Ejemplos:
///   HID\VID_046D&amp;PID_C539&amp;MI_01
///   BTHENUM\{0000110b-...}_VID&amp;0002046d_PID&amp;b023   (0002 = VID USB, 0001 = Bluetooth SIG)
///   \\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&amp;02046d_PID&amp;b023...  (BLE / HOGP)
///   \\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&amp;0002046d_PID&amp;b023...    (BT clásico HID)
/// </summary>
public static partial class HardwareIdParser
{
    public sealed record Result(ushort? VendorId, VendorIdSource Source, ushort? ProductId, Transport Transport, string? BluetoothAddress);

    // Forma BT: VID&0002046d (4 hex de origen + 4 hex de VID) o VID&02046d (2 + 4, usado en BLE).
    [GeneratedRegex(@"VID&(?<src>[0-9A-F]{2}|[0-9A-F]{4})(?<vid>[0-9A-F]{4})(?![0-9A-F])", RegexOptions.IgnoreCase)]
    private static partial Regex BtVidRegex();

    [GeneratedRegex(@"VID_(?<vid>[0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex UsbVidRegex();

    [GeneratedRegex(@"PID[&_](?<pid>[0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PidRegex();

    // Dirección BT de 12 hex aislada (p. ej. "..._AABBCCDDEEFF_C0000..." o "DEV_AABBCCDDEEFF").
    [GeneratedRegex(@"(?:DEV_|&|_)(?<addr>[0-9A-F]{12})(?![0-9A-F])", RegexOptions.IgnoreCase)]
    private static partial Regex BtAddressRegex();

    public static Result Parse(params string?[] ids)
    {
        ushort? vid = null, pid = null;
        var source = VendorIdSource.Unknown;
        var transport = Transport.Unknown;
        string? address = null;

        foreach (var raw in ids)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var id = raw.ToUpperInvariant();

            var t = DetectTransport(id);
            if (transport == Transport.Unknown) transport = t;

            if (vid is null)
            {
                var bt = BtVidRegex().Match(id);
                if (bt.Success && t is Transport.BluetoothLE or Transport.BluetoothClassic)
                {
                    vid = Convert.ToUInt16(bt.Groups["vid"].Value, 16);
                    var src = Convert.ToInt32(bt.Groups["src"].Value, 16);
                    source = src switch { 1 => VendorIdSource.BluetoothSig, 2 => VendorIdSource.Usb, _ => VendorIdSource.Unknown };
                }
                else
                {
                    var usb = UsbVidRegex().Match(id);
                    if (usb.Success)
                    {
                        vid = Convert.ToUInt16(usb.Groups["vid"].Value, 16);
                        source = VendorIdSource.Usb;
                    }
                }
            }

            if (pid is null)
            {
                var p = PidRegex().Match(id);
                if (p.Success) pid = Convert.ToUInt16(p.Groups["pid"].Value, 16);
            }

            if (address is null && t is Transport.BluetoothLE or Transport.BluetoothClassic)
            {
                var a = BtAddressRegex().Match(id);
                if (a.Success && a.Groups["addr"].Value != "000000000000") address = a.Groups["addr"].Value;
            }
        }

        return new Result(vid, source, pid, transport, address);
    }

    public static Transport DetectTransport(string id)
    {
        id = id.ToUpperInvariant();
        if (id.Contains("BTHLE") || id.Contains("{00001812-0000-1000-8000-00805F9B34FB}")) return Transport.BluetoothLE;
        if (id.Contains("BTHENUM") || id.Contains("{00001124-0000-1000-8000-00805F9B34FB}")) return Transport.BluetoothClassic;
        if (id.Contains("USB\\") || id.Contains("HID\\VID_") || id.Contains("HID#VID_") || id.Contains("USB#")) return Transport.Usb;
        return Transport.Unknown;
    }
}
