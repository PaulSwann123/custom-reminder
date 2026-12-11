using CustomReminder.Models;

namespace CustomReminder.Services;

public sealed record AlarmDelivery(Reminder Reminder, DateTime Occurrence, bool FromSnooze);
public sealed record AdvanceDelivery(Reminder Reminder, int Minutes);
public sealed record ScheduleResult(List<AlarmDelivery> Alarms, List<AdvanceDelivery> Advances, int Missed);

/// <summary>Durable occurrence state machine. Caller serialises calls; time is supplied by the host.</summary>
public sealed class ScheduleProcessor(DatabaseService db)
{
    public ScheduleResult Evaluate(DateTimeOffset now, int graceMinutes)
    {
        var alarms = new List<AlarmDelivery>();
        var advances = new List<AdvanceDelivery>();
        var missed = 0;
        db.Atomic(() =>
        {
            foreach (var r in db.GetReminders().Where(r => r.IsEnabled))
            {
                var previousNext = r.NextTrigger;
                var previousSnooze = r.SnoozeUntil;
                var previousCount = r.FiredCount;
                if (r.IsMedication && r.Options.RefillDate is { } refill && refill.Date <= ScheduleClock.WallNow(r, now).Date &&
                    !db.HasAdvanceLog(r.Id, refill.Date, -1))
                {
                    db.AddLog(r.Id, r.Title, LogKind.Advance, refill.Date, "-1m");
                    advances.Add(new(r.Copy(), -1));
                }
                var pending = db.GetOccurrences(r.Id).FirstOrDefault();
                var next = r.NextTrigger;
                if (next is null && r.FiredCount == 0)
                    next = r.NextTrigger = RecurrenceEngine.FirstAtOrAfter(r, r.Start);

                for (var count = 0; next is { } t && ScheduleClock.ToInstant(r, t) <= now && count < 256; count++)
                {
                    var late = now - ScheduleClock.ToInstant(r, t);
                    var persistent = r.RequiresAcknowledgement && !r.IsMedication;
                    var deliver = pending is null && (late.TotalMinutes <= graceMinutes || persistent);
                    db.SetOccurrence(r.Id, t, deliver ? "Pending" : "Missed");
                    db.AddLog(r.Id, r.Title, deliver ? LogKind.Fired : LogKind.Missed, t);
                    if (!deliver)
                    {
                        missed++;
                        if (r.IsMedication) db.AddMedicationLog(r, t, DoseStatus.Missed);
                    }
                    else pending = new(r.Id, t, "Pending", null);
                    r.FiredCount++;
                    r.LastFiredKey = t.ToString("o");
                    next = r.NextTrigger = RecurrenceEngine.NextAfter(r, t);
                }

                if (pending is not null && (pending.SnoozeUtc is null || pending.SnoozeUtc <= now))
                    alarms.Add(new(r.Copy(), pending.WallTime, pending.Status == "Snoozed"));
                else if (pending?.SnoozeUtc is { } snooze)
                    r.SnoozeUntil = snooze.LocalDateTime;

                if (next is { } upcoming && ScheduleClock.ToInstant(r, upcoming) > now)
                {
                    foreach (var m in r.AdvanceMinutes.Distinct().Where(m => m > 0))
                    {
                        var due = ScheduleClock.ToInstant(r, upcoming).AddMinutes(-m);
                        if (due <= now && now - due <= TimeSpan.FromMinutes(graceMinutes) && !db.HasAdvanceLog(r.Id, upcoming, m))
                        {
                            db.AddLog(r.Id, r.Title, LogKind.Advance, upcoming, $"{m}m");
                            advances.Add(new(r.Copy(), m));
                        }
                    }
                }
                if (next is null && pending is null && r.FiredCount > 0) r.IsEnabled = false;
                if (previousNext != r.NextTrigger || previousSnooze != r.SnoozeUntil ||
                    previousCount != r.FiredCount || !r.IsEnabled) db.SaveScheduleState(r);
            }
        });
        return new(alarms, advances, missed);
    }

    public void Acknowledge(int id, DateTime occurrence)
    {
        db.Atomic(() =>
        {
            var pending = db.GetOccurrences(id).FirstOrDefault(x => x.WallTime == occurrence);
            var r = db.GetReminders().Find(x => x.Id == id);
            if (pending is null || r is null) return;
            db.SetOccurrence(id, occurrence, "Acknowledged");
            db.AddLog(id, r.Title, LogKind.Acknowledged, occurrence);
            r.SnoozeUntil = null;
            if (r.NextTrigger is null) r.IsEnabled = false;
            db.SaveScheduleState(r);
        });
    }

    public void Snooze(int id, DateTime occurrence, int minutes, DateTimeOffset now)
    {
        db.Atomic(() =>
        {
            if (!db.GetOccurrences(id).Any(x => x.WallTime == occurrence)) return;
            var r = db.GetReminders().Single(x => x.Id == id);
            var until = now.AddMinutes(Math.Clamp(minutes, 1, 10080));
            db.SetOccurrence(id, occurrence, "Snoozed", until);
            r.SnoozeUntil = until.LocalDateTime;
            db.SaveScheduleState(r);
            db.AddLog(id, r.Title, LogKind.Snoozed, occurrence, $"{minutes}m");
        });
    }
}
