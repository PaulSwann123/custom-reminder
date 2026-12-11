namespace CustomReminder.Models;

public enum ProductivityKind { Task, Routine, Habit, Note, Template }

public sealed class ChecklistItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed class ProductivityItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ProductivityKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime? Due { get; set; }
    public ReminderPriority Priority { get; set; } = ReminderPriority.Normal;
    public List<ChecklistItem> Checklist { get; set; } = new();
    public List<DayOfWeek> WeekDays { get; set; } = new();
    public List<string> CompletedDays { get; set; } = new();
    public DateTime? CompletedUtc { get; set; }
    public string ChecklistDay { get; set; } = "";
    public bool Pinned { get; set; }
    public int Order { get; set; }
    public string Color { get; set; } = "#FFFFF4CE";
    public override string ToString() => Title;
    public Reminder? Template { get; set; }
    public string Detail => Kind switch
    {
        ProductivityKind.Habit => $"{CompletedDays.Count} days recorded" + (DoneToday ? " · Done today" : ""),
        ProductivityKind.Note => Body.Length > 100 ? Body[..100] + "…" : Body,
        ProductivityKind.Routine => $"{Checklist.Count(c => c.Done)}/{Checklist.Count} steps · " +
            (WeekDays.Count == 0 ? "Every day" : string.Join(", ", WeekDays)),
        _ => (CompletedUtc.HasValue ? "Completed · " : "") + $"{Priority}" + (Due.HasValue ? $" · Due {DisplayFormats.DateTime(Due.Value)}" : "") +
            (Checklist.Count > 0 ? $" · {Checklist.Count(c => c.Done)}/{Checklist.Count} subtasks" : "")
    };
    public bool DoneToday => CompletedDays.Contains(System.DateTime.Today.ToString("yyyy-MM-dd"));
}
