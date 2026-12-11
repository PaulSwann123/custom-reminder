using CustomReminder.Models;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;

namespace CustomReminder.Services;

/// <summary>Windows host for the tested occurrence processor. All mutations share one lock.</summary>
public sealed class SchedulerService : IDisposable
{
    private readonly DatabaseService _db;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _ui;
    private readonly ScheduleProcessor _processor;
    private readonly object _gate = new();
    private readonly HashSet<int> _active = new();
    private System.Threading.Timer? _timer;
    private bool _disposed;
    private bool _paused;
    private DateTime _lastBackupCheck;
    public event Action<Reminder, DateTime, bool>? AlarmDue;
    public event Action<Reminder, int>? AdvanceNotice;
    public event Action? RemindersChanged;
    public event Action<int>? MissedOccurrences;

    public SchedulerService(DatabaseService db, SettingsService settings)
    {
        _db = db; _settings = settings;
        _ui = DispatcherQueue.GetForCurrentThread();
        _processor = new(db);
    }

    public void Start()
    {
        SystemEvents.PowerModeChanged += OnPower;
        SystemEvents.TimeChanged += OnTime;
        _timer = new(_ => Tick(), null, 1000, 1000);
    }

    public void Reload() => Notify();
    public List<Reminder> Snapshot() { lock (_gate) return _db.GetReminders(); }

    public void Upsert(Reminder r)
    {
        lock (_gate)
        {
            var existing = _db.GetReminders().Find(x => x.Id == r.Id);
            ReminderValidation.Validate(r);
            if (r.IsEnabled && !App.Licensing.CanEnableReminder(_db.GetReminders(), r))
                throw new InvalidOperationException("Free supports five active reminders. Disable one or upgrade to Premium.");
            var scheduleChanged = existing is null || existing.IsEnabled != r.IsEnabled ||
                existing.Start != r.Start || existing.Recurrence != r.Recurrence || existing.Interval != r.Interval ||
                existing.End != r.End || existing.MaxOccurrences != r.MaxOccurrences ||
                !existing.WeekDays.SequenceEqual(r.WeekDays) ||
                !existing.Options.DailyTimes.SequenceEqual(r.Options.DailyTimes) ||
                existing.Options.TimeZoneId != r.Options.TimeZoneId;
            if (scheduleChanged)
            {
                if (existing is not null && (existing.Start != r.Start || existing.Recurrence != r.Recurrence ||
                    existing.Interval != r.Interval || !existing.Options.DailyTimes.SequenceEqual(r.Options.DailyTimes)))
                { r.FiredCount = 0; r.LastFiredKey = null; }
                r.SnoozeUntil = null;
                r.NextTrigger = r.IsEnabled ? RecurrenceEngine.FirstAtOrAfter(r,
                    ScheduleClock.WallNow(r, DateTimeOffset.Now)) : null;
                if (r.IsEnabled && r.NextTrigger is null)
                    throw new InvalidOperationException("This schedule has no future occurrences. Choose a future date or increase its occurrence limit.");
            }
            else if (existing is not null)
            {
                r.NextTrigger = existing.NextTrigger;
                r.SnoozeUntil = existing.SnoozeUntil;
                r.FiredCount = existing.FiredCount;
                r.LastFiredKey = existing.LastFiredKey;
            }
            _db.Atomic(() =>
            {
                _db.UpsertReminder(r);
                if (scheduleChanged) _db.CancelPending(r.Id);
                if (existing is null) _db.AddLog(r.Id, r.Title, LogKind.Created, r.NextTrigger);
            });
            if (scheduleChanged && existing is not null)
            {
                _active.Remove(r.Id);
                _ui.TryEnqueue(() => App.Current.CloseAlarm(r.Id));
            }
        }
        Notify();
    }

    public void SetEnabled(Reminder r, bool enabled) { r = r.Copy(); r.IsEnabled = enabled; Upsert(r); }
    public void Delete(Reminder r)
    {
        lock (_gate) _db.Atomic(() => {
            _db.AddLog(r.Id, r.Title, LogKind.Deleted, r.NextTrigger);
            _db.DeleteReminder(r.Id); _active.Remove(r.Id);
        });
        _ui.TryEnqueue(() => App.Current.CloseAlarm(r.Id));
        Notify();
    }
    public void Acknowledge(Reminder r, DateTime occurrence)
    {
        lock (_gate) { _processor.Acknowledge(r.Id, occurrence); _active.Remove(r.Id); }
        Notify();
    }
    public void Snooze(Reminder r, DateTime occurrence, int minutes)
    {
        lock (_gate) { _processor.Snooze(r.Id, occurrence, minutes, DateTimeOffset.Now); _active.Remove(r.Id); }
        Notify();
    }
    public void LogDose(Reminder r, DateTime occurrence, DoseStatus status)
    {
        if (!App.Licensing.IsPremium) throw new InvalidOperationException("Medication tracking requires Premium.");
        if (ScheduleClock.ToInstant(r, occurrence) > DateTimeOffset.Now)
            throw new InvalidOperationException("A future dose cannot be recorded yet.");
        lock (_gate) _db.AddMedicationLog(r, occurrence, status);
    }
    public void CloseAlarmWindow(int id) { lock (_gate) _active.Remove(id); }
    public bool IsAlarmOpen(int id) { lock (_gate) return _active.Contains(id); }
    public void ReleaseDeliveries() { lock (_gate) _active.Clear(); }
    public void WithPaused(Action action)
    {
        lock (_gate)
        {
            _paused = true;
            try { action(); _active.Clear(); }
            finally { _paused = false; }
        }
        Notify();
    }
    private void Tick()
    {
        if (!Monitor.TryEnter(_gate)) return;
        try
        {
            if (_disposed || _paused) return;
            var result = _processor.Evaluate(DateTimeOffset.Now, _settings.MissedGraceMinutes);
            foreach (var a in result.Alarms)
            {
                if (!_active.Add(a.Reminder.Id)) continue;
                if (!_ui.TryEnqueue(() =>
                {
                    try { AlarmDue?.Invoke(a.Reminder, a.Occurrence, a.FromSnooze); }
                    catch (Exception ex) { CloseAlarmWindow(a.Reminder.Id); App.ReportError("Show reminder", ex); }
                })) _active.Remove(a.Reminder.Id);
            }
            foreach (var a in result.Advances)
                _ui.TryEnqueue(() => AdvanceNotice?.Invoke(a.Reminder, a.Minutes));
            if (result.Missed > 0) _ui.TryEnqueue(() => MissedOccurrences?.Invoke(result.Missed));
            if (result.Alarms.Count > 0 || result.Missed > 0) Notify();
            if (DateTime.UtcNow - _lastBackupCheck > TimeSpan.FromMinutes(5))
            {
                _lastBackupCheck = DateTime.UtcNow;
                if (App.Licensing.IsPremium && _settings.AutoBackup)
                    App.Backup.BackupIfDue();
            }
        }
        catch (Exception ex) { App.ReportError("Reminder scheduler", ex); }
        finally { Monitor.Exit(_gate); }
    }
    private void OnPower(object? sender, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) Tick(); }
    private void OnTime(object? sender, EventArgs e) { TimeZoneInfo.ClearCachedData(); Tick(); }
    private void Notify() => _ui.TryEnqueue(() => RemindersChanged?.Invoke());
    public void Dispose()
    {
        lock (_gate) { _disposed = true; _timer?.Dispose(); }
        SystemEvents.PowerModeChanged -= OnPower;
        SystemEvents.TimeChanged -= OnTime;
    }
}
