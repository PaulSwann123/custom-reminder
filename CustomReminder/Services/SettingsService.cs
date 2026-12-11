namespace CustomReminder.Services;

/// <summary>Typed access over the Settings table.</summary>
public class SettingsService
{
    private readonly DatabaseService _db;
    public event EventHandler? SettingsChanged;

    public SettingsService(DatabaseService db) => _db = db;

    public string Get(string key, string def) => _db.GetSetting(key) ?? def;
    public void Set(string key, string value)
    {
        if (_db.GetSetting(key) == value) return;
        _db.SetSetting(key, value);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetMany(IReadOnlyDictionary<string, string> values)
    {
        _db.Atomic(() => { foreach (var (key, value) in values) _db.SetSetting(key, value); });
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"System" | "Light" | "Dark"</summary>
    public string Theme
    {
        get => Get("Theme", "System");
        set => Set("Theme", value);
    }

    /// <summary>Global alarm volume 0-100.</summary>
    public int Volume
    {
        get => int.TryParse(Get("Volume", "80"), out var v) ? Math.Clamp(v, 0, 100) : 80;
        set => Set("Volume", Math.Clamp(value, 0, 100).ToString());
    }

    public int DefaultSnoozeMinutes
    {
        get => int.TryParse(Get("DefaultSnoozeMinutes", "10"), out var v) ? Math.Max(1, v) : 10;
        set => Set("DefaultSnoozeMinutes", Math.Max(1, value).ToString());
    }

    /// <summary>
    /// Grace period (minutes) after which a late, non-persistent occurrence is
    /// recorded as Missed instead of firing. Persistent alarms always fire.
    /// </summary>
    public int MissedGraceMinutes
    {
        get => int.TryParse(Get("MissedGraceMinutes", "60"), out var v) ? Math.Max(0, v) : 60;
        set => Set("MissedGraceMinutes", Math.Max(0, value).ToString());
    }

    public bool RunAtStartup
    {
        get => Get("RunAtStartup", "false") == "true";
        set => Set("RunAtStartup", value ? "true" : "false");
    }

    /// <summary>Hide to the system tray when the window is closed.</summary>
    public bool CloseToTray
    {
        get => Get("CloseToTray", "true") == "true";
        set => Set("CloseToTray", value ? "true" : "false");
    }

    /// <summary>Also produce a Windows toast for standard (non-fullscreen) alarms.</summary>
    public bool UseWindowsToasts
    {
        get => Get("UseWindowsToasts", "true") == "true";
        set => Set("UseWindowsToasts", value ? "true" : "false");
    }

    /// <summary>
    /// Custom accent colour (ARGB hex like "#FF7A3EB1"), or "" = Windows
    /// default accent. Premium feature.
    /// </summary>
    public string AccentColor
    {
        get => Get("AccentColor", "");
        set => Set("AccentColor", value);
    }

    /// <summary>Stop alarm sound after this many seconds, 15–60 (default 30).</summary>
    public int SoundLimitSeconds
    {
        get => int.TryParse(Get("SoundLimitSeconds", "30"), out var v) ? Math.Clamp(v, 15, 60) : 30;
        set => Set("SoundLimitSeconds", Math.Clamp(value, 15, 60).ToString());
    }

    /// <summary>Fade the sound out over a few seconds when the duration limit is reached (default on).</summary>
    public bool SoundFadeOut
    {
        get => Get("SoundFadeOut", "true") == "true";
        set => Set("SoundFadeOut", value ? "true" : "false");
    }

    /// <summary>
    /// Medication Reminder Mode — off by default so medication features never
    /// bother users who do not take medication. Existing medication reminders
    /// keep firing; the mode controls whether medication UI is offered.
    /// </summary>
    public bool MedicationMode
    {
        get => Get("MedicationMode", "false") == "true";
        set => Set("MedicationMode", value ? "true" : "false");
    }

    public bool QuietHours { get => Get("QuietHours", "false") == "true"; set => Set("QuietHours", value.ToString().ToLowerInvariant()); }
    public TimeSpan QuietStart { get => TimeSpan.TryParse(Get("QuietStart", "22:00"), out var t) ? t : TimeSpan.FromHours(22); set => Set("QuietStart", value.ToString()); }
    public TimeSpan QuietEnd { get => TimeSpan.TryParse(Get("QuietEnd", "07:00"), out var t) ? t : TimeSpan.FromHours(7); set => Set("QuietEnd", value.ToString()); }
    public bool QuietPriorityException { get => Get("QuietPriorityException", "true") == "true"; set => Set("QuietPriorityException", value.ToString().ToLowerInvariant()); }
    public bool AutoBackup { get => Get("AutoBackup", "false") == "true"; set => Set("AutoBackup", value.ToString().ToLowerInvariant()); }
    public bool SuppressAudio(Models.Reminder r) => r.Options.Silent ||
        (ScheduleClock.IsQuiet(DateTime.Now, QuietHours, QuietStart, QuietEnd) &&
         !(QuietPriorityException && r.Options.Priority >= Models.ReminderPriority.High));

    /// <summary>Last verified Premium licence state — persisted so Premium
    /// works offline once verified by the Store.</summary>
    public bool PremiumCached
    {
        get => Get("PremiumCached", "false") == "true";
        set => Set("PremiumCached", value ? "true" : "false");
    }

    // ---------- Custom desktop notification animations ----------

    /// <summary>SlideRight (default) | SlideBottom | SlideLeft | SlideTop | Fade | Scale | Instant</summary>
    public string PopupEntrance
    {
        get => Get("PopupEntrance", "SlideRight");
        set => Set("PopupEntrance", value);
    }

    /// <summary>SlideRight (default) | SlideBottom | SlideLeft | SlideTop | Fade | Scale | Instant</summary>
    public string PopupExit
    {
        get => Get("PopupExit", "SlideRight");
        set => Set("PopupExit", value);
    }

    /// <summary>Animation duration in milliseconds, 100-2000 (default 350).</summary>
    public int PopupDurationMs
    {
        get => int.TryParse(Get("PopupDurationMs", "350"), out var v) ? Math.Clamp(v, 100, 2000) : 350;
        set => Set("PopupDurationMs", Math.Clamp(value, 100, 2000).ToString());
    }

    /// <summary>Animation speed percentage, 25-400 (default 100). Divides the duration.</summary>
    public int PopupSpeedPercent
    {
        get => int.TryParse(Get("PopupSpeedPercent", "100"), out var v) ? Math.Clamp(v, 25, 400) : 100;
        set => Set("PopupSpeedPercent", Math.Clamp(value, 25, 400).ToString());
    }

    /// <summary>EaseOut (default) | Linear | EaseIn | EaseInOut | Spring</summary>
    public string PopupEasing
    {
        get => Get("PopupEasing", "EaseOut");
        set => Set("PopupEasing", value);
    }

    /// <summary>BottomRight (default) | BottomLeft | TopRight | TopLeft</summary>
    public string PopupPosition
    {
        get => Get("PopupPosition", "BottomRight");
        set => Set("PopupPosition", value);
    }

    /// <summary>Distance in pixels between the popup and the screen edges, 0-200 (default 16).</summary>
    public int PopupMargin
    {
        get => int.TryParse(Get("PopupMargin", "16"), out var v) ? Math.Clamp(v, 0, 200) : 16;
        set => Set("PopupMargin", Math.Clamp(value, 0, 200).ToString());
    }

    /// <summary>Gap in pixels between stacked popups, 0-100 (default 12).</summary>
    public int PopupSpacing
    {
        get => int.TryParse(Get("PopupSpacing", "12"), out var v) ? Math.Clamp(v, 0, 100) : 12;
        set => Set("PopupSpacing", Math.Clamp(value, 0, 100).ToString());
    }

    /// <summary>UTC heartbeat used to detect sleep gaps.</summary>
    public DateTime LastHeartbeatUtc
    {
        get => DateTime.TryParse(Get("LastHeartbeatUtc", ""), null,
            System.Globalization.DateTimeStyles.RoundtripKind, out var v) ? v : DateTime.UtcNow;
        set => Set("LastHeartbeatUtc", value.ToString("o"));
    }
}
