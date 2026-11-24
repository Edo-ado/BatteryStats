using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using BatteryStats.App.Settings;
using BatteryStats.App.Theme;
using BatteryStats.App.Tray;
using BatteryStats.App.ViewModels;
using BatteryStats.App.Views;
using BatteryStats.Core;
using BatteryStats.Providers.Windows;

namespace BatteryStats.App;

public partial class App : Application
{
    private TrayManager? _tray;
    private MainWindow? _window;
    private FlyoutWindow? _flyout;
    private DeviceFlyoutWindow? _deviceFlyout;
    private AlertWindow? _alert;
    private bool _exiting;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // La app sigue viva en la bandeja aunque se cierre la ventana.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var settings = new SettingsStore();
            // Historial de batería local (%APPDATA%\BatteryStats\history); se recortan las muestras de más de 30 días.
            // Desarrollo (--demo-history): carpeta temporal con datos de ejemplo; nunca toca el historial real.
            var demoHistory = desktop.Args?.Contains("--demo-history") == true;
            var historyDir = demoHistory
                ? Path.Combine(Path.GetTempPath(), "BatteryStats-demo-history")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryStats", "history");
            var history = new BatteryHistoryStore(historyDir);
            if (!demoHistory) _ = Task.Run(() => history.Prune(DateTimeOffset.Now));
            var vm = new MainViewModel(WindowsProviders.CreateScanner(), settings, history);
            var alerts = new BatteryAlertTracker();

            // Punto único de ajustes (pantalla de ajustes y menú de la bandeja). Aplica lo guardado antes de crear
            // las ventanas: acento, avisos, intervalo y ruta de inicio con Windows.
            var controller = new SettingsController(this, settings, new StartupRegistration(), alerts, vm.SetRefreshInterval);
            controller.ApplyStored();
            vm.Settings = new SettingsViewModel(controller, () => vm.LastResult);

            _window = new MainWindow { DataContext = vm };
            _window.Closing += (_, e) =>
            {
                if (_exiting) return;
                e.Cancel = true;     // cerrar = minimizar a la bandeja
                _window.Hide();
            };

            // Panel compacto (clic en la bandeja) y avisos de batería.
            _flyout = new FlyoutWindow { DataContext = vm };
            _flyout.OpenMainRequested += ShowWindow;
            _deviceFlyout = new DeviceFlyoutWindow(vm);
            _alert = new AlertWindow();
            _alert.Clicked += ShowWindow;

            const string StartupHeader = "Iniciar con Windows";
            const string AlertsHeader = "Avisos de batería";
            const string AccentHeader = "Color de acento";
            int AccentIndex() => AccentPalette.Options.ToList().IndexOf(controller.Accent);

            _tray = new TrayManager(this,
                // Icono de la app → panel completo; icono de un dispositivo → solo ese dispositivo (se actualiza al abrir).
                onAppIconClick: () => { _deviceFlyout.Hide(); _flyout.Toggle(); },
                onDeviceIconClick: id => { _flyout.Hide(); _deviceFlyout.Toggle(id); },
                showWindow: ShowWindow,
                refresh: () => vm.RefreshCommand.Execute(null),
                exit: () => Exit(desktop),
                toggles:
                [
                    new TrayManager.Toggle(StartupHeader, controller.StartWithWindows, controller.SetStartWithWindows),
                    new TrayManager.Toggle(AlertsHeader, controller.BatteryAlerts, controller.SetBatteryAlerts),
                ],
                choices:
                [
                    new TrayManager.Choice(AccentHeader, AccentPalette.Options.Select(o => o.Name).ToList(), AccentIndex(),
                        i => controller.SetAccent(AccentPalette.Options[i])),
                ]);

            // Cualquier cambio de ajustes (desde la pantalla o desde la bandeja) se refleja en los dos sitios.
            controller.Changed += () =>
            {
                _tray.SetToggle(StartupHeader, controller.StartWithWindows);
                _tray.SetToggle(AlertsHeader, controller.BatteryAlerts);
                _tray.SetChoice(AccentHeader, AccentIndex());
                _tray.RefreshAppIcon();
                vm.Settings.Sync();
            };

            vm.Changed += () =>
            {
                _tray.Update(vm.LastDevices, vm.PinnedDevices);
                // Solo hay una ventana de aviso: si llegan varios a la vez, se muestra el más urgente (batería baja).
                var alert = alerts.Evaluate(vm.LastDevices).OrderBy(a => a.Kind).FirstOrDefault();
                if (alert is not null) _alert.ShowAlert(alert);
            };

            // Una segunda instancia pide a esta que muestre la ventana.
            SingleInstance.ShowRequested += () => Dispatcher.UIThread.Post(ShowWindow);

            var demoDevice = desktop.Args?.Contains("--demo-device-popup") == true;
            var demoPopups = demoDevice || desktop.Args?.Contains("--demo-popups") == true;
            var startHidden = demoPopups || desktop.Args?.Contains("--minimized") == true;
            if (!startHidden) _window.Show();

            // Desarrollo: muestra el panel y un aviso de ejemplo tras el primer escaneo, para revisarlos a ojo.
            if (demoPopups)
            {
                void Demo()
                {
                    vm.Changed -= Demo;
                    if (demoDevice)
                    {
                        // Como un clic en el icono del primer dispositivo con batería.
                        var first = vm.Devices.FirstOrDefault(d => d.HasBattery);
                        if (first is not null) _deviceFlyout.Toggle(first.Id);
                        return;
                    }
                    _flyout.Toggle();
                    _alert.ShowAlert(new BatteryAlert(BatteryAlertKind.Low, "demo", "Dispositivo de ejemplo", 15));
                }
                vm.Changed += Demo;
            }

            // Desarrollo: abrir la ficha del primer dispositivo y/o probar un acento sin guardarlo.
            var args = desktop.Args ?? [];
            var accentIdx = Array.IndexOf(args, "--demo-accent");
            if (accentIdx >= 0 && accentIdx + 1 < args.Length && int.TryParse(args[accentIdx + 1], out var n)
                && n >= 0 && n < AccentPalette.Options.Count)
            {
                AccentPalette.Apply(this, AccentPalette.Options[n]);
                TrayIconRenderer.Accent = AccentPalette.Current;
            }
            if (args.Contains("--demo-settings")) vm.OpenSettingsCommand.Execute(null);
            if (demoHistory)
            {
                // 24 h de ejemplo para el primer dispositivo con %: descarga, un hueco (app cerrada) y una carga.
                void Seed()
                {
                    vm.Changed -= Seed;
                    var first = vm.Devices.FirstOrDefault(d => d.HasPercent);
                    if (first is null) return;
                    if (Directory.Exists(historyDir)) Directory.Delete(historyDir, true);
                    var now = DateTimeOffset.Now;
                    var pct = 95;
                    for (var t = now.AddHours(-23); t < now.AddMinutes(-2); t = t.AddMinutes(15))
                    {
                        var hoursAgo = (now - t).TotalHours;
                        if (hoursAgo is < 14 and > 11) continue;                     // hueco: sin datos
                        var charging = hoursAgo is < 5 and > 3;
                        pct = Math.Clamp(charging ? pct + 9 : pct - 1, 5, 100);
                        history.Append(first.Id, new HistorySample(t, pct, charging));
                    }
                    vm.OpenDetailCommand.Execute(first);
                }
                vm.Changed += Seed;
            }
            if (args.Contains("--demo-detail"))
            {
                void Detail()
                {
                    vm.Changed -= Detail;
                    var first = vm.Devices.FirstOrDefault(d => d.HasBattery) ?? vm.Devices.FirstOrDefault();
                    if (first is not null) vm.OpenDetailCommand.Execute(first);
                }
                vm.Changed += Detail;
            }

            vm.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Exit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _exiting = true;
        _tray?.Dispose();
        _flyout?.Close();
        _deviceFlyout?.Close();
        _alert?.Close();
        _window?.Close();
        desktop.Shutdown();
    }
}
