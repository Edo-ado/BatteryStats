using Avalonia.Media;
using BatteryStats.Core;

namespace BatteryStats.App.Theme;

/// <summary>
/// Iconos lineales propios por tipo de dispositivo, en una cuadrícula de 24×24, para dibujar con trazo
/// (no relleno), extremos redondeados y el color de acento. Se muestran dentro de un Viewbox de 24×24.
/// </summary>
public static class DeviceIcons
{
    private static readonly Geometry Mouse = Parse(
        "M7 9 A5 5 0 0 1 17 9 V15 A5 5 0 0 1 7 15 Z M12 7 V10");

    private static readonly Geometry Keyboard = Parse(
        "M4 6 H20 A2 2 0 0 1 22 8 V16 A2 2 0 0 1 20 18 H4 A2 2 0 0 1 2 16 V8 A2 2 0 0 1 4 6 Z " +
        "M6 10 H6.01 M10 10 H10.01 M14 10 H14.01 M18 10 H18.01 M8 14 H16");

    private static readonly Geometry Headset = Parse(
        "M4 15 V12 A8 8 0 0 1 20 12 V15 " +
        "M4 15 H6 A1 1 0 0 1 7 16 V19 A1 1 0 0 1 6 20 H5 A1 1 0 0 1 4 19 Z " +
        "M20 15 H18 A1 1 0 0 0 17 16 V19 A1 1 0 0 0 18 20 H19 A1 1 0 0 0 20 19 Z");

    private static readonly Geometry Speaker = Parse(
        "M7 3 H17 A2 2 0 0 1 19 5 V19 A2 2 0 0 1 17 21 H7 A2 2 0 0 1 5 19 V5 A2 2 0 0 1 7 3 Z " +
        "M12 10 A4 4 0 1 0 12 18 A4 4 0 1 0 12 10 Z M12 6.5 H12.01");

    private static readonly Geometry Gamepad = Parse(
        "M7 7 H17 A5 5 0 0 1 22 12 V13 A4 4 0 0 1 15 15.5 L14 15 H10 L9 15.5 A4 4 0 0 1 2 13 V12 A5 5 0 0 1 7 7 Z " +
        "M6 11 H10 M8 9 V13 M15 11 H15.01 M18 12 H18.01");

    private static readonly Geometry Other = Parse(
        "M7 3 H17 A2 2 0 0 1 19 5 V19 A2 2 0 0 1 17 21 H7 A2 2 0 0 1 5 19 V5 A2 2 0 0 1 7 3 Z M10 17 H14");

    public static Geometry For(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => Mouse,
        DeviceKind.Keyboard => Keyboard,
        DeviceKind.Headset => Headset,
        DeviceKind.Speaker => Speaker,
        DeviceKind.Gamepad => Gamepad,
        _ => Other,
    };

    private static Geometry Parse(string data) => StreamGeometry.Parse(data);
}
