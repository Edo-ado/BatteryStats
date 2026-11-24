using System.Collections.ObjectModel;
using Avalonia.Threading;
using BatteryStats.App.Settings;
using BatteryStats.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatteryStats.App.ViewModels;

public partial class MainViewModel(BatteryScanner scanner, SettingsStore settings, BatteryHistoryStore? history = null)
    : ObservableObject
{
    private readonly BatteryHistoryRecorder? _recorder = history is null ? null : new BatteryHistoryRecorder(history);

    private TimeSpan _refreshInterval = TimeSpan.FromSeconds(60);
    private DispatcherTimer? _timer;

    public ObservableCollection<DeviceCardViewModel> Devices { get; } = [];

    /// <summary>Último resultado completo (lo usa la bandeja).</summary>
    public IReadOnlyList<MergedDevice> LastDevices { get; private set; } = [];

    /// <summary>Último escaneo completo, con datos crudos (para el informe de diagnóstico).</summary>
    public ScanResult? LastResult { get; private set; }

    /// <summary>Pantalla de ajustes (la crea la App, que tiene acceso a la bandeja y al registro).</summary>
    public SettingsViewModel? Settings { get; set; }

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen), nameof(IsListVisible))]
    private bool _isSettingsOpen;

    [RelayCommand]
    private void OpenSettings()
    {
        Settings?.Sync();
        IsSettingsOpen = true;
    }

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    private string? _selectedId;
    [ObservableProperty] private bool _selectedDisconnected;

    public bool IsDetailOpen => SelectedDevice is not null && !IsSettingsOpen;
    public bool IsListVisible => SelectedDevice is null && !IsSettingsOpen;

    [RelayCommand]
    private void OpenDetail(DeviceCardViewModel card)
    {
        _selectedId = card.Id;
        SelectedDisconnected = false;
        SelectedDevice = card;
        LoadHistory();
    }

    // ---- Historial de la ficha ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is24h), nameof(Is7d))]
    private TimeSpan _historyRange = TimeSpan.FromHours(24);

    [ObservableProperty] private IReadOnlyList<HistorySample> _selectedHistory = [];
    [ObservableProperty] private string _historySummary = "";

    public bool Is24h => HistoryRange == TimeSpan.FromHours(24);
    public bool Is7d => HistoryRange == TimeSpan.FromDays(7);

    [RelayCommand]
    private void SetHistoryRange(string range)
    {
        HistoryRange = range == "7d" ? TimeSpan.FromDays(7) : TimeSpan.FromHours(24);
        LoadHistory();
    }

    private void LoadHistory()
    {
        if (history is null || _selectedId is null) { SelectedHistory = []; HistorySummary = ""; return; }
        var samples = history.Load(_selectedId, DateTimeOffset.Now - HistoryRange);
        SelectedHistory = samples;
        HistorySummary = samples.Count == 0
            ? ""
            : $"Mínimo {samples.Min(s => s.Percent)} %  ·  máximo {samples.Max(s => s.Percent)} %  ·  {samples.Count} lecturas";
    }

    [RelayCommand]
    private void CloseDetail()
    {
        _selectedId = null;
        SelectedDevice = null;
    }

    /// <summary>Cambia cada cuánto se escanea (ajuste de la app); se aplica al momento si ya arrancó.</summary>
    public void SetRefreshInterval(TimeSpan interval)
    {
        _refreshInterval = interval;
        if (_timer is not null) _timer.Interval = interval;
    }

    public void Start()
    {
        _ = RefreshAsync();
        _timer = new DispatcherTimer { Interval = _refreshInterval };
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
            LastResult = result;
            // Historial: solo escribe cuando cambia el % o la carga (o cada 15 min); fuera del hilo de la interfaz.
            if (_recorder is not null) await Task.Run(() => _recorder.Observe(result.Devices));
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
                LoadHistory();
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
