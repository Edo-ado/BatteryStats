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
    private readonly Action<string> _onDeviceIconClick;
    private readonly Dictionary<string, Action<bool>> _toggleSetters = new();
    private readonly Dictionary<string, Action<int>> _choiceSetters = new();

    /// <summary>Opción con casilla del menú: estado inicial y qué hacer al cambiarla.</summary>
    public sealed record Toggle(string Header, bool IsChecked, Action<bool> OnChanged);

    /// <summary>Submenú de opción única (p. ej. "Color de acento").</summary>
    public sealed record Choice(string Header, IReadOnlyList<string> Options, int Selected, Action<int> OnSelected);

    /// <param name="onAppIconClick">Clic en el icono de la app: panel con todos los dispositivos.</param>
    /// <param name="onDeviceIconClick">Clic en el icono de un dispositivo fijado (recibe su Id): panel de ese dispositivo.</param>
    public TrayManager(Application app, Action onAppIconClick, Action<string> onDeviceIconClick,
        Action showWindow, Action refresh, Action exit, IEnumerable<Toggle> toggles, IEnumerable<Choice> choices)
    {
        _onDeviceIconClick = onDeviceIconClick;

        var menu = new NativeMenu();
        menu.Items.Add(Item("Abrir BatteryStats", showWindow));
        menu.Items.Add(Item("Actualizar ahora", refresh));
        menu.Items.Add(new NativeMenuItemSeparator());
        foreach (var c in choices) menu.Items.Add(ChoiceItem(c, _choiceSetters));
        foreach (var t in toggles) menu.Items.Add(CheckItem(t, _toggleSetters));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Salir", exit));

        _appIcon = new TrayIcon
        {
            Icon = TrayIconRenderer.RenderApp(),
            ToolTipText = "BatteryStats",
            Menu = menu,
            IsVisible = true,
        };
        _appIcon.Clicked += (_, _) => onAppIconClick();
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
                var deviceId = id;
                icon.Clicked += (_, _) => _onDeviceIconClick(deviceId);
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

    /// <summary>Redibuja el icono de la app (p. ej. al cambiar el color de acento).</summary>
    public void RefreshAppIcon() => _appIcon.Icon = TrayIconRenderer.RenderApp();

    /// <summary>Refleja en el menú un cambio hecho desde fuera (p. ej. la pantalla de ajustes).</summary>
    public void SetToggle(string header, bool isChecked)
    {
        if (_toggleSetters.TryGetValue(header, out var set)) set(isChecked);
    }

    public void SetChoice(string header, int selected)
    {
        if (_choiceSetters.TryGetValue(header, out var set)) set(selected);
    }

    private static NativeMenuItem ChoiceItem(Choice c, Dictionary<string, Action<int>> setters)
    {
        var sub = new NativeMenu();
        var items = new List<NativeMenuItem>();
        for (var i = 0; i < c.Options.Count; i++)
        {
            var index = i;
            var item = new NativeMenuItem(c.Options[i]) { ToggleType = NativeMenuItemToggleType.Radio, IsChecked = i == c.Selected };
            item.Click += (_, _) =>
            {
                for (var j = 0; j < items.Count; j++) items[j].IsChecked = j == index;
                c.OnSelected(index);
            };
            items.Add(item);
            sub.Items.Add(item);
        }
        setters[c.Header] = selected =>
        {
            for (var j = 0; j < items.Count; j++) items[j].IsChecked = j == selected;
        };
        return new NativeMenuItem(c.Header) { Menu = sub };
    }

    private static NativeMenuItem CheckItem(Toggle t, Dictionary<string, Action<bool>> setters)
    {
        // El estado vive aquí y no en item.IsChecked: así no importa si el menú nativo ya invirtió la casilla por
        // su cuenta antes de Click (si se leyera item.IsChecked, se invertiría dos veces).
        var state = t.IsChecked;
        var item = new NativeMenuItem(t.Header) { ToggleType = NativeMenuItemToggleType.CheckBox, IsChecked = state };
        item.Click += (_, _) =>
        {
            state = !state;
            item.IsChecked = state;
            t.OnChanged(state);
        };
        setters[t.Header] = value =>
        {
            state = value;
            item.IsChecked = value;
        };
        return item;
    }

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
