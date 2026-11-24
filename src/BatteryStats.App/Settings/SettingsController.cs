using Avalonia;
using BatteryStats.App.Theme;
using BatteryStats.App.Tray;
using BatteryStats.Core;
using BatteryStats.Providers.Windows;

namespace BatteryStats.App.Settings;

/// <summary>
/// Punto único para cambiar ajustes: los aplica (registro de inicio, avisos, acento, intervalo), los guarda y avisa
/// con <see cref="Changed"/> para que la bandeja y la pantalla de ajustes muestren siempre lo mismo.
/// </summary>
public sealed class SettingsController(
    Application app,
    SettingsStore store,
    StartupRegistration startup,
    BatteryAlertTracker alerts,
    Action<TimeSpan> applyRefreshInterval)
{
    public static readonly IReadOnlyList<int> RefreshIntervalsSeconds = [30, 60, 120, 300];
    public const int MinThreshold = 5;
    public const int MaxThreshold = 50;

    /// <summary>Se dispara tras cualquier cambio (en el hilo de la interfaz).</summary>
    public event Action? Changed;

    public bool StartWithWindows => startup.IsEnabled();
    public bool BatteryAlerts => store.Current.BatteryAlerts;
    public int LowBatteryThreshold => Math.Clamp(store.Current.LowBatteryThreshold, MinThreshold, MaxThreshold);
    public AccentOption Accent => AccentPalette.Find(store.Current.AccentColor);
    public int RefreshIntervalSeconds => NearestInterval(store.Current.RefreshIntervalSeconds);
    public bool ExperimentalRazer => store.Current.ExperimentalRazer;

    /// <summary>Aplica lo guardado al arrancar (acento, avisos, intervalo; corrige la ruta de inicio si la app se movió).</summary>
    public void ApplyStored()
    {
        startup.RefreshPathIfEnabled();
        ApplyAccent(Accent);
        alerts.NotifyLow = alerts.NotifyFull = BatteryAlerts;
        alerts.LowThreshold = LowBatteryThreshold;
        applyRefreshInterval(TimeSpan.FromSeconds(RefreshIntervalSeconds));
        Providers.Windows.Razer.RazerProvider.Enabled = ExperimentalRazer;
    }

    public void SetExperimentalRazer(bool on)
    {
        if (on == ExperimentalRazer) return;
        store.Current.ExperimentalRazer = on;
        Providers.Windows.Razer.RazerProvider.Enabled = on;
        Save();
    }

    public void SetStartWithWindows(bool on)
    {
        if (on == StartWithWindows) return;
        startup.SetEnabled(on);
        Changed?.Invoke();
    }

    public void SetBatteryAlerts(bool on)
    {
        if (on == BatteryAlerts) return;
        store.Current.BatteryAlerts = on;
        alerts.NotifyLow = alerts.NotifyFull = on;
        Save();
    }

    public void SetLowBatteryThreshold(int percent)
    {
        percent = Math.Clamp(percent, MinThreshold, MaxThreshold);
        if (percent == store.Current.LowBatteryThreshold) return;
        store.Current.LowBatteryThreshold = percent;
        alerts.LowThreshold = percent;
        Save();
    }

    public void SetAccent(AccentOption option)
    {
        if (option == Accent) return;
        store.Current.AccentColor = option.Hex;
        ApplyAccent(option);
        Save();
    }

    public void SetRefreshInterval(int seconds)
    {
        seconds = NearestInterval(seconds);
        if (seconds == store.Current.RefreshIntervalSeconds) return;
        store.Current.RefreshIntervalSeconds = seconds;
        applyRefreshInterval(TimeSpan.FromSeconds(seconds));
        Save();
    }

    private void ApplyAccent(AccentOption option)
    {
        AccentPalette.Apply(app, option);
        TrayIconRenderer.Accent = AccentPalette.Current;
    }

    private void Save()
    {
        store.Save();
        Changed?.Invoke();
    }

    private static int NearestInterval(int seconds) =>
        RefreshIntervalsSeconds.MinBy(s => Math.Abs(s - seconds));
}
