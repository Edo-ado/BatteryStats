using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace BatteryStats.Providers.Windows;

/// <summary>
/// Direcciones Bluetooth (clásico y LE) conectadas en este momento. Windows conserva el último % de
/// batería de los dispositivos emparejados aunque estén apagados, así que hay que cruzarlo con esto.
/// </summary>
public static class BluetoothConnections
{
    private const string AddressKey = "System.Devices.Aep.DeviceAddress";
    private const string IsConnectedKey = "System.Devices.Aep.IsConnected";

    /// <summary>Direcciones en 12 hex mayúsculas, o null si no se pudo consultar (entonces no se filtra).</summary>
    public static async Task<HashSet<string>?> GetConnectedAddressesAsync(CancellationToken ct = default)
    {
        try
        {
            string[] props = [AddressKey, IsConnectedKey];
            string[] selectors =
            [
                BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
            ];

            var set = new HashSet<string>();
            foreach (var aqs in selectors)
            {
                var list = await DeviceInformation.FindAllAsync(aqs, props, DeviceInformationKind.AssociationEndpoint).AsTask(ct);
                foreach (var d in list)
                {
                    if (d.Properties.TryGetValue(IsConnectedKey, out var c) && c is bool connected && !connected) continue;
                    if (d.Properties.TryGetValue(AddressKey, out var a) && a is string addr && Normalize(addr) is { } n)
                        set.Add(n);
                }
            }
            return set;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>"14:6c:27:51:51:08" → "146C27515108".</summary>
    public static string? Normalize(string address)
    {
        var hex = new string(address.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        return hex.Length == 12 ? hex : null;
    }
}
