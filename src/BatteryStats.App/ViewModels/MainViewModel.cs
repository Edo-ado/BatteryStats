using System.Collections.ObjectModel;
using Avalonia.Threading;
using BatteryStats.App.Settings;
using BatteryStats.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatteryStats.App.ViewModels;

public partial class MainViewModel(BatteryScanner scanner, SettingsStore settings) : ObservableObject
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);
    private DispatcherTimer? _timer;

    public ObservableCollection<DeviceCardViewModel> Devices { get; } = [];

    /// <summary>Último resultado completo (lo usa la bandeja).</summary>
    public IReadOnlyList<MergedDevice> LastDevices { get; private set; } = [];

    public IReadOnlySet<string> PinnedDevices => settings.Current.PinnedDevices;

    /// <summary>Se dispara tras cada escaneo y cada vez que se fija/desfija un dispositivo.</summary>
    public event Action? Changed;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _status = "Buscando dispositivos…";
    [ObservableProperty] private bool _isEmpty;

    /// <summary>Dispositivo abierto en la vista de detalle (null = lista).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen), nameof(IsListVisible))]
    private DeviceCardViewModel? _selectedDevice;

    private string? _selectedId;
    [ObservableProperty] private bool _selectedDisconnected;

    public bool IsDetailOpen => SelectedDevice is not null;
    public bool IsListVisible => SelectedDevice is null;

    [RelayCommand]
    private void OpenDetail(DeviceCardViewModel card)
    {
        _selectedId = card.Id;
        SelectedDisconnected = false;
        SelectedDevice = card;
    }

    [RelayCommand]
    private void CloseDetail()
    {
        _selectedId = null;
        SelectedDevice = null;
    }

    public void Start()
    {
        _ = RefreshAsync();
        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var result = await Task.Run(() => scanner.ScanAsync());
            LastDevices = result.Devices;
            ApplyInitialPins(result.Devices);

            var visible = result.Devices
                .Where(d => d.IsConnected && (d.Kind != DeviceKind.Other || d.Battery is not null))
                .Select(d => new DeviceCardViewModel(d, settings.Current.PinnedDevices.Contains(d.Id), SetPinned))
                .ToList();

            Devices.Clear();
            foreach (var d in visible) Devices.Add(d);

            // La ficha abierta sigue al dispositivo tras cada escaneo; si ya no está, se avisa en la propia ficha.
            if (_selectedId is not null)
            {
                var again = visible.FirstOrDefault(d => d.Id == _selectedId);
                SelectedDisconnected = again is null;
                if (again is not null) SelectedDevice = again;
            }

            IsEmpty = Devices.Count == 0;
            var failed = result.Runs.Count(r => r.Error is not null);
            Status = $"{Devices.Count} conectados  ·  actualizado {DateTime.Now:HH:mm}"
                     + (failed > 0 ? $"  ·  {failed} fuente(s) con error" : "");
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Status = $"Error al escanear: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>La primera vez se fijan en la bandeja todos los dispositivos que informan batería.</summary>
    private void ApplyInitialPins(IReadOnlyList<MergedDevice> devices)
    {
        if (settings.Current.InitialPinDone) return;
        var withBattery = devices.Where(d => d.IsConnected && d.Battery?.Percent is not null).ToList();
        if (withBattery.Count == 0) return;

        foreach (var d in withBattery) settings.Current.PinnedDevices.Add(d.Id);
        settings.Current.InitialPinDone = true;
        settings.Save();
    }

    private void SetPinned(string id, bool pinned)
    {
        var changed = pinned ? settings.Current.PinnedDevices.Add(id) : settings.Current.PinnedDevices.Remove(id);
        if (!changed) return;
        settings.Save();
        Changed?.Invoke();
    }
}
