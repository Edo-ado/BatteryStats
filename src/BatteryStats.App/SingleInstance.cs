namespace BatteryStats.App;

/// <summary>
/// Garantiza una sola instancia por usuario. Si ya hay una corriendo, le avisa (evento con nombre)
/// para que muestre su ventana, y la nueva termina.
/// </summary>
internal static class SingleInstance
{
    private const string MutexName = @"Local\BatteryStats.SingleInstance";
    private const string EventName = @"Local\BatteryStats.Show";

    private static Mutex? _mutex;
    private static EventWaitHandle? _showEvent;

    public static event Action? ShowRequested;

    /// <summary>true si esta es la primera instancia; false si ya había otra (y ya se le pidió mostrarse).</summary>
    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(EventName);
                ev.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            return false;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne()) ShowRequested?.Invoke();
        })
        { IsBackground = true, Name = "SingleInstanceListener" };
        listener.Start();
        return true;
    }
}
