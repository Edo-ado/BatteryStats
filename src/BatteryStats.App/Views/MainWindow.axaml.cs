using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using BatteryStats.App.ViewModels;

namespace BatteryStats.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Ajustes y ficha se abren siempre desde arriba (si no, conservan el desplazamiento anterior).
        foreach (var scroll in new[] { SettingsScroll, DetailScroll })
            scroll.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsVisibleProperty && scroll.IsVisible) scroll.ScrollToHome();
            };
    }

    /// <summary>Clic en una tarjeta: abre su ficha, salvo que el clic sea en la casilla o en un botón de la tarjeta.</summary>
    private void OnCardTapped(object? sender, TappedEventArgs e)
    {
        // CheckBox hereda de Button: un solo filtro cubre la casilla y los enlaces al software oficial.
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;

        if (sender is Control { DataContext: DeviceCardViewModel card } && DataContext is MainViewModel vm)
            vm.OpenDetailCommand.Execute(card);
    }
}
