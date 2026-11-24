using Avalonia;
using Avalonia.Controls;
using BatteryStats.Core;

namespace BatteryStats.App.Tray;

/// <summary>
/// Mantiene los iconos de la bandeja: uno fijo de la app (menú y resumen) y uno por cada dispositivo fijado,
/// con su porcentaje dibujado. Se reconcilia tras cada escaneo o cambio de dispositivos fijados.
/// </summary>
public sealed class TrayManager : IDisposable
{
    private const int MaxTooltip = 127; // límite de Shell_NotifyIcon

    private readonly TrayIcons _icons = [];
    private readonly TrayIcon _appIcon;
    private readonly Dictionary<string, (TrayIcon Icon, string Signature)> _deviceIcons = new();
    private readonly Action _showWindow;

    public TrayManager(Application app, Action showWindow, Action refresh, Action exit)
    {
        _showWindow = showWindow;

        var menu = new NativeMenu();
        menu.Items.Add(Item("Abrir BatteryStats", showWindow));
        menu.Items.Add(Item("Actualizar ahora", refresh));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Salir", exit));

        _appIcon = new TrayIcon
        {
            Icon = TrayIconRenderer.RenderApp(),
            ToolTipText = "BatteryStats",
            Menu = menu,
            IsVisible = true,
        };
        _appIcon.Clicked += (_, _) => showWindow();
        _icons.Add(_appIcon);

        TrayIcon.SetIcons(app, _icons);
    }

    public void Update(IReadOnlyList<MergedDevice> allDevices, IReadOnlySet<string> pinned)
    {
        // Un dispositivo fijado que se apaga desaparece de la bandeja y vuelve al reconectarse.
        var devices = allDevices.Where(d => d.IsConnected).ToList();
        _appIcon.ToolTipText = Truncate(BuildSummary(devices));

        var wanted = devices.Where(d => pinned.Contains(d.Id)).ToDictionary(d => d.Id);

        foreach (var id in _deviceIcons.Keys.Except(wanted.Keys).ToList())
        {
            var icon = _deviceIcons[id].Icon;
            icon.IsVisible = false;
            _icons.Remove(icon);
            icon.Dispose();
            _deviceIcons.Remove(id);
        }

        foreach (var (id, d) in wanted)
        {
            // Solo se redibuja si cambió lo que se ve (evita parpadeo en la bandeja).
            var signature = $"{d.Battery?.Percent}|{d.Battery?.RawLevel}|{d.Battery?.Charging}|{d.Name}";
            var tooltip = Truncate(DeviceLine(d));

            if (_deviceIcons.TryGetValue(id, out var existing))
            {
                if (existing.Signature == signature) continue;
                existing.Icon.Icon = TrayIconRenderer.RenderDevice(d.Battery);
                existing.Icon.ToolTipText = tooltip;
                _deviceIcons[id] = (existing.Icon, signature);
            }
            else
            {
                var icon = new TrayIcon
                {
                    Icon = TrayIconRenderer.RenderDevice(d.Battery),
                    ToolTipText = tooltip,
                    IsVisible = true,
                };
                icon.Clicked += (_, _) => _showWindow();
                _icons.Add(icon);
                _deviceIcons[id] = (icon, signature);
            }
        }
    }

    public static string DeviceLine(MergedDevice d)
    {
        var level = d.Battery switch
        {
            { Percent: { } p } => $"{p}%",
            { RawLevel: { } n } => $"nivel {n}",
            _ => "sin datos",
        };
        if (d.Battery is { IsLive: false } b) level += $" ({ViewModels.DeviceCardViewModel.Age(b.Timestamp)})";
        var state = d.Battery?.Charging switch
        {
            ChargingState.Charging => " · cargando",
            ChargingState.Full => " · completa",
            _ => "",
        };
        return $"{d.Name}: {level}{state}";
    }

    private static string BuildSummary(IReadOnlyList<MergedDevice> devices)
    {
        var withBattery = devices.Where(d => d.Battery?.HasAnyLevel == true).ToList();
        if (withBattery.Count == 0) return "BatteryStats\nSin dispositivos con batería";
        return "BatteryStats\n" + string.Join("\n", withBattery.Select(DeviceLine));
    }

    private static string Truncate(string s) => s.Length <= MaxTooltip ? s : s[..(MaxTooltip - 1)] + "…";

    private static NativeMenuItem Item(string header, Action action)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => action();
        return item;
    }

    public void Dispose()
    {
        foreach (var icon in _icons.ToList())
        {
            icon.IsVisible = false;
            icon.Dispose();
        }
        _icons.Clear();
    }
}
