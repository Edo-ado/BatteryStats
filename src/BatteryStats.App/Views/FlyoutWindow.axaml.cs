using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using BatteryStats.App.Tray;

namespace BatteryStats.App.Views;

public partial class FlyoutWindow : Window
{
    private DateTime _hiddenAt = DateTime.MinValue;

    /// <summary>El usuario pidió abrir la ventana principal desde el panel.</summary>
    public event Action? OpenMainRequested;

    public FlyoutWindow()
    {
        InitializeComponent();
        // Se cierra al hacer clic fuera, como los paneles nativos de la bandeja.
        Deactivated += (_, _) => HideFlyout();
    }

    /// <summary>Abre el panel junto a la bandeja; si ya estaba abierto (o se acaba de cerrar con este clic), lo cierra.</summary>
    public void Toggle()
    {
        // Al hacer clic en el icono, el panel pierde el foco y se oculta justo antes de este Toggle:
        // sin esta ventana de tiempo, el mismo clic lo volvería a abrir.
        if (IsVisible || (DateTime.Now - _hiddenAt).TotalMilliseconds < 300)
        {
            HideFlyout();
            return;
        }

        Opacity = 0;   // se muestra invisible para medirlo y colocarlo sin parpadeo
        TrayPopupPlacement.MoveToCursorScreen(this); // crear en el monitor correcto (escala)
        Show();
        Dispatcher.UIThread.Post(() =>
        {
            TrayPopupPlacement.PlaceNearTray(this, followCursorHorizontally: true);
            Opacity = 1;
            Activate();
        }, DispatcherPriority.Render);
    }

    private void HideFlyout()
    {
        if (!IsVisible) return;
        Hide();
        _hiddenAt = DateTime.Now;
    }

    private void OnOpenMain(object? sender, RoutedEventArgs e)
    {
        HideFlyout();
        OpenMainRequested?.Invoke();
    }
}
