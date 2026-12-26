namespace AsiLiKo.Contracts;

/// <summary>
/// Modüller ve bağımsız pencereler için merkezi bildirim erişim noktası.
/// </summary>
public static class NotificationHub
{
    private static INotificationService? _service;

    public static void Initialize(INotificationService service) => _service = service;

    public static void ShowInfo(string title, string message, int durationMs = 4000)
        => _service?.ShowInfo(title, message, durationMs);

    public static void ShowClickableInfo(string title, string message, Action onClick, int durationMs = 5000)
        => _service?.ShowClickableInfo(title, message, onClick, durationMs);

    public static void ShowDone(string title, string message, Action? onClick = null, int durationMs = 5000)
        => _service?.ShowDone(title, message, onClick, durationMs);

    public static void ShowWarning(string title, string message, int durationMs = 5000)
        => _service?.ShowWarning(title, message, durationMs);

    public static void ShowError(string title, string message, int durationMs = 6000)
        => _service?.ShowError(title, message, durationMs);
}
