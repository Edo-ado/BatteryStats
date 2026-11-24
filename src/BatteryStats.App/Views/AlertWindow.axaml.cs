using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using BatteryStats.App.Tray;
using BatteryStats.Core;

namespace BatteryStats.App.Views;

public partial class AlertWindow : Window
{
    private static readonly TimeSpan VisibleFor = TimeSpan.FromSeconds(7);
    private static readonly IBrush LowBrush = new SolidColorBrush(Color.Parse("#FF4D5E"));
    private static readonly IBrush FullBrush = new SolidColorBrush(Color.Parse("#38BDF8"));

    private readonly DispatcherTimer _timer = new() { Interval = VisibleFor };

    /// <summary>Clic en el aviso: abrir la ventana principal.</summary>
    public event Action? Clicked;

    public AlertWindow()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => { _timer.Stop(); Hide(); };
    }

    public void ShowAlert(BatteryAlert alert)
    {
        (TitleText.Text, MessageText.Text, AccentBar.Background) = alert.Kind switch
        {
            BatteryAlertKind.Low => ("Batería baja", $"{alert.DeviceName} está al {alert.Percent} %.", LowBrush),
            _ => ("Carga completa", $"{alert.DeviceName} ya está cargado.", FullBrush),
        };

        _timer.Stop();
        Opacity = 0;
        TrayPopupPlacement.MoveToCursorScreen(this); // crear en el monitor correcto (escala)
        Show();
        Dispatcher.UIThread.Post(() =>
        {
            TrayPopupPlacement.PlaceNearTray(this, followCursorHorizontally: false);
            Opacity = 1;
            _timer.Start();
        }, DispatcherPriority.Render);
    }

    private void OnClicked(object? sender, PointerPressedEventArgs e)
    {
        _timer.Stop();
        Hide();
        Clicked?.Invoke();
    }
}
