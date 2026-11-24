namespace BatteryStats.Core;

/// <summary>Deduce el tipo de periférico a partir del nombre cuando el protocolo no lo indica.</summary>
public static class DeviceKindClassifier
{
    // Palabras de 3 letras o menos ("kb") solo cuentan como palabra completa, para no coincidir dentro de otras.
    private static readonly (DeviceKind Kind, string[] Words)[] Rules =
    [
        (DeviceKind.Keyboard, ["keyboard", "teclado", "kb", "huntsman", "blackwidow", "apex pro", "mx keys"]),
        (DeviceKind.Mouse,    ["mouse", "ratón", "raton", "mice", "trackball", "deathadder", "viper", "basilisk", "superlight", "mx master", "mx anywhere"]),
        (DeviceKind.Headset,  ["headset", "headphone", "auricular", "audífono", "audifono", "earbud", "buds", "airpods", "tws", "wh-", "wf-", "cloud", "arctis", "kraken", "blackshark", "hands-free", "earphone"]),
        (DeviceKind.Speaker,  ["speaker", "parlante", "altavoz", "bocina", "soundbar", "soundlink", "boombox", "soundcore"]),
        (DeviceKind.Gamepad,  ["controller", "gamepad", "dualsense", "dualshock", "joystick", "mando"]),
    ];

    private static readonly char[] Separators = [' ', '-', '_', '(', ')', '[', ']', '/', '.', ','];

    public static DeviceKind FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return DeviceKind.Other;
        var n = name.ToLowerInvariant();
        var tokens = n.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

        foreach (var (kind, words) in Rules)
            foreach (var w in words)
                if (w.Length <= 3 && w.All(char.IsLetterOrDigit) ? tokens.Contains(w) : n.Contains(w))
                    return kind;

        return DeviceKind.Other;
    }

    /// <summary>Si la fuente ya trae un tipo concreto se respeta; si no, se intenta por nombre.</summary>
    public static DeviceKind Resolve(DeviceKind fromProtocol, string? name)
        => fromProtocol != DeviceKind.Other ? fromProtocol : FromName(name);

    /// <summary>
    /// Para HID: el nombre manda cuando es concluyente, porque los teclados gaming exponen también
    /// una colección de mouse (y los receptores de mouse, una de teclado).
    /// </summary>
    public static DeviceKind ResolveNameFirst(DeviceKind fromProtocol, string? name)
    {
        var byName = FromName(name);
        return byName != DeviceKind.Other ? byName : fromProtocol;
    }
}
