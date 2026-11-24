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

    public string Name => device.Name;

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

    public bool HasBattery => device.Battery?.Percent is not null;
    public bool NoBattery => !HasBattery;
    public double BatteryValue => device.Battery?.Percent ?? 0;
    public string BatteryText => device.Battery?.Percent is { } p ? $"{p}%" : "—";

    public string ChargingText => device.Battery?.Charging switch
    {
        ChargingState.Charging => "Cargando",
        ChargingState.Full => "Carga completa",
        ChargingState.Discharging => "En uso",
        _ => "",
    };

    public bool IsCharging => device.Battery?.Charging is ChargingState.Charging;

    public IBrush BatteryBrush => device.Battery?.Percent switch
    {
        null => None,
        >= 50 => High,
        >= 20 => Medium,
        _ => Low,
    };

    public string NoBatteryText => device.Transport == Transport.Usb
        ? "Batería no disponible para este receptor"
        : "Batería no disponible";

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
