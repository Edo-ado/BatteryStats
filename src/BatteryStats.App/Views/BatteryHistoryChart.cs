using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BatteryStats.Core;

namespace BatteryStats.App.Views;

/// <summary>
/// Gráfico de historial de batería (una sola serie). Línea escalonada de 2 px: el % se mantiene hasta la siguiente
/// muestra (así se guarda). Huecos cuando no hay datos (app cerrada, dispositivo apagado) en vez de unir puntos.
/// Cuadrícula discreta en 0/50/100 %. Al pasar el mouse: línea vertical, marcador de 8 px con anillo del color de
/// fondo y una etiqueta con hora, % y estado de carga.
/// </summary>
public sealed class BatteryHistoryChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<HistorySample>?> SamplesProperty =
        AvaloniaProperty.Register<BatteryHistoryChart, IReadOnlyList<HistorySample>?>(nameof(Samples));
    public static readonly StyledProperty<TimeSpan> RangeProperty =
        AvaloniaProperty.Register<BatteryHistoryChart, TimeSpan>(nameof(Range), TimeSpan.FromHours(24));
    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<BatteryHistoryChart, IBrush?>(nameof(LineBrush));

    static BatteryHistoryChart() =>
        AffectsRender<BatteryHistoryChart>(SamplesProperty, RangeProperty, LineBrushProperty);

    public IReadOnlyList<HistorySample>? Samples { get => GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public TimeSpan Range { get => GetValue(RangeProperty); set => SetValue(RangeProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    /// <summary>Sin muestras durante más de esto, se considera que no hay datos (se corta la línea).</summary>
    private static readonly TimeSpan Gap = BatteryHistoryRecorder.Heartbeat * 2;

    private static readonly IBrush Grid = new SolidColorBrush(Color.Parse("#222936"));
    private static readonly IBrush Crosshair = new SolidColorBrush(Color.Parse("#3A4253"));
    private static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#7D879A"));
    private static readonly IBrush Text = new SolidColorBrush(Color.Parse("#E8EBF1"));
    private static readonly IBrush Surface = new SolidColorBrush(Color.Parse("#0B0D12"));
    private static readonly IBrush TooltipBg = new SolidColorBrush(Color.Parse("#181D28"));
    private static readonly Typeface Font = new(FontFamily.Default);

    private const double Left = 40, Right = 8, Top = 8, Bottom = 22;
    private int? _hover;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var points = Visible();
        if (points.Count == 0) return;
        var x = e.GetPosition(this).X;
        var (from, to) = Window();
        var nearest = Enumerable.Range(0, points.Count)
            .MinBy(i => Math.Abs(X(points[i].At, from, to) - x));
        if (nearest != _hover) { _hover = nearest; InvalidateVisual(); }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var (from, to) = Window();
        var plot = new Rect(Left, Top, Math.Max(0, Bounds.Width - Left - Right), Math.Max(0, Bounds.Height - Top - Bottom));

        // Fondo transparente que captura el mouse en todo el área.
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        // Cuadrícula y eje Y.
        foreach (var pct in new[] { 0, 50, 100 })
        {
            var y = Y(pct, plot);
            ctx.DrawLine(new Pen(Grid, 1), new Point(plot.Left, y), new Point(plot.Right, y));
            DrawText(ctx, $"{pct} %", 10, Muted, new Point(Left - 6, y), alignRight: true, centerY: true);
        }

        // Eje X: 4 marcas repartidas en la ventana.
        for (var i = 0; i <= 3; i++)
        {
            var t = from + (to - from) * (i / 3.0);
            var label = Range <= TimeSpan.FromHours(24)
                ? t.ToString("HH:mm", CultureInfo.CurrentCulture)
                : t.ToString("ddd d", new CultureInfo("es-ES"));
            var x = X(t, from, to);
            DrawText(ctx, label, 10, Muted, new Point(x, plot.Bottom + 6),
                alignRight: i == 3, centered: i is 1 or 2);
        }

        var points = Visible();
        if (points.Count == 0)
        {
            DrawText(ctx, "Todavía no hay historial en este periodo. Se guarda mientras la app está abierta.", 12, Muted,
                plot.Center, centered: true, centerY: true);
            return;
        }

        // Línea escalonada con huecos.
        var line = new Pen(LineBrush ?? Text, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var x = X(p.At, from, to);
                var y = Y(p.Percent, plot);
                var startsRun = i == 0 || p.At - points[i - 1].At > Gap;
                if (startsRun) g.BeginFigure(new Point(x, y), isFilled: false);
                else
                {
                    var prevY = Y(points[i - 1].Percent, plot);
                    g.LineTo(new Point(x, prevY));
                    g.LineTo(new Point(x, y));
                }

                // Fin del tramo: se prolonga hasta la siguiente muestra o, si es reciente, hasta ahora.
                var next = i + 1 < points.Count ? points[i + 1].At : (DateTimeOffset?)null;
                var endsRun = next is null || next.Value - p.At > Gap;
                if (endsRun)
                {
                    var until = next is null && DateTimeOffset.Now - p.At <= Gap ? to : p.At + TimeSpan.FromMinutes(1);
                    g.LineTo(new Point(Math.Min(X(until, from, to), plot.Right), y));
                    g.EndFigure(false);
                }
            }
        }
        ctx.DrawGeometry(null, line, geometry);

        // Capa de hover.
        if (_hover is { } h && h < points.Count)
        {
            var p = points[h];
            var x = X(p.At, from, to);
            var y = Y(p.Percent, plot);
            ctx.DrawLine(new Pen(Crosshair, 1), new Point(x, plot.Top), new Point(x, plot.Bottom));
            ctx.DrawEllipse(LineBrush ?? Text, new Pen(Surface, 2), new Point(x, y), 5, 5);

            var label = $"{p.At:HH:mm}  ·  {p.Percent} %{(p.Charging ? "  ·  cargando" : "")}";
            if (Range > TimeSpan.FromHours(24)) label = $"{p.At.ToString("ddd d", new CultureInfo("es-ES"))} {label}";
            var ft = Format(label, 11, Text);
            var box = new Rect(0, 0, ft.Width + 16, ft.Height + 10);
            var bx = Math.Clamp(x + 10, plot.Left, plot.Right - box.Width);
            if (x + 10 + box.Width > plot.Right) bx = Math.Max(plot.Left, x - 10 - box.Width);
            box = box.WithX(bx).WithY(plot.Top);
            ctx.DrawRectangle(TooltipBg, new Pen(Grid, 1), box, 6, 6);
            ctx.DrawText(ft, new Point(box.X + 8, box.Y + 5));
        }
    }

    private List<HistorySample> Visible()
    {
        var (from, _) = Window();
        return Samples?.Where(s => s.At >= from).OrderBy(s => s.At).ToList() ?? [];
    }

    private (DateTimeOffset From, DateTimeOffset To) Window()
    {
        var to = DateTimeOffset.Now;
        return (to - Range, to);
    }

    private double X(DateTimeOffset t, DateTimeOffset from, DateTimeOffset to)
    {
        var plotWidth = Math.Max(1, Bounds.Width - Left - Right);
        return Left + (t - from).TotalSeconds / Math.Max(1, (to - from).TotalSeconds) * plotWidth;
    }

    private static double Y(int percent, Rect plot) => plot.Bottom - percent / 100.0 * plot.Height;

    private static FormattedText Format(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Font, size, brush);

    private static void DrawText(DrawingContext ctx, string text, double size, IBrush brush, Point at,
        bool alignRight = false, bool centered = false, bool centerY = false)
    {
        var ft = Format(text, size, brush);
        var x = alignRight ? at.X - ft.Width : centered ? at.X - ft.Width / 2 : at.X;
        var y = centerY ? at.Y - ft.Height / 2 : at.Y;
        ctx.DrawText(ft, new Point(x, y));
    }
}
