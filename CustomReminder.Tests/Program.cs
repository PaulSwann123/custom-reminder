using CustomReminder.Models;
using CustomReminder.Services;

var passed = 0;
void Check(bool value, string name)
{
    if (!value) throw new Exception($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}"); passed++;
}
var folder = Path.Combine(Path.GetTempPath(), "CustomReminder-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    using var db = new DatabaseService(folder);
    var now = new DateTime(2026, 12, 9, 9, 0, 0);
    var instant = new DateTimeOffset(now, TimeZoneInfo.Local.GetUtcOffset(now));
    var r = new Reminder { Title = "Test", Start = now, NextTrigger = now, Recurrence = RecurrenceType.Days, MaxOccurrences = 3, RequiresAcknowledgement = true };
    db.UpsertReminder(r);
    var scheduler = new ScheduleProcessor(db);
    var first = scheduler.Evaluate(instant, 60);
    Check(first.Alarms.Count == 1, "due occurrence delivered");
    Check(db.GetReminders()[0].FiredCount == 1, "fire counted once");
    var restarted = new ScheduleProcessor(db);
    Check(restarted.Evaluate(instant.AddSeconds(10), 60).Alarms.Single().Occurrence == now, "persistent delivery recovered after host restart");
    restarted.Snooze(r.Id, now, 10, instant);
    Check(restarted.Evaluate(instant.AddMinutes(9), 60).Alarms.Count == 0, "snooze suppresses early delivery");
    Check(restarted.Evaluate(instant.AddMinutes(10), 60).Alarms.Single().Occurrence == now, "snooze retains original occurrence");
    restarted.Acknowledge(r.Id, now);
    restarted.Acknowledge(r.Id, now);
    Check(db.GetReminders()[0].FiredCount == 1, "acknowledgement is idempotent and does not double count");
    Check(restarted.Evaluate(instant.AddMinutes(11), 60).Alarms.Count == 0, "acknowledged occurrence not duplicated");
    var missed = restarted.Evaluate(instant.AddDays(5), 0);
    Check(db.GetReminders()[0].FiredCount == 3, "missed occurrences respect occurrence cap");
    var med = new Reminder { Title = "Medication", IsMedication = true, Start = now, NextTrigger = now };
    db.UpsertReminder(med);
    restarted.Evaluate(instant.AddHours(2), 60);
    Check(db.GetMedicationLog().Single().Status == "Missed", "overdue medication recorded missed");
    db.AddMedicationLog(med, now, DoseStatus.Taken);
    db.AddMedicationLog(med, now, DoseStatus.Taken);
    Check(db.GetMedicationLog().Count == 1 && db.GetMedicationLog()[0].Status == "Taken", "dose correction replaces one occurrence");
    var monthly = new Reminder { Start = new(2026, 1, 31, 9, 0, 0), Recurrence = RecurrenceType.Months };
    Check(RecurrenceEngine.NextAfter(monthly, monthly.Start) == new DateTime(2026, 3, 31, 9, 0, 0), "month-end recurrence skips invalid dates");
    var daily = new Reminder { Start = now.Date, Recurrence = RecurrenceType.Days };
    daily.Options.DailyTimes = [TimeSpan.FromHours(8), TimeSpan.FromHours(20)];
    Check(RecurrenceEngine.NextAfter(daily, now) == now.Date.AddHours(20), "multiple daily times");
    Check(RecurrenceEngine.FirstAtOrAfter(daily, now.Date.AddHours(8)) == now.Date.AddHours(8), "inclusive scheduling boundary");
    daily.Interval = 0;
    Check(RecurrenceEngine.NextAfter(daily, now) is null, "invalid interval cannot spin or divide by zero");
    var zoned = new Reminder();
    zoned.Options.TimeZoneId = "GMT Standard Time";
    Check(ScheduleClock.ToInstant(zoned, new(2026, 3, 29, 1, 30, 0)).UtcDateTime == new DateTime(2026, 3, 29, 1, 0, 0), "DST gap moves to first valid minute");
    Check(ScheduleClock.ToInstant(zoned, new(2026, 10, 25, 1, 30, 0)).UtcDateTime == new DateTime(2026, 10, 25, 0, 30, 0), "DST overlap chooses earlier instant");
    Check(ScheduleClock.IsQuiet(now.Date.AddHours(23), true, TimeSpan.FromHours(22), TimeSpan.FromHours(7)), "quiet hours cross midnight");
    Check(!ScheduleClock.IsQuiet(now.Date.AddHours(12), true, TimeSpan.FromHours(22), TimeSpan.FromHours(7)), "quiet hours daytime excluded");
    var task = new ProductivityItem { Title = "Task", Checklist = [new() { Text = "Step" }] };
    db.SaveItem(task);
    Check(db.GetItems().Single().Checklist.Single().Text == "Step", "task/checklist round trip");
    var backup = Path.Combine(folder, "backup.db");
    db.BackupTo(backup);
    db.DeleteItem(task.Id);
    db.RestoreFrom(backup);
    Check(db.GetItems().Count == 1, "online SQLite backup and restore");
    try { db.Atomic(() => { db.DeleteItem(task.Id); throw new InvalidOperationException(); }); } catch (InvalidOperationException) { }
    Check(db.GetItems().Count == 1, "failed mutation rolls back");
    var once = new Reminder { Title = "One time", Start = now.AddDays(10), NextTrigger = now.AddDays(10) };
    db.UpsertReminder(once);
    restarted.Evaluate(instant.AddDays(10), 60);
    restarted.Acknowledge(once.Id, once.Start);
    Check(!db.GetReminders().Single(x => x.Id == once.Id).IsEnabled, "completed one-time reminder frees active slot");
    var advance = new Reminder { Title = "Advance", Start = now.AddDays(20), NextTrigger = now.AddDays(20), AdvanceMinutes = [10] };
    db.UpsertReminder(advance);
    var advanceNow = instant.AddDays(20).AddMinutes(-10);
    Check(restarted.Evaluate(advanceNow, 60).Advances.Count == 1, "advance notice delivered");
    Check(new ScheduleProcessor(db).Evaluate(advanceNow, 60).Advances.Count == 0, "advance notice deduplicates across restart");
    db.ClearLogs();
    Check(new ScheduleProcessor(db).Evaluate(advanceNow, 60).Advances.Count == 0, "clearing history does not replay advance notices");
    var timer = new TimerState { Mode = "Countdown", RemainingSeconds = 60 };
    timer.Start(instant);
    timer.Pause(instant.AddSeconds(20));
    Check(timer.RemainingSeconds == 40, "timer pause retains remaining time");
    timer.Start(instant.AddSeconds(30));
    var restoredTimer = System.Text.Json.JsonSerializer.Deserialize<TimerState>(System.Text.Json.JsonSerializer.Serialize(timer))!;
    Check(restoredTimer.FinishIfDue(instant.AddMinutes(20)), "deadline timer recovers after sleep/restart");
    Check(!restoredTimer.FinishIfDue(instant.AddMinutes(21)), "timer completion fires once");
    var watch = new TimerState { Mode = "Stopwatch" };
    watch.Start(instant); watch.Pause(instant.AddSeconds(15)); watch.Start(instant.AddSeconds(20));
    Check(watch.Value(instant.AddSeconds(30)) == 25, "stopwatch excludes paused interval");
    var habit = new ProductivityItem { Kind = ProductivityKind.Habit, Title = "Habit" };
    var productivity = new ProductivityService(db);
    productivity.SetCompleted(habit, true, now.Date);
    productivity.SetCompleted(habit, true, now.Date);
    Check(db.GetActivity(now.Date, now.Date).Single(a => a.Kind == "Habit").Count == 1, "habit completion idempotent");
    productivity.SetCompleted(habit, true, now.Date.AddDays(-1));
    Check(productivity.HabitStreak(habit, now.Date) == 2, "habit streak counts consecutive dates");
    productivity.SetCompleted(habit, false, now.Date);
    Check(!db.GetActivity(now.Date, now.Date).Any(a => a.Kind == "Habit"), "undo completion updates statistics");
    var passwordHash = PasswordLock.Hash("test-password-123");
    Check(PasswordLock.Verify("test-password-123", passwordHash) && !PasswordLock.Verify("wrong", passwordHash), "password verification rejects wrong password");
    Check(PasswordLock.Hash("test-password-123") != passwordHash, "password hashes use fresh salts");
    var transfer = new DataTransferService(db);
    var export = transfer.Read(transfer.ExportJson());
    var beforeImport = db.GetReminders().Count;
    transfer.Import(export);
    Check(db.GetReminders().Count == beforeImport * 2 && db.GetReminders().Where(x => x.Id > advance.Id).All(x => !x.IsEnabled), "JSON import adds disabled copies");
    var sounds = Path.Combine(folder, "Sounds"); Directory.CreateDirectory(sounds);
    File.WriteAllBytes(Path.Combine(sounds, "sample.wav"), [1, 2, 3, 4]);
    db.SetSetting("AppLock", passwordHash);
    var service = new BackupService(db);
    var bundled = service.BackupNow();
    File.Delete(Path.Combine(sounds, "sample.wav"));
    db.SetSetting("AppLock", "installation-password");
    service.RestoreFrom(bundled);
    Check(File.Exists(Path.Combine(sounds, "sample.wav")), "portable backup restores sound files");
    Check(db.GetSetting("AppLock") == "installation-password", "restore preserves installation lock");
    var corrupted = Path.Combine(folder, "bad.db"); File.WriteAllText(corrupted, "invalid database");
    var countBefore = db.GetReminders().Count;
    try { service.RestoreFrom(corrupted); } catch (Exception) { }
    Check(db.GetReminders().Count == countBefore, "invalid backup leaves live data intact");
    Check(Colours.Normalize("#e61c92") == "#E61C92" && Colours.Normalize("#FF00aa11") == "#00AA11", "arbitrary RGB and legacy ARGB colours normalise");
    Check(Math.Abs(Colours.Contrast("#000000", "#FFFFFF") - 21) < 0.001, "contrast calculation follows WCAG luminance");
    foreach (var dark in new[] { false, true })
    {
        var palette = ColourPalette.Default(dark);
        Check(Colours.Contrast(palette.Text, palette.Background) >= 4.5 &&
            Colours.Contrast(palette.NotificationText, palette.NotificationBackground) >= 4.5,
            $"{(dark ? "dark" : "light")} defaults have readable text");
    }
    var custom = new Reminder { Title = "Custom notification" };
    custom.Options.Colours = new() { Enabled = true, Background = "#39124A", Text = "#FAF0CC", Accent = "#E61C92", Border = "#47B8D1" };
    db.UpsertReminder(custom);
    var savedColours = db.GetReminders().Single(x => x.Id == custom.Id).Options.Colours;
    Check(savedColours.Enabled && savedColours.Background == "#39124A" && savedColours.Accent == "#E61C92", "per-reminder custom colours persist");
    var paletteRoundTrip = System.Text.Json.JsonSerializer.Deserialize<ColourPalette>(
        System.Text.Json.JsonSerializer.Serialize(new ColourPalette { Background = "#234567", Accent = "#ABC123" }))!;
    Check(paletteRoundTrip.Background == "#234567" && paletteRoundTrip.Accent == "#ABC123", "custom app palette round trip");
    Check(Colours.ReadableText("#FFFF00") == "#000000" && Colours.ReadableText("#100020") == "#FFFFFF", "accent buttons choose readable text automatically");
    var invalidRejected = false;
    try { Colours.Normalize("#xy2345"); } catch (ArgumentException) { invalidRejected = true; }
    Check(invalidRejected, "invalid colour input is rejected before saving");
    Console.WriteLine($"{passed} checks passed.");
}
finally { Directory.Delete(folder, true); }
