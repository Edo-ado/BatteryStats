using System.Collections.ObjectModel;
using Avalonia.Threading;
using BatteryStats.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatteryStats.App.ViewModels;

public partial class MainViewModel(BatteryScanner scanner) : ObservableObject
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);
    private DispatcherTimer? _timer;

    public ObservableCollection<DeviceCardViewModel> Devices { get; } = [];

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _status = "Buscando dispositivos…";
    [ObservableProperty] private bool _isEmpty;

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
            var visible = result.Devices
                .Where(d => d.Kind != DeviceKind.Other || d.Battery is not null)
                .Select(d => new DeviceCardViewModel(d))
                .ToList();

            Devices.Clear();
            foreach (var d in visible) Devices.Add(d);

            IsEmpty = Devices.Count == 0;
            var failed = result.Runs.Count(r => r.Error is not null);
            Status = $"{Devices.Count} dispositivos  ·  actualizado {DateTime.Now:HH:mm}"
                     + (failed > 0 ? $"  ·  {failed} fuente(s) con error" : "");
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
}
