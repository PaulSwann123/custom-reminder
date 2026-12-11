using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace CustomReminder.Models;

public enum RecurrenceType
{
    None = 0,
    Minutes = 1,
    Hours = 2,
    Days = 3,
    Weeks = 4,
    Months = 5,
    Years = 6
}

/// <summary>
/// A scheduled reminder / alarm. All DateTime values are LOCAL wall-clock times
/// so a "09:00" reminder stays at 09:00 across DST changes.
/// </summary>
public class Reminder : INotifyPropertyChanged
{
    public int Id { get; set; }
    public override string ToString() => Title;

    private string _title = "";
    public string Title
    {
        get => _title;
        set { _title = value; OnChanged(); }
    }

    private string _message = "";
    public string Message
    {
        get => _message;
        set { _message = value; OnChanged(); }
    }

    public int? CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string CategoryColor { get; set; } = "#FF0078D4";

    public ReminderOptions Options { get; set; } = new();
    public string PriorityText => Options.Priority.ToString();
    public string TagsText => string.Join(", ", Options.Tags);
    public string MedicationDetail => $"{MedicationName} · {Dosage}" +
        (Options.RefillDate is DateTime refill ? $" · Refill {refill:d}" : "");

    public Reminder Copy() => System.Text.Json.JsonSerializer.Deserialize<Reminder>(
        System.Text.Json.JsonSerializer.Serialize(this))!;

    public Reminder Duplicate()
    {
        var copy = Copy();
        copy.Id = 0;
        copy.Title += " (copy)";
        copy.FiredCount = 0;
        copy.LastFiredKey = null;
        copy.NextTrigger = null;
        copy.SnoozeUntil = null;
        copy.CreatedUtc = DateTime.UtcNow;
        return copy;
    }

    private bool _isEnabled = true;
    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnChanged(); OnChanged(nameof(IsEnabledText)); }
    }
    public string IsEnabledText => IsEnabled ? "Enabled" : "Disabled";

    /// <summary>First scheduled occurrence (local).</summary>
    public DateTime Start { get; set; } = DateTime.Now.AddMinutes(1);

    public RecurrenceType Recurrence { get; set; } = RecurrenceType.None;
    public int Interval { get; set; } = 1;

    /// <summary>Days of week for Weekly recurrence (0=Sunday).</summary>
    public List<DayOfWeek> WeekDays { get; set; } = new();

    /// <summary>Optional recurrence end date (local, inclusive of the whole day).</summary>
    public DateTime? End { get; set; }

    /// <summary>Optional cap on number of firings.</summary>
    public int? MaxOccurrences { get; set; }
    public int FiredCount { get; set; }

    /// <summary>Next scheduled occurrence (local). Null = nothing pending.</summary>
    private DateTime? _nextTrigger;
    public DateTime? NextTrigger
    {
        get => _nextTrigger;
        set { _nextTrigger = value; OnChanged(); OnChanged(nameof(NextTriggerText)); }
    }

    /// <summary>Set while the alarm is snoozed; takes precedence over NextTrigger.</summary>
    public DateTime? SnoozeUntil { get; set; }

    /// <summary>Importable MP3/WAV file path; null = default system alarm sound.</summary>
    public string? SoundPath { get; set; }
    public string SoundFileName => string.IsNullOrEmpty(SoundPath)
        ? "Default alarm sound"
        : Path.GetFileName(SoundPath);

    public bool UseTts { get; set; }
    public string TtsText { get; set; } = "";

    /// <summary>0-100, null = use global volume.</summary>
    public int? VolumeOverride { get; set; }

    public bool FullScreenNotification { get; set; }

    /// <summary>Persistent alarm: keeps alerting until the user acknowledges it.</summary>
    public bool RequiresAcknowledgement { get; set; }

    public int SnoozeMinutes { get; set; } = 10;

    /// <summary>Minutes before the trigger at which advance notifications fire.</summary>
    public List<int> AdvanceMinutes { get; set; } = new();

    // Medication fields
    public bool IsMedication { get; set; }
    public string MedicationName { get; set; } = "";
    public string Dosage { get; set; } = "";

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>ISO stamp of the most recently fired occurrence (dedupe).</summary>
    public string? LastFiredKey { get; set; }

    public string NextTriggerText
    {
        get
        {
            if (SnoozeUntil is DateTime s) return $"Snoozed until {DisplayFormats.DateTime(s)}";
            if (NextTrigger is DateTime n) return DisplayFormats.DateTime(n);
            return Recurrence == RecurrenceType.None && FiredCount > 0 ? "Completed" : "No upcoming occurrence";
        }
    }

    public string RecurrenceText => Recurrence switch
    {
        RecurrenceType.None => "One time",
        RecurrenceType.Minutes => Interval == 1 ? "Every minute" : $"Every {Interval} minutes",
        RecurrenceType.Hours => Interval == 1 ? "Every hour" : $"Every {Interval} hours",
        RecurrenceType.Days => Interval == 1 ? "Daily" : $"Every {Interval} days",
        RecurrenceType.Weeks => WeekDays.Count > 0
            ? (Interval == 1 ? "Weekly on " : $"Every {Interval} weeks on ") + string.Join(", ", WeekDays.Select(d => d.ToString()[..3]))
            : (Interval == 1 ? "Weekly" : $"Every {Interval} weeks"),
        RecurrenceType.Months => Interval == 1 ? "Monthly" : $"Every {Interval} months",
        RecurrenceType.Years => Interval == 1 ? "Yearly" : $"Every {Interval} years",
        _ => ""
    };

    public string AdvanceText => AdvanceMinutes.Count == 0
        ? ""
        : "Advance: " + string.Join(", ", AdvanceMinutes.OrderBy(m => m).Select(FormatAdvance));

    private static string FormatAdvance(int m) => m switch
    {
        >= 1440 when m % 1440 == 0 => $"{m / 1440}d",
        >= 60 when m % 60 == 0 => $"{m / 60}h",
        _ => $"{m}m"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
