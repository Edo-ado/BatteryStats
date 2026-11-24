using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace BatteryStats.App.Tray;

/// <summary>
/// Coloca ventanas emergentes (panel de la bandeja y avisos) junto a la bandeja del sistema: en la esquina del área
/// de trabajo más cercana al cursor, respetando la barra de tareas esté donde esté y la escala de cada monitor.
/// </summary>
public static class TrayPopupPlacement
{
    private const int MarginDip = 12;

    public static void PlaceNearTray(Window window, bool followCursorHorizontally)
    {
        var cursor = GetCursor();
        var screen = window.Screens.ScreenFromPoint(cursor) ?? window.Screens.Primary;
        if (screen is null) return;

        var wa = screen.WorkingArea;          // píxeles físicos, sin la barra de tareas
        var scale = screen.Scaling;
        var w = (int)Math.Ceiling(window.Bounds.Width * scale);
        var h = (int)Math.Ceiling(window.Bounds.Height * scale);
        var m = (int)(MarginDip * scale);

        // Barra de tareas arriba o abajo: se decide por el lado del área de trabajo más cercano al cursor.
        var y = cursor.Y < wa.Y + wa.Height / 2 ? wa.Y + m : wa.Bottom - h - m;
        var x = followCursorHorizontally ? cursor.X - w / 2 : wa.Right - w - m;
        x = Math.Clamp(x, wa.X + m, wa.Right - w - m);

        window.Position = new PixelPoint(x, y);
    }

    /// <summary>
    /// Antes de mostrar la ventana: la lleva al monitor del cursor, para que se cree con la escala (DPI) de ese
    /// monitor. Si se mostrara en otro monitor y luego se moviera, el contenido podría quedar recortado.
    /// </summary>
    public static void MoveToCursorScreen(Window window)
    {
        var cursor = GetCursor();
        var screen = window.Screens.ScreenFromPoint(cursor) ?? window.Screens.Primary;
        if (screen is null) return;
        var wa = screen.WorkingArea;
        window.Position = new PixelPoint(wa.X + wa.Width / 2, wa.Y + wa.Height / 2);
    }

    private static PixelPoint GetCursor() =>
        GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : new PixelPoint(0, 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point p);
}
