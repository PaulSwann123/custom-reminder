namespace CustomReminder.Models;

public enum ReminderPriority { Low, Normal, High, Urgent }

public sealed class ReminderOptions
{
    public ReminderPriority Priority { get; set; } = ReminderPriority.Normal;
    public List<string> Tags { get; set; } = new();
    public List<TimeSpan> DailyTimes { get; set; } = new();
    public bool Silent { get; set; }
    public bool GradualVolume { get; set; }
    public bool DesktopPopup { get; set; } = true;
    public string TimeZoneId { get; set; } = "";
    public DateTime? RefillDate { get; set; }
    public NotificationColours Colours { get; set; } = new();
}

public static class DisplayFormats
{
    public static string DatePattern { get; set; } = "d";
    public static string TimePattern { get; set; } = "t";
    public static string DateTime(System.DateTime value) =>
        $"{value.ToString(DatePattern)} {value.ToString(TimePattern)}";
}
