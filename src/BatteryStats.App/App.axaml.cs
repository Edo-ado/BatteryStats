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

            // Color de acento guardado: se aplica antes de crear las ventanas.
            var accent = AccentPalette.Find(settings.Current.AccentColor);
            AccentPalette.Apply(this, accent);
            TrayIconRenderer.Accent = AccentPalette.Current;
            var startup = new StartupRegistration();
            startup.RefreshPathIfEnabled(); // si la app cambió de carpeta, el inicio con Windows sigue funcionando

            var vm = new MainViewModel(WindowsProviders.CreateScanner(), settings);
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

            var alerts = new BatteryAlertTracker
            {
                // Acotado: un valor fuera de rango en settings.json haría que no avisara nunca o siempre.
                LowThreshold = Math.Clamp(settings.Current.LowBatteryThreshold, 5, 95),
                NotifyLow = settings.Current.BatteryAlerts,
                NotifyFull = settings.Current.BatteryAlerts,
            };

            _tray = new TrayManager(this,
                // Icono de la app → panel completo; icono de un dispositivo → solo ese dispositivo (se actualiza al abrir).
                onAppIconClick: () => { _deviceFlyout.Hide(); _flyout.Toggle(); },
                onDeviceIconClick: id => { _flyout.Hide(); _deviceFlyout.Toggle(id); },
                showWindow: ShowWindow,
                refresh: () => vm.RefreshCommand.Execute(null),
                exit: () => Exit(desktop),
                toggles:
                [
                    new TrayManager.Toggle("Iniciar con Windows", startup.IsEnabled(), on => startup.SetEnabled(on)),
                    new TrayManager.Toggle("Avisos de batería", settings.Current.BatteryAlerts, on =>
                    {
                        settings.Current.BatteryAlerts = on;
                        settings.Save();
                        alerts.NotifyLow = alerts.NotifyFull = on;
                    }),
                ],
                choices:
                [
                    new TrayManager.Choice("Color de acento",
                        AccentPalette.Options.Select(o => o.Name).ToList(),
                        AccentPalette.Options.ToList().IndexOf(accent),
                        i =>
                        {
                            var option = AccentPalette.Options[i];
                            AccentPalette.Apply(this, option);
                            TrayIconRenderer.Accent = AccentPalette.Current;
                            _tray?.RefreshAppIcon();
                            settings.Current.AccentColor = option.Hex;
                            settings.Save();
                        }),
                ]);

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
