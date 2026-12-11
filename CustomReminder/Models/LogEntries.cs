namespace CustomReminder.Models;

public enum LogKind
{
    Fired,          // alarm/notification was shown
    Acknowledged,   // persistent alarm dismissed by user
    Snoozed,
    Missed,         // occurrence passed while app wasn't running / PC asleep
    Advance,        // advance notification shown
    Created,
    Deleted
}

public class ReminderLogEntry
{
    public int Id { get; set; }
    public int ReminderId { get; set; }
    public string ReminderTitle { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTime? Occurrence { get; set; }
    public DateTime LoggedUtc { get; set; }
    public string Note { get; set; } = "";

    public string OccurrenceText => Occurrence.HasValue ? DisplayFormats.DateTime(Occurrence.Value) : "—";
    public string LoggedText => DisplayFormats.DateTime(LoggedUtc.ToLocalTime());
}

public enum DoseStatus
{
    Taken,
    Skipped,
    Missed
}

public class MedicationLogEntry
{
    public int Id { get; set; }
    public int ReminderId { get; set; }
    public string ReminderTitle { get; set; } = "";
    public string MedicationName { get; set; } = "";
    public string Dosage { get; set; } = "";
    public DateTime Occurrence { get; set; }
    public string Status { get; set; } = "";
    public DateTime LoggedUtc { get; set; }

    public string OccurrenceText => DisplayFormats.DateTime(Occurrence);
    public string LoggedText => DisplayFormats.DateTime(LoggedUtc.ToLocalTime());
}
