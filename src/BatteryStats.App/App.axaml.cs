using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BatteryStats.App.ViewModels;
using BatteryStats.App.Views;
using BatteryStats.Providers.Windows;

namespace BatteryStats.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel(WindowsProviders.CreateScanner());
            desktop.MainWindow = new MainWindow { DataContext = vm };
            vm.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
