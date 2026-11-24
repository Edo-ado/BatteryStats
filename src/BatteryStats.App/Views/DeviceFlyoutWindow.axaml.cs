using Avalonia.Controls;
using Avalonia.Threading;
using BatteryStats.App.Tray;
using BatteryStats.App.ViewModels;

namespace BatteryStats.App.Views;

/// <summary>
/// Panel de un solo dispositivo. Al abrirse pide un escaneo nuevo y se rellena con el resultado; si el dispositivo
/// desaparece (apagado, desconectado), lo indica. Sin botones: solo información.
/// </summary>
public partial class DeviceFlyoutWindow : Window
{
    private readonly MainViewModel _vm;
    private string? _deviceId;
    private DateTime _hiddenAt = DateTime.MinValue;

    // Constructor sin parámetros requerido por el cargador XAML (no se usa en ejecución).
    public DeviceFlyoutWindow() : this(null!) { }

    public DeviceFlyoutWindow(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        Deactivated += (_, _) => HideFlyout();
        if (vm is not null) vm.Changed += OnDataChanged;
    }

    /// <summary>Abre el panel del dispositivo; un segundo clic en el mismo icono lo cierra.</summary>
    public void Toggle(string deviceId)
    {
        var sameDevice = deviceId == _deviceId;
        if (sameDevice && (IsVisible || (DateTime.Now - _hiddenAt).TotalMilliseconds < 300))
        {
            HideFlyout();
            return;
        }

        _deviceId = deviceId;
        Bind(markUpdating: true);

        Opacity = 0;
        TrayPopupPlacement.MoveToCursorScreen(this); // crear en el monitor correcto (escala)
        Show();
        Dispatcher.UIThread.Post(() =>
        {
            TrayPopupPlacement.PlaceNearTray(this, followCursorHorizontally: true);
            Opacity = 1;
            Activate();
        }, DispatcherPriority.Render);

        // Lectura nueva al abrir: el panel muestra el último dato al instante y se refresca al terminar.
        // Se encola para que, si un escaneo está acabando justo ahora, termine antes (si no, se ignoraría
        // la petición y el panel se quedaría en "Actualizando…").
        Dispatcher.UIThread.Post(() => _vm.RefreshCommand.Execute(null), DispatcherPriority.Background);
    }

    private void OnDataChanged()
    {
        if (IsVisible) Bind(markUpdating: false);
    }

    private void Bind(bool markUpdating)
    {
        var card = _vm.Devices.FirstOrDefault(d => d.Id == _deviceId);
        if (card is not null) DataContext = card;

        // No se mira IsBusy: Changed se emite al terminar el escaneo pero antes de que IsBusy vuelva a false.
        StatusText.Text = markUpdating
            ? "Actualizando…"
            : card is null
                ? "Desconectado"
                : $"Actualizado a las {DateTime.Now:HH:mm:ss}";

        // Tras cambiar el contenido, vuelve a colocar el panel (su alto puede variar).
        if (IsVisible)
            Dispatcher.UIThread.Post(() => TrayPopupPlacement.PlaceNearTray(this, followCursorHorizontally: true),
                DispatcherPriority.Render);
    }

    private void HideFlyout()
    {
        if (!IsVisible) return;
        Hide();
        _hiddenAt = DateTime.Now;
    }
}
