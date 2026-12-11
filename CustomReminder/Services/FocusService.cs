using System.Text.Json;
using Microsoft.UI.Xaml;

namespace CustomReminder.Services;

public sealed class FocusService : IDisposable
{
    public TimerState State { get; private set; }
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    public event Action? Changed;
    public FocusService()
    {
        State = new();
        Reload();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }
    public void Reload()
    {
        try { State = JsonSerializer.Deserialize<TimerState>(App.Settings.Get("FocusTimer", "{}")) ?? new(); }
        catch { State = new(); }
        Changed?.Invoke();
    }
    public void Save()
    {
        App.Settings.Set("FocusTimer", JsonSerializer.Serialize(State));
        Changed?.Invoke();
    }
    public void Reset(string mode, int minutes = 25, int breakMinutes = 5)
    {
        State = new() { Mode = mode, RemainingSeconds = minutes * 60, FocusMinutes = minutes, BreakMinutes = breakMinutes };
        Save();
    }
    private void Tick()
    {
        var deadline = State.DeadlineUtc;
        if (State.FinishIfDue(DateTimeOffset.UtcNow))
        {
            // Persist completion before delivery so reopening cannot duplicate it.
            App.Database.Atomic(() =>
            {
                App.Database.SetSetting("FocusTimer", JsonSerializer.Serialize(State));
                if (State.Mode == "Pomodoro" && State.Phase == "Focus")
                    App.Database.RecordActivity(State.Id, "Focus", (deadline ?? DateTimeOffset.Now).LocalDateTime, State.FocusMinutes);
            });
            App.Notifications.ShowToast(new(), $"{State.Mode} complete", State.Mode == "Pomodoro"
                ? $"{State.Phase} finished. Start the next phase when ready." : "Your countdown has finished.");
            _ = App.Audio.PlayOnceAsync(new());
        }
        Changed?.Invoke();
    }
    public void Dispose() => _timer.Stop();
}
