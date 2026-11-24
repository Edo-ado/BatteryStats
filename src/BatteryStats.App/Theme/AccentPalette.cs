using Avalonia;
using Avalonia.Media;

namespace BatteryStats.App.Theme;

/// <param name="ChartHex">El mismo tono con luminosidad apta para marcas de gráfico sobre fondo oscuro
/// (OKLCH L 0,65; validado con el validador de paletas: banda, croma y contraste ≥ 3:1).</param>
public sealed record AccentOption(string Name, string Hex, string ChartHex);

/// <summary>
/// Color de acento configurable. Todos los colores son claros y saturados: se leen bien sobre el fondo oscuro y
/// admiten texto oscuro encima (botón principal). Se aplica en caliente reemplazando los recursos dinámicos.
/// </summary>
public static class AccentPalette
{
    public static readonly IReadOnlyList<AccentOption> Options =
    [
        new("Verde neón", "#00E5A0", "#01A975"),
        new("Cian", "#22D3EE", "#09A1B6"),
        new("Violeta", "#A78BFA", "#9579E6"),
        new("Ámbar", "#FBBF24", "#B58704"),
        new("Rosa", "#F472B6", "#DA5A9E"),
    ];

    public static AccentOption Default => Options[0];

    public static AccentOption Find(string? hex) =>
        Options.FirstOrDefault(o => string.Equals(o.Hex, hex, StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>Se dispara tras cambiar el acento (p. ej. para redibujar el icono de la bandeja).</summary>
    public static event Action<Color>? Changed;

    public static Color Current { get; private set; } = Color.Parse(Default.Hex);

    public static void Apply(Application app, AccentOption option)
    {
        var color = Color.Parse(option.Hex);
        Current = color;
        app.Resources["AccentBrush"] = new SolidColorBrush(color);
        app.Resources["AccentHoverBrush"] = new SolidColorBrush(Lighten(color, 0.2));
        app.Resources["ChartLineBrush"] = new SolidColorBrush(Color.Parse(option.ChartHex));

        // Controles estándar de Fluent (interruptores, deslizadores, casillas, desplegables): el mismo acento en vez
        // del azul de Windows. Fluent deriva sus pinceles de estas claves.
        app.Resources["SystemAccentColor"] = color;
        app.Resources["SystemAccentColorLight1"] = Lighten(color, 0.15);
        app.Resources["SystemAccentColorLight2"] = Lighten(color, 0.3);
        app.Resources["SystemAccentColorLight3"] = Lighten(color, 0.45);
        app.Resources["SystemAccentColorDark1"] = Darken(color, 0.15);
        app.Resources["SystemAccentColorDark2"] = Darken(color, 0.3);
        app.Resources["SystemAccentColorDark3"] = Darken(color, 0.45);
        Changed?.Invoke(color);
    }

    private static Color Darken(Color c, double amount) => Color.FromRgb(
        (byte)(c.R * (1 - amount)),
        (byte)(c.G * (1 - amount)),
        (byte)(c.B * (1 - amount)));

    private static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * amount),
        (byte)(c.G + (255 - c.G) * amount),
        (byte)(c.B + (255 - c.B) * amount));
}
