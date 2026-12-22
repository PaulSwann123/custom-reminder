using CustomReminder.Models;
using CustomReminder.Services;
using CustomReminder.Views;
using Microsoft.UI.Xaml;

namespace CustomReminder;

public partial class App : Application
{
    private static EventWaitHandle? _showRequest;
    private static RegisteredWaitHandle? _showRegistration;

    public new static App Current => (App)Application.Current;

    public static DatabaseService Database { get; private set; } = null!;
    public static SettingsService Settings { get; private set; } = null!;
    public static SchedulerService Scheduler { get; private set; } = null!;
    public static AudioService Audio { get; private set; } = null!;
    public static NotificationService Notifications { get; private set; } = null!;
    public static BackupService Backup { get; private set; } = null!;
    public static StartupService Startup { get; private set; } = null!;
    public static LicensingService Licensing { get; private set; } = null!;
    public static FocusService Focus { get; private set; } = null!;
    public static bool IsLocked { get; set; }
    public static bool IsTestMode { get; private set; }

    public static MainWindow? MainWindowInstance { get; private set; }

    private readonly Dictionary<int, AlarmWindow> _openAlarms = new();

    public void HideAuxiliaryWindows()
    {
        foreach (var alarm in _openAlarms.Values) alarm.AppWindow.Hide();
        StickyNoteWindow.SetVisible(false);
    }
    public void ShowAuxiliaryWindows()
    {
        foreach (var alarm in _openAlarms.Values) alarm.AppWindow.Show();
        StickyNoteWindow.SetVisible(true);
    }
    public void CloseAuxiliaryWindows()
    {
        foreach (var alarm in _openAlarms.Values.ToList()) alarm.CloseForMaintenance();
        StickyNoteWindow.CloseAll();
    }
    public void CloseAlarm(int id) { if (_openAlarms.TryGetValue(id, out var alarm)) alarm.CloseForMaintenance(); }

    public static bool HasPackageIdentity
    {
        get
        {
            try
            {
                _ = Windows.ApplicationModel.Package.Current.Id.FamilyName;
                return true;
            }
            catch { return false; }
        }
    }

    public App()
    {
        this.InitializeComponent();
        UnhandledException += (_, e) =>
        {
            ReportError("Application", e.Exception);
            // Unknown UI exceptions are logged, not hidden by pretending execution is safe.
        };
    }

    /// <summary>Debug tracing for crash bisection; no-op in Release.</summary>
    public static void Trace(string msg)
    {
#if DEBUG
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CustomReminder");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "trace.log"), $"{DateTime.Now:HH:mm:ss.fff} {msg}\n");
        }
        catch { }
#endif
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Single-instance ownership is decided in Program.Main before the XAML runtime starts.
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\CustomReminder.Show");

        var dataFolder = HasPackageIdentity ? Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "Data") : null;
#if DEBUG
        dataFolder = Environment.GetEnvironmentVariable("CUSTOM_REMINDER_TEST_DATA") ?? dataFolder;
        IsTestMode = Environment.GetEnvironmentVariable("CUSTOM_REMINDER_TEST_DATA") is not null;
#endif
        Database = new DatabaseService(dataFolder);
        Settings = new SettingsService(Database);
        Audio = new AudioService(Settings);
        Notifications = new NotificationService(Settings);
        Backup = new BackupService(Database);
        Startup = new StartupService();
        Licensing = new LicensingService(Settings);
        Scheduler = new SchedulerService(Database, Settings);
        Focus = new FocusService();

        Scheduler.AlarmDue += OnAlarmDue; // (reminder, occurrence, fromSnooze)
        Scheduler.AdvanceNotice += OnAdvanceNotice;
        Scheduler.MissedOccurrences += OnMissedOccurrences;
        Scheduler.RemindersChanged += () =>
            MainWindowInstance?.DispatcherQueue.TryEnqueue(() => MainWindowInstance?.RefreshCurrentPage());

        Notifications.Initialize();
        ApplyAccentColor();

        // Background startup (Windows sign-in): create the window but never
        // activate it — activating-then-hiding flashed the window on screen.
        if (Environment.GetCommandLineArgs().Contains("--background")) EnsureMainWindow();
        else ShowMainWindow();
        _showRegistration = ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) =>
            MainWindowInstance?.DispatcherQueue.TryEnqueue(() => MainWindowInstance?.BringToFront()), null, Timeout.Infinite, false);
        Licensing.Changed += () => MainWindowInstance?.DispatcherQueue.TryEnqueue(() => {
            ApplyAccentColor(); MainWindowInstance?.SetPremiumNavText(); MainWindowInstance?.RefreshCurrentPage();
        });
        RequestLicenseRefresh(force: true);
        // Slow background re-verification so subscriptions started, renewed,
        // cancelled or expired outside the app are picked up in long sessions.
        _licenseRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _licenseRefreshTimer.Tick += (_, _) => RequestLicenseRefresh(force: true);
        _licenseRefreshTimer.Start();
        Scheduler.Start();
#if DEBUG
        if (Environment.GetCommandLineArgs().Contains("--test-toast"))
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                Notifications.ShowToast(new(), "Countdown complete", "Your countdown has finished."));
#endif
    }

    private DispatcherTimer? _licenseRefreshTimer;
    private DateTime _lastLicenseRefresh = DateTime.MinValue;

    /// <summary>
    /// Re-verify the subscription with the Store. Throttled to once per 5
    /// minutes unless forced, so window focus never spams the Store APIs.
    /// </summary>
    public void RequestLicenseRefresh(bool force = false)
    {
        if (!force && DateTime.UtcNow - _lastLicenseRefresh < TimeSpan.FromMinutes(5)) return;
        _lastLicenseRefresh = DateTime.UtcNow;
        _ = Licensing.RefreshAsync();
    }

    private void EnsureMainWindow()
    {
        if (MainWindowInstance is not null) return;
        MainWindowInstance = new MainWindow();
        MainWindowInstance.Closed += (_, _) =>
        {
            MainWindowInstance = null;
            if (!IsShuttingDown && !Settings.CloseToTray) ShutdownApp();
        };
        // When the user returns to the app (e.g. right after subscribing
        // on the Store website), re-verify so Premium appears promptly.
        MainWindowInstance.Activated += (_, _) => RequestLicenseRefresh();
    }

    private void ShowMainWindow()
    {
        EnsureMainWindow();
        MainWindowInstance!.Activate();
        MainWindowInstance.BringToFront();
    }

    public static bool IsShuttingDown { get; private set; }

    public void ShutdownApp()
    {
        if (IsShuttingDown) return;
        IsShuttingDown = true;
        _showRegistration?.Unregister(null);
        _showRequest?.Dispose();
        // Close windows before disposing services so UI teardown never
        // touches a disposed database or settings object.
        try { CloseAuxiliaryWindows(); } catch { }
        try { MainWindowInstance?.Close(); } catch { }
        Focus.Dispose();
        Notifications.Uninitialize();
        Scheduler.Dispose();
        Audio.Dispose();
        Database.Dispose();
        Environment.Exit(0);
    }

    // ---------- Alarm dispatch ----------

    private void OnAlarmDue(Reminder r, DateTime occurrence, bool fromSnooze)
    {
        if (IsLocked)
        {
            Notifications.ShowToast(new(), "Custom Reminder", "A reminder is waiting. Unlock the app to view it.");
            return;
        }
        // Runtime enforcement preserves saved configuration without executing paid features on Free.
        if (!Licensing.IsPremium)
        {
            r = r.Copy(); r.SoundPath = null; r.UseTts = false; r.FullScreenNotification = false;
            r.RequiresAcknowledgement = false; r.IsMedication = false; r.Options.GradualVolume = false;
        }
        // Full-screen / persistent / medication alarms get the alarm window;
        // everything else gets a toast + a single sound play.
        if (r.FullScreenNotification || r.RequiresAcknowledgement || r.IsMedication)
        {
            OpenAlarmWindow(r, occurrence);
        }
        else
        {
            Notifications.ShowToast(r, r.Title, r.Message);
            _ = PlayStandardAsync(r);
            Scheduler.Acknowledge(r, occurrence);
        }
    }

    private static async Task PlayStandardAsync(Reminder r)
    {
        using var audio = new AudioService(Settings);
        await audio.PlayOnceAsync(r);
        if (r.UseTts) await audio.SpeakAsync(string.IsNullOrWhiteSpace(r.TtsText) ? $"{r.Title}. {r.Message}" : r.TtsText, r);
        await audio.WaitForEndAsync();
    }

    public static void ReportError(string operation, Exception error)
    {
        try
        {
            var folder = Database?.DataFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CustomReminder");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "diagnostics.log");
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", true);
            File.AppendAllText(path, $"{DateTime.UtcNow:o} {operation}: {error.GetType().Name} (0x{error.HResult:X8})\n");
#if DEBUG
            File.AppendAllText(path, error + "\n---\n");
#endif
#if DEBUG
            if (IsTestMode) File.AppendAllText(Path.Combine(folder, "test-errors.log"), error + "\n");
#endif
        }
        catch { }
    }

    private void OnAdvanceNotice(Reminder r, int minutesBefore)
    {
        if (IsLocked) { Notifications.ShowToast(new(), "Custom Reminder", "An upcoming reminder is waiting."); return; }
        if (minutesBefore == -1)
        {
            if (Licensing.IsPremium) Notifications.ShowToast(r, $"Refill reminder: {r.MedicationName}", "Your selected refill date has arrived.");
            return;
        }
        var when = minutesBefore >= 60 && minutesBefore % 60 == 0
            ? $"{minutesBefore / 60}h"
            : $"{minutesBefore}m";
        Notifications.ShowToast(r, $"Upcoming: {r.Title}", $"Due in {when} — {r.NextTrigger:t}");
    }

    private void OnMissedOccurrences(int count)
    {
        var msg = count == 1 ? "1 reminder was missed" : $"{count} reminders were missed";
        ToastWindow.Show(msg, "Check the History page for details.");
    }

    private void OpenAlarmWindow(Reminder r, DateTime occurrence)
    {
        if (_openAlarms.TryGetValue(r.Id, out var existing))
        {
            try { existing.Activate(); return; }
            catch { _openAlarms.Remove(r.Id); }
        }
        var win = new AlarmWindow(r, occurrence);
        _openAlarms[r.Id] = win;
        win.Closed += (_, _) =>
        {
            _openAlarms.Remove(r.Id);
            Scheduler.CloseAlarmWindow(r.Id);
        };
        win.Activate();
    }

    /// <summary>Apply the user's theme to a root element.</summary>
    public static void ApplyTheme(FrameworkElement root)
    {
        root.RequestedTheme = Settings.Theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    /// <summary>
    /// Premium: apply a custom accent colour by overriding the SystemAccentColor
    /// family of theme resources; every Fluent accent brush follows. With no
    /// override (or free tier) the keys are removed so Windows' accent is used.
    /// </summary>
    public static void ApplyAccentColor()
    {
        AppearanceService.UpdateResources();
    }

    /// <summary>Import a user-picked MP3/WAV into the app data folder. Returns the stored path.</summary>
    public static string? ImportSoundFile(string sourcePath)
    {
        try
        {
            var dir = Path.Combine(Database.DataFolder, "Sounds");
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, $"{Guid.NewGuid():N}{Path.GetExtension(sourcePath).ToLowerInvariant()}");
            File.Copy(sourcePath, dest, overwrite: true);
            return dest;
        }
        catch { return null; }
    }
}
