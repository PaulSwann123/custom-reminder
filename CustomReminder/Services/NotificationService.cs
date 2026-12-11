using CustomReminder.Models;
using CustomReminder.Views;
using Microsoft.Windows.AppNotifications;

namespace CustomReminder.Services;

/// <summary>
/// Sends standard Windows toast notifications when the app has package
/// identity (MSIX); when running unpackaged it falls back to the in-app
/// ToastWindow so notifications always work.
/// </summary>
public class NotificationService
{
    private readonly SettingsService _settings;
    private bool _toastsAvailable;

    public NotificationService(SettingsService settings) => _settings = settings;

    public void Initialize()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += OnToastInvoked;
            AppNotificationManager.Default.Register();
            _toastsAvailable = true;
        }
        catch { _toastsAvailable = false; }
    }

    public void Uninitialize()
    {
        if (!_toastsAvailable) return;
        try { AppNotificationManager.Default.Unregister(); } catch { }
    }

    /// <summary>Show a toast for a reminder (used for advance notices and non-intrusive alerts).</summary>
    public void ShowToast(Reminder r, string headline, string? extraLine = null)
    {
        var rendererCustom = _settings.Get("NotificationRenderer", "Custom") == "Custom";
        var custom = App.Licensing.IsPremium && (r.Options.Colours.Enabled ||
            AppearanceService.CustomColours && rendererCustom);
        if (custom)
        {
            ToastWindow.Show(headline, extraLine ?? r.Message, r.CategoryColor, r);
            return;
        }
        // The custom animated popup is the default presentation; Windows system
        // toasts are only used when explicitly chosen and actually available.
        // Anything else falls back to the popup so alerts never vanish silently.
        if ((rendererCustom && r.Options.DesktopPopup) || !_settings.UseWindowsToasts || !_toastsAvailable)
        {
            if (r.Options.DesktopPopup) ToastWindow.Show(headline, extraLine ?? r.Message, r.CategoryColor, r);
            return;
        }

        try
        {
            var line = System.Security.SecurityElement.Escape(extraLine ?? r.Message) ?? "";
            var title = System.Security.SecurityElement.Escape(headline) ?? "";
            var xml = $"""
                <toast>
                  <audio silent="true"/>
                  <visual>
                    <binding template="ToastGeneric">
                      <text>{title}</text>
                      <text>{line}</text>
                    </binding>
                  </visual>
                </toast>
                """;
            var notification = new AppNotification(xml) { Tag = $"reminder-{r.Id}", Group = "custom-reminder" };
            AppNotificationManager.Default.Show(notification);
        }
        catch
        {
            if (r.Options.DesktopPopup) ToastWindow.Show(headline, extraLine ?? r.Message, r.CategoryColor, r);
        }
    }

    private void OnToastInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        // Toast clicked: bring the main window to the front.
        App.MainWindowInstance?.DispatcherQueue.TryEnqueue(() => App.MainWindowInstance.BringToFront());
    }
}
