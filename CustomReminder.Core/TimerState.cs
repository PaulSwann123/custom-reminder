namespace CustomReminder.Services;

/// <summary>Deadline based timers survive navigation, sleep and process restart.</summary>
public sealed class TimerState
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Mode { get; set; } = "Countdown";
    public string Phase { get; set; } = "Focus";
    public bool Running { get; set; }
    public DateTimeOffset? StartedUtc { get; set; }
    public DateTimeOffset? DeadlineUtc { get; set; }
    public double ElapsedSeconds { get; set; }
    public double RemainingSeconds { get; set; } = 25 * 60;
    public int FocusMinutes { get; set; } = 25;
    public int BreakMinutes { get; set; } = 5;
    public int CompletedSessions { get; set; }
    public List<double> Laps { get; set; } = new();
    public double Value(DateTimeOffset now) => Mode == "Stopwatch"
        ? ElapsedSeconds + (Running && StartedUtc is { } start ? Math.Max(0, (now - start).TotalSeconds) : 0)
        : Running && DeadlineUtc is { } end ? Math.Max(0, (end - now).TotalSeconds) : RemainingSeconds;
    public void Start(DateTimeOffset now)
    {
        if (Running) return;
        Running = true; StartedUtc = now;
        if (Mode != "Stopwatch") DeadlineUtc = now.AddSeconds(RemainingSeconds);
    }
    public void Pause(DateTimeOffset now)
    {
        if (Mode == "Stopwatch") ElapsedSeconds = Value(now);
        else RemainingSeconds = Value(now);
        Running = false; StartedUtc = null; DeadlineUtc = null;
    }
    public bool FinishIfDue(DateTimeOffset now)
    {
        if (!Running || Mode == "Stopwatch" || DeadlineUtc > now) return false;
        Running = false; RemainingSeconds = 0; StartedUtc = null; DeadlineUtc = null;
        if (Mode == "Pomodoro" && Phase == "Focus") CompletedSessions++;
        return true;
    }
    public void NextPhase()
    {
        if (Mode != "Pomodoro") return;
        Phase = Phase == "Focus" ? "Break" : "Focus";
        RemainingSeconds = (Phase == "Focus" ? FocusMinutes : BreakMinutes) * 60;
        Id = Guid.NewGuid().ToString("N");
    }
}
