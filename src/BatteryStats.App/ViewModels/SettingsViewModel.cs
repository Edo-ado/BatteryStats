using System.Diagnostics;
using Avalonia.Media;
using BatteryStats.App.Settings;
using BatteryStats.App.Theme;
using BatteryStats.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatteryStats.App.ViewModels;

public sealed record IntervalOption(string Label, int Seconds);

public sealed partial class AccentChoiceViewModel(AccentOption option, Action<AccentOption> select) : ObservableObject
{
    public AccentOption Option => option;
    public string Name => option.Name;
    public IBrush Brush { get; } = new SolidColorBrush(Color.Parse(option.Hex));
    [ObservableProperty] private bool _isSelected;

    [RelayCommand]
    private void Select() => select(option);
}

/// <summary>
/// Pantalla de ajustes. Cada cambio va al <see cref="SettingsController"/>, que lo aplica, lo guarda y avisa a la
/// bandeja; y al revés, <see cref="Sync"/> refleja aquí lo que se cambie desde el menú de la bandeja.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsController _controller;
    private readonly Func<ScanResult?> _lastResult;
    private bool _syncing;

    public SettingsViewModel(SettingsController controller, Func<ScanResult?> lastResult)
    {
        _controller = controller;
        _lastResult = lastResult;
        Intervals = SettingsController.RefreshIntervalsSeconds
            .Select(s => new IntervalOption(s < 60 ? $"{s} segundos" : s == 60 ? "1 minuto" : $"{s / 60} minutos", s))
            .ToList();
        Accents = AccentPalette.Options.Select(o => new AccentChoiceViewModel(o, controller.SetAccent)).ToList();
        Sync();
    }

    public IReadOnlyList<IntervalOption> Intervals { get; }
    public IReadOnlyList<AccentChoiceViewModel> Accents { get; }
    public double MinThreshold => SettingsController.MinThreshold;
    public double MaxThreshold => SettingsController.MaxThreshold;
    public string Version { get; } = "Versión " + (typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "?");

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _batteryAlerts;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LowThresholdText))] private double _lowThreshold;
    [ObservableProperty] private IntervalOption? _selectedInterval;
    [ObservableProperty] private string? _exportStatus;
    [ObservableProperty] private bool _experimentalRazer;

    public string LowThresholdText => $"{(int)Math.Round(LowThreshold)} %";

    partial void OnStartWithWindowsChanged(bool value) { if (!_syncing) _controller.SetStartWithWindows(value); }
    partial void OnBatteryAlertsChanged(bool value) { if (!_syncing) _controller.SetBatteryAlerts(value); }
    partial void OnLowThresholdChanged(double value) { if (!_syncing) _controller.SetLowBatteryThreshold((int)Math.Round(value)); }
    partial void OnSelectedIntervalChanged(IntervalOption? value) { if (!_syncing && value is not null) _controller.SetRefreshInterval(value.Seconds); }
    partial void OnExperimentalRazerChanged(bool value) { if (!_syncing) _controller.SetExperimentalRazer(value); }

    /// <summary>Copia el estado actual del controlador sin volver a disparar cambios.</summary>
    public void Sync()
    {
        _syncing = true;
        try
        {
            StartWithWindows = _controller.StartWithWindows;
            BatteryAlerts = _controller.BatteryAlerts;
            LowThreshold = _controller.LowBatteryThreshold;
            SelectedInterval = Intervals.First(i => i.Seconds == _controller.RefreshIntervalSeconds);
            foreach (var a in Accents) a.IsSelected = a.Option == _controller.Accent;
            ExperimentalRazer = _controller.ExperimentalRazer;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Guarda el informe en Documentos\BatteryStats y lo muestra en el Explorador.</summary>
    [RelayCommand]
    private void ExportDiagnostics()
    {
        if (_lastResult() is not { } result)
        {
            ExportStatus = "Todavía no hay un escaneo terminado.";
            return;
        }

        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BatteryStats");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            var version = typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "?";
            File.WriteAllText(file, DiagnosticReport.Build(result, version, Environment.OSVersion.ToString(), DateTimeOffset.Now));
            ExportStatus = $"Guardado en {file}";
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ExportStatus = $"No se pudo guardar: {ex.Message}";
        }
    }
}
