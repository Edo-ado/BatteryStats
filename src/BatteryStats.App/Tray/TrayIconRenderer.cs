using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BatteryStats.Core;

namespace BatteryStats.App.Tray;

/// <summary>
/// Dibuja los iconos de la bandeja en tiempo real, al tamaño exacto que usa Windows para la escala
/// actual (16 px al 100 %, 20 px al 125 %, 24 px al 150 %...). Así el número se ve nítido y no reescalado.
/// </summary>
public static class TrayIconRenderer
{
    private static readonly Color Background = Color.Parse("#131720");
    private static readonly Color Track = Color.Parse("#2A3140");
    private static readonly Color Text = Color.Parse("#F2F4F8");
    /// <summary>Acento del icono de la app (pila); sigue al color de acento elegido.</summary>
    public static Color Accent { get; set; } = Color.Parse("#00E5A0");
    private static readonly Color High = Color.Parse("#2BD97C");
    private static readonly Color Medium = Color.Parse("#F5B83D");
    private static readonly Color Low = Color.Parse("#FF4D5E");
    private static readonly Color Charging = Color.Parse("#38BDF8");
    private static readonly Color Muted = Color.Parse("#7D879A");

    // Segoe UI está optimizada (hinting) para tamaños diminutos en Windows.
    private static readonly Typeface Font = new("Segoe UI", FontStyle.Normal, FontWeight.Bold);

    public static Color LevelColor(int? percent) => percent switch
    {
        null => Track,
        >= 50 => High,
        >= 20 => Medium,
        _ => Low,
    };

    /// <summary>Icono de un dispositivo: número grande y una barra inferior con el nivel.</summary>
    public static WindowIcon RenderDevice(BatteryInfo? battery)
    {
        var size = IconSize();
        var percent = battery?.Percent;
        var charging = battery?.Charging == ChargingState.Charging;

        return Render(size, ctx =>
        {
            ctx.DrawRectangle(new SolidColorBrush(Background), null, new Rect(0, 0, size, size), size * 0.18, size * 0.18);

            // Número: 2 dígitos ocupan casi todo el icono; "100" usa una fuente menor.
            // Nivel crudo (sin equivalencia en %): "N4", para no confundirlo con un 4 %.
            var text = percent?.ToString(CultureInfo.InvariantCulture)
                       ?? (battery?.RawLevel is { } raw ? $"N{raw}" : "–");
            var em = text.Length >= 3 ? size * 0.48 : size * 0.66;
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, em,
                new SolidColorBrush(percent is null && battery?.RawLevel is null ? Muted : Text));
            var barH = Math.Max(2, Math.Round(size * 0.14));
            var textY = (size - barH - ft.Height) / 2 + size * 0.02;
            ctx.DrawText(ft, new Point((size - ft.Width) / 2, textY));

            // Barra de nivel (celeste si está cargando, para distinguirlo del verde de nivel alto).
            var barY = size - barH - Math.Max(1, Math.Round(size * 0.08));
            var inset = Math.Round(size * 0.14);
            var full = new Rect(inset, barY, size - inset * 2, barH);
            ctx.DrawRectangle(new SolidColorBrush(Track), null, full, barH / 2, barH / 2);
            if (percent is null && charging)
            {
                // Sin %: la barra completa en celeste solo indica que está cargando.
                ctx.DrawRectangle(new SolidColorBrush(Charging), null, full, barH / 2, barH / 2);
            }
            else if (percent is { } p && p > 0)
            {
                var fill = full.WithWidth(Math.Max(barH, full.Width * p / 100.0));
                ctx.DrawRectangle(new SolidColorBrush(charging ? Charging : LevelColor(p)), null, fill, barH / 2, barH / 2);
            }
        });
    }

    /// <summary>Icono de la app: una pila con el acento.</summary>
    public static WindowIcon RenderApp()
    {
        var size = IconSize();
        return Render(size, ctx =>
        {
            ctx.DrawRectangle(new SolidColorBrush(Background), null, new Rect(0, 0, size, size), size * 0.18, size * 0.18);

            // Geometría en píxeles enteros para que la pila no se vea borrosa a 16-20 px.
            var stroke = Math.Max(1, (int)Math.Round(size / 12.0));
            var x = (int)Math.Round(size * 0.12);
            var y = (int)Math.Round(size * 0.28);
            var w = (int)Math.Round(size * 0.66);
            var h = size - y * 2;
            var nubW = Math.Max(2, (int)Math.Round(size * 0.1));
            var nubH = Math.Max(2, h / 3 + (h / 3 + h) % 2);

            var text = new SolidColorBrush(Text);
            ctx.DrawRectangle(text, null, new Rect(x, y, w, h));                                     // contorno
            ctx.DrawRectangle(new SolidColorBrush(Background), null, new Rect(x + stroke, y + stroke, w - stroke * 2, h - stroke * 2));
            ctx.DrawRectangle(text, null, new Rect(x + w, y + (h - nubH) / 2, nubW, nubH));          // borne
            var pad = stroke + 1;
            ctx.DrawRectangle(new SolidColorBrush(Accent), null,
                new Rect(x + pad, y + pad, Math.Max(1, (int)Math.Round((w - pad * 2) * 0.7)), h - pad * 2)); // carga
        });
    }

    /// <summary>Exporta ejemplos a PNG (tamaños 16/20/24/32) para revisión visual.</summary>
    public static void ExportSamples(string dir)
    {
        Directory.CreateDirectory(dir);
        var now = DateTimeOffset.Now;
        (string Name, BatteryInfo? Battery)[] samples =
        [
            ("92", new BatteryInfo(92, ChargingState.Discharging, "", now)),
            ("35", new BatteryInfo(35, ChargingState.Discharging, "", now)),
            ("8", new BatteryInfo(8, ChargingState.Discharging, "", now)),
            ("100", new BatteryInfo(100, ChargingState.Full, "", now)),
            ("60-cargando", new BatteryInfo(60, ChargingState.Charging, "", now)),
            ("sin-datos", null),
            ("nivel4-cargando", new BatteryInfo(null, ChargingState.Charging, "", now) { RawLevel = 4, IsLive = false }),
        ];
        foreach (var size in new[] { 16, 20, 24, 32 })
        {
            _forcedSize = size;
            foreach (var (name, battery) in samples)
                Save(RenderDevice(battery), Path.Combine(dir, $"{size}px-{name}.png"));
            Save(RenderApp(), Path.Combine(dir, $"{size}px-app.png"));
        }
        // Icono de la aplicación (ejecutable, instalador, menú Inicio): la pila en todos los tamaños de un .ico.
        foreach (var size in new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 })
        {
            _forcedSize = size;
            Save(RenderApp(), Path.Combine(dir, $"appicon-{size}.png"));
        }
        _forcedSize = null;

        static void Save(WindowIcon icon, string path)
        {
            using var f = File.Create(path);
            icon.Save(f);
        }
    }

    private static int? _forcedSize;

    private static WindowIcon Render(int size, Action<DrawingContext> draw)
    {
        using var bmp = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = bmp.CreateDrawingContext())
        // Suavizado en escala de grises: ClearType deja halos de color sobre fondos transparentes.
        using (ctx.PushRenderOptions(new RenderOptions { TextRenderingMode = TextRenderingMode.Antialias }))
            draw(ctx);

        var ms = new MemoryStream();
        bmp.Save(ms);
        ms.Position = 0;
        return new WindowIcon(ms);
    }

    private static int IconSize()
    {
        if (_forcedSize is { } forced) return forced;
        try
        {
            var s = GetSystemMetrics(SM_CXSMICON);
            return s is >= 16 and <= 64 ? s : 16;
        }
        catch
        {
            return 16;
        }
    }

    private const int SM_CXSMICON = 49;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
