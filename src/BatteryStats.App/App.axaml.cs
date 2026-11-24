using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using BatteryStats.App.Settings;
using BatteryStats.App.Tray;
using BatteryStats.App.ViewModels;
using BatteryStats.App.Views;
using BatteryStats.Providers.Windows;

namespace BatteryStats.App;

public partial class App : Application
{
    private TrayManager? _tray;
    private MainWindow? _window;
    private bool _exiting;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // La app sigue viva en la bandeja aunque se cierre la ventana.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var vm = new MainViewModel(WindowsProviders.CreateScanner(), new SettingsStore());
            _window = new MainWindow { DataContext = vm };
            _window.Closing += (_, e) =>
            {
                if (_exiting) return;
                e.Cancel = true;     // cerrar = minimizar a la bandeja
                _window.Hide();
            };

            _tray = new TrayManager(this,
                showWindow: ShowWindow,
                refresh: () => vm.RefreshCommand.Execute(null),
                exit: () => Exit(desktop));
            vm.Changed += () => _tray.Update(vm.LastDevices, vm.PinnedDevices);

            // Una segunda instancia pide a esta que muestre la ventana.
            SingleInstance.ShowRequested += () => Dispatcher.UIThread.Post(ShowWindow);

            var startHidden = desktop.Args?.Contains("--minimized") == true;
            if (!startHidden) _window.Show();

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
        _window?.Close();
        desktop.Shutdown();
    }
}
