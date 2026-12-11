using CustomReminder.Models;
namespace CustomReminder.Services;

public static class ReminderValidation
{
    public static void Validate(Reminder r)
    {
        if (string.IsNullOrWhiteSpace(r.Title) || r.Title.Length > 200)
            throw new ArgumentException("Enter a title between 1 and 200 characters.");
        if (r.Interval < 1 || r.Interval > 9999 || !Enum.IsDefined(r.Recurrence))
            throw new ArgumentException("Choose a valid repeat interval (1–9999).");
        if (r.End is { } end && end.Date < r.Start.Date) throw new ArgumentException("End date must be on or after the start date.");
        if (r.MaxOccurrences is < 1) throw new ArgumentException("Occurrence limit must be at least one.");
        if (r.WeekDays.Any(d => !Enum.IsDefined(d))) throw new ArgumentException("Invalid day of week.");
        if (r.Options.DailyTimes.Count > 24 || r.Options.DailyTimes.Any(t => t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)))
            throw new ArgumentException("Use at most 24 daily times, between 00:00 and 23:59.");
        if (r.Options.DailyTimes.Count > 0 && r.Recurrence is not (RecurrenceType.Days or RecurrenceType.Weeks))
            throw new ArgumentException("Multiple daily times require Daily or Weekly recurrence.");
        if (r.AdvanceMinutes.Count > 32 || r.AdvanceMinutes.Any(m => m <= 0 || m > 525600))
            throw new ArgumentException("Use up to 32 advance notices between 1 and 525600 minutes.");
        _ = ScheduleClock.Zone(r);
        r.Options.Colours.Validate();
        if (r.Options.RefillDate is { } refill && refill.Year < 1900) throw new ArgumentException("Choose a valid refill date.");
    }
}
