using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed class FocusPage : Page, IRefreshable
{
    private readonly ComboBox _mode = new() { Header = "Tool", ItemsSource = new[] { "Countdown", "Stopwatch", "Pomodoro" } };
    private readonly NumberBox _minutes = new() { Header = "Countdown / focus minutes", Minimum = 1, Maximum = 1440, Value = 25, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
    private readonly NumberBox _break = new() { Header = "Break minutes", Minimum = 1, Maximum = 120, Value = 5 };
    private readonly TextBlock _clock = Ui.Text("", 64);
    private readonly TextBlock _phase = Ui.Text("", 20);
    private readonly TextBlock _status = Ui.Text("");
    private readonly TextBlock _laps = Ui.Text("");
    private readonly StackPanel _controls = new() { Spacing = 16 };
    private readonly StackPanel _panel = new() { Spacing = 18 };
    public FocusPage()
    {
        _mode.SelectedItem = App.Focus.State.Mode;
        _minutes.Value = App.Focus.State.FocusMinutes;
        _break.Value = App.Focus.State.BreakMinutes;
        _mode.SelectionChanged += (_, _) =>
        {
            var mode = _mode.SelectedItem as string ?? "Countdown";
            if (!App.Focus.State.Running && (mode != "Pomodoro" || Ui.Premium()))
                App.Focus.Reset(mode, double.IsNaN(_minutes.Value) ? 25 : (int)_minutes.Value,
                    double.IsNaN(_break.Value) ? 5 : (int)_break.Value);
            Refresh();
        };
        _controls.Children.Add(Ui.Row(_minutes, _break));
        _controls.Children.Add(Ui.Row(Ui.Button("Start / resume", Start, true), Ui.Button("Pause", () => {
            App.Focus.State.Pause(DateTimeOffset.UtcNow); App.Focus.Save();
        }), Ui.AsyncButton("Reset", Reset)));
        _controls.Children.Add(Ui.Row(Ui.Button("Next phase", () => {
            if (App.Focus.State.Mode != "Pomodoro" || !Ui.Premium()) return;
            if (App.Focus.State.Running) throw new InvalidOperationException("Pause before changing phase.");
            App.Focus.State.NextPhase(); App.Focus.Save();
        }), Ui.Button("Record lap", () => {
            if (App.Focus.State.Mode != "Stopwatch") return;
            App.Focus.State.Laps.Add(App.Focus.State.Value(DateTimeOffset.UtcNow)); App.Focus.Save();
        })));
        Content = Ui.PageContent(_panel);
        Loaded += (_, _) => { App.Focus.Changed += UpdateClock; Refresh(); };
        Unloaded += (_, _) => App.Focus.Changed -= UpdateClock;
    }
    public void Refresh()
    {
        _panel.Children.Clear();
        _panel.Children.Add(Ui.Text("Focus & time", 30));
        _panel.Children.Add(Ui.Text("Timers keep running in the tray. Paused timers resume where you left them."));
        _panel.Children.Add(_mode);
        _panel.Children.Add(_phase); _panel.Children.Add(_clock);
        if (_mode.SelectedItem as string == "Pomodoro" && !Ui.Premium()) _panel.Children.Add(Ui.Upgrade("Pomodoro sessions"));
        else _panel.Children.Add(_controls);
        _panel.Children.Add(_status); _panel.Children.Add(_laps);
        UpdateClock();
    }
    private void UpdateClock()
    {
        var state = App.Focus.State;
        var time = TimeSpan.FromSeconds(Math.Min(state.Value(DateTimeOffset.UtcNow), TimeSpan.MaxValue.TotalSeconds / 2));
        _clock.Text = $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
        _phase.Text = $"{state.Mode}" + (state.Mode == "Pomodoro" ? $" · {state.Phase} · {state.CompletedSessions} focus sessions" : "");
        _status.Text = state.Running ? "Running" : state.RemainingSeconds == 0 && state.Mode != "Stopwatch" ? "Finished" : "Ready / paused";
        _laps.Text = string.Join("\n", state.Laps.Select((s, i) => $"Lap {i + 1}: {TimeSpan.FromSeconds(s):hh\\:mm\\:ss}"));
    }
    private void Start()
    {
        var mode = _mode.SelectedItem as string ?? "Countdown";
        if (mode == "Pomodoro" && !Ui.Premium()) return;
        if (App.Focus.State.Mode != mode) throw new InvalidOperationException("Reset the timer to switch tools.");
        if (App.Focus.State.Mode != "Stopwatch" && App.Focus.State.RemainingSeconds <= 0)
            throw new InvalidOperationException("Reset the countdown or choose the next Pomodoro phase.");
        if (!App.Focus.State.Running && App.Focus.State.RemainingSeconds == App.Focus.State.FocusMinutes * 60)
        {
            App.Focus.State.FocusMinutes = double.IsNaN(_minutes.Value) ? 25 : (int)_minutes.Value;
            App.Focus.State.RemainingSeconds = App.Focus.State.FocusMinutes * 60;
        }
        App.Focus.State.Start(DateTimeOffset.UtcNow); App.Focus.Save();
    }
    private async Task Reset()
    {
        if (App.Focus.State.Running && !await Ui.Confirm(XamlRoot, "Reset running timer?", "The current session will not count as completed.", "Reset")) return;
        var minutes = double.IsNaN(_minutes.Value) ? 25 : (int)_minutes.Value;
        var rest = double.IsNaN(_break.Value) ? 5 : (int)_break.Value;
        App.Focus.Reset(_mode.SelectedItem as string ?? "Countdown", minutes, rest);
    }
}
