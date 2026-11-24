using System.Diagnostics;
using Avalonia.Media;
using BatteryStats.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatteryStats.App.ViewModels;

public sealed partial class DeviceCardViewModel : ObservableObject
{
    private readonly MergedDevice device;
    private readonly Action<string, bool> _onPinnedChanged;

    public DeviceCardViewModel(MergedDevice device, bool isPinned, Action<string, bool> onPinnedChanged)
    {
        this.device = device;
        _isPinned = isPinned;
        _onPinnedChanged = onPinnedChanged;
        Software = device.Brand.Brand?.Software.Select(s => new SoftwareLinkViewModel(s)).ToList() ?? [];
    }

    /// <summary>Mostrar este dispositivo como icono propio en la bandeja del sistema.</summary>
    [ObservableProperty] private bool _isPinned;

    partial void OnIsPinnedChanged(bool value) => _onPinnedChanged(device.Id, value);

    private static readonly IBrush High = new SolidColorBrush(Color.Parse("#2BD97C"));
    private static readonly IBrush Medium = new SolidColorBrush(Color.Parse("#F5B83D"));
    private static readonly IBrush Low = new SolidColorBrush(Color.Parse("#FF4D5E"));
    private static readonly IBrush None = new SolidColorBrush(Color.Parse("#3A4253"));
    private static readonly IBrush Neutral = new SolidColorBrush(Color.Parse("#E8EBF1"));

    public string Id => device.Id;
    public string Name => device.Name;

    /// <summary>Icono lineal del tipo (ver Theme/DeviceIcons).</summary>
    public Geometry KindIcon => Theme.DeviceIcons.For(device.Kind);

    // ---- Vista de detalle: solo datos útiles y verificables, nada inventado ----

    public string KindText => device.Kind switch
    {
        DeviceKind.Mouse => "Mouse",
        DeviceKind.Keyboard => "Teclado",
        DeviceKind.Headset => "Auriculares",
        DeviceKind.Speaker => "Parlante",
        DeviceKind.Gamepad => "Control",
        _ => "Otro",
    };

    public string BrandDetail => device.Brand.Category == BrandCategory.Known
        ? $"{device.Brand.Brand!.Name}  ·  por {ReasonText(device.Brand.Reason)}"
        : $"{BrandLabel}  ·  {ReasonText(device.Brand.Reason)}";

    /// <summary>"Nombre / fabricante" → "nombre / fabricante"; las siglas ("VID USB…") se dejan tal cual.</summary>
    private static string ReasonText(string reason) =>
        reason.Length > 1 && char.IsUpper(reason[0]) && char.IsLower(reason[1])
            ? char.ToLowerInvariant(reason[0]) + reason[1..]
            : reason;

    public string VidPidText => device.VendorId is { } vid
        ? $"{vid:X4}:{device.ProductId:X4}" + (device.VendorIdSource == VendorIdSource.BluetoothSig ? "  (Bluetooth SIG)" : "")
        : "—";

    public string BluetoothAddressText => device.Sources.Select(s => s.BluetoothAddress).FirstOrDefault(a => a is not null)
        is { } a ? string.Join(":", Enumerable.Range(0, 6).Select(i => a.Substring(i * 2, 2))) : "—";

    public bool HasBluetoothAddress => BluetoothAddressText != "—";

    public string BatterySourceText => device.Battery?.Source ?? "Ninguna";

    public string LastReadText => device.Battery is { } b
        ? (b.IsLive ? b.Timestamp.ToString("HH:mm:ss") : $"{b.Timestamp:HH:mm:ss}  ({Age(b.Timestamp)})")
        : "—";

    public string ChargingDetail => device.Battery?.Charging switch
    {
        ChargingState.Charging => "Cargando",
        ChargingState.Full => "Carga completa",
        ChargingState.Discharging => "Sin cargar",
        _ => "Desconocido",
    };

    /// <summary>Qué proveedores vieron el dispositivo (útil para saber por qué se muestra así).</summary>
    public string SourcesText => string.Join(", ", device.Sources.Select(s => s.ProviderName).Distinct());

    public string KindLabel => device.Kind switch
    {
        DeviceKind.Mouse => "MOUSE",
        DeviceKind.Keyboard => "TECLADO",
        DeviceKind.Headset => "AURICULARES",
        DeviceKind.Speaker => "PARLANTE",
        DeviceKind.Gamepad => "CONTROL",
        _ => "DISPOSITIVO",
    };

    public string TransportLabel => device.Transport switch
    {
        Transport.BluetoothLE => "Bluetooth LE",
        Transport.BluetoothClassic => "Bluetooth",
        Transport.Usb => "USB / 2.4 GHz",
        _ => "",
    };

    public string BrandLabel => device.Brand.Category switch
    {
        BrandCategory.Known => device.Brand.Brand!.Name,
        BrandCategory.Generic => device.Brand.ChipVendor is { } chip ? $"Genérico  ·  chip {chip}" : "Genérico",
        _ => "Marca no reconocida",
    };

    public bool IsGeneric => device.Brand.Category != BrandCategory.Known;

    /// <summary>Hay algún dato de nivel: % real o nivel crudo del dispositivo.</summary>
    public bool HasBattery => device.Battery?.HasAnyLevel == true;
    public bool NoBattery => !HasBattery;
    /// <summary>La barra solo se dibuja con un % real; un nivel crudo no se convierte en barra.</summary>
    public bool HasPercent => device.Battery?.Percent is not null;
    public double BatteryValue => device.Battery?.Percent ?? 0;

    public string BatteryText => device.Battery switch
    {
        { Percent: { } p } => $"{p}%",
        { RawLevel: { } level } => $"Nivel {level}",
        _ => "—",
    };

    public string ChargingText
    {
        get
        {
            var state = device.Battery?.Charging switch
            {
                ChargingState.Charging => "Cargando",
                ChargingState.Full => "Carga completa",
                ChargingState.Discharging => device.Battery.IsLive ? "En uso" : "Sin cable",
                _ => "",
            };
            // Dato no leído al escanear (último recibido): se indica su antigüedad.
            if (device.Battery is { IsLive: false } b)
                state = string.IsNullOrEmpty(state) ? Age(b.Timestamp) : $"{state}  ·  {Age(b.Timestamp)}";
            return state;
        }
    }

    public bool IsCharging => device.Battery?.Charging is ChargingState.Charging;

    public IBrush BatteryBrush => device.Battery switch
    {
        { Percent: >= 50 } => High,
        { Percent: >= 20 } => Medium,
        { Percent: not null } => Low,
        { RawLevel: not null } => Neutral,
        _ => None,
    };

    public string NoBatteryText => device.Hint
        ?? (device.Transport == Transport.Usb ? "Batería no disponible para este receptor" : "Batería no disponible");

    /// <summary>Pista bajo un dato no en vivo (p. ej. cómo actualizar el estado del SADES).</summary>
    public string? HintText => device.Battery is { IsLive: false } ? device.Hint : null;
    public bool HasHint => HintText is not null;

    public static string Age(DateTimeOffset when)
    {
        var ago = DateTimeOffset.Now - when;
        return ago.TotalMinutes < 1 ? "hace un momento"
            : ago.TotalHours < 1 ? $"hace {(int)ago.TotalMinutes} min"
            : ago.TotalDays < 1 ? $"hace {(int)ago.TotalHours} h"
            : $"hace {(int)ago.TotalDays} d";
    }

    public IReadOnlyList<SoftwareLinkViewModel> Software { get; }

    public bool HasSoftware => Software.Count > 0;
}

public sealed partial class SoftwareLinkViewModel(SoftwareLink link)
{
    public string Label => link.Name;

    [RelayCommand]
    private void Open()
    {
        try { Process.Start(new ProcessStartInfo(link.Url) { UseShellExecute = true }); }
        catch { /* sin navegador predeterminado: no hacer nada */ }
    }
}
