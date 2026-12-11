using CustomReminder.Models;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace CustomReminder.Views;

/// <summary>
/// Full-screen or always-on-top alarm window. Persistent alarms stay open
/// (and keep sounding) until the user dismisses or snoozes them.
/// </summary>
public sealed partial class AlarmWindow : Window
{
    private readonly Reminder _reminder;
    private readonly DateTime _occurrence;
    private readonly Services.AudioService _audio = new(App.Settings);
    private bool _resolved;
    public void CloseForMaintenance() { _resolved = true; Close(); }

    public AlarmWindow(Reminder reminder, DateTime occurrence)
    {
        _reminder = reminder;
        _occurrence = occurrence;

        this.InitializeComponent();
        App.ApplyTheme((FrameworkElement)Content);
        AppWindow.Closing += (_, e) =>
        {
            if (_reminder.RequiresAcknowledgement && !_resolved) e.Cancel = true;
            else if (!_resolved)
            {
                if (_reminder.IsMedication) App.Scheduler.LogDose(_reminder, _occurrence, DoseStatus.Missed);
                App.Scheduler.Acknowledge(_reminder, _occurrence);
            }
        };
        Title = $"Custom Reminder — {reminder.Title}";

        var appWindow = this.AppWindow;
        if (reminder.FullScreenNotification)
        {
            appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
        else
        {
            appWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            if (appWindow.Presenter is OverlappedPresenter p)
            {
                p.IsAlwaysOnTop = true;
                p.IsMaximizable = false;
                p.IsMinimizable = false;
            }
            appWindow.Resize(new Windows.Graphics.SizeInt32(640, 480));
            CenterOnScreen(appWindow);
        }

        var colours = Services.AppearanceService.Notification(reminder);
        RootGrid.Background = Services.AppearanceService.Brush(colours.Background);
        RootGrid.BorderBrush = Services.AppearanceService.Brush(colours.Border);
        RootGrid.BorderThickness = new Thickness(1);
        HeaderBar.Background = Services.AppearanceService.Brush(colours.Accent);
        KindText.Foreground = Services.AppearanceService.Brush(Colours.ReadableText(colours.Accent));
        HeaderIcon.Foreground = KindText.Foreground;
        TitleText.Foreground = MessageText.Foreground = TimeText.Foreground = MedText.Foreground = SnoozeLabel.Foreground =
            Services.AppearanceService.Brush(colours.Text);
        foreach (var button in new[] { DismissButton, SpeakButton, SnoozeButton, TakenButton, SkippedButton, StopSoundButton })
        {
            button.Background = Services.AppearanceService.Brush(colours.Accent);
            button.Foreground = Services.AppearanceService.Brush(Colours.ReadableText(colours.Accent));
        }
        KindText.Text = reminder.IsMedication ? "MEDICATION REMINDER" :
                        reminder.FullScreenNotification ? "ALARM" : "REMINDER";
        TimeText.Text = occurrence.ToString("HH:mm");
        TitleText.Text = reminder.Title;
        MessageText.Text = string.IsNullOrWhiteSpace(reminder.Message) ? reminder.RecurrenceText : reminder.Message;

        if (reminder.IsMedication)
        {
            MedText.Text = $"💊 {reminder.MedicationName} — {reminder.Dosage}".Trim(' ', '—');
            MedText.Visibility = Visibility.Visible;
            DosePanel.Visibility = Visibility.Visible;
        }

        if (reminder.UseTts && !string.IsNullOrWhiteSpace(SpeechText()))
            SpeakButton.Visibility = Visibility.Visible;

        // "Stop sound" is only useful while something can still be sounding:
        // looping alarms or pending speech. One-shot sounds end by themselves.
        var canSound = reminder.RequiresAcknowledgement || reminder.FullScreenNotification || reminder.UseTts;
        StopSoundButton.Visibility = canSound ? Visibility.Visible : Visibility.Collapsed;

        // Pre-select the reminder's own snooze duration in the combo.
        foreach (var item in SnoozeCombo.Items)
        {
            if (item is ComboBoxItem ci && ci.Tag as string == reminder.SnoozeMinutes.ToString())
            {
                SnoozeCombo.SelectedItem = ci;
                break;
            }
        }

        this.Closed += (_, _) => _audio.Dispose();
        RootGrid.Loaded += (_, _) => Services.AppearanceService.Apply(RootGrid);

        _ = PlayAlertAsync();
    }

    private async Task PlayAlertAsync()
    {
        if (_reminder.RequiresAcknowledgement || _reminder.FullScreenNotification)
            await _audio.PlayAlarmAsync(_reminder);
        else
            await _audio.PlayOnceAsync(_reminder);

        if (_reminder.UseTts)
            await _audio.SpeakAsync(SpeechText(), _reminder);
    }

    private string SpeechText() =>
        string.IsNullOrWhiteSpace(_reminder.TtsText)
            ? $"{_reminder.Title}. {_reminder.Message}"
            : _reminder.TtsText;

    private void Speak_Click(object sender, RoutedEventArgs e) => _ = _audio.SpeakAsync(SpeechText(), _reminder);

    /// <summary>Silence the alarm sound but keep the alarm open — the user must still dismiss or snooze it.</summary>
    private void StopSound_Click(object sender, RoutedEventArgs e)
    {
        _audio.Stop();
        StopSoundButton.IsEnabled = false;
        StopSoundButton.Content = "🔇 Sound stopped";
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        _resolved = true;
        _audio.Stop();
        if (_reminder.IsMedication) App.Scheduler.LogDose(_reminder, _occurrence, DoseStatus.Missed);
        App.Scheduler.Acknowledge(_reminder, _occurrence);
        this.Close();
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        var minutes = (SnoozeCombo.SelectedItem as ComboBoxItem)?.Tag is string tag
            ? int.Parse(tag) : _reminder.SnoozeMinutes;
        if (!double.IsNaN(SnoozeCustom.Value) && SnoozeCustom.Value >= 1)
            minutes = (int)SnoozeCustom.Value;

        _resolved = true;
        _audio.Stop();
        App.Scheduler.Snooze(_reminder, _occurrence, minutes);
        this.Close();
    }

    private void Taken_Click(object sender, RoutedEventArgs e)
    {
        _resolved = true;
        _audio.Stop();
        App.Scheduler.LogDose(_reminder, _occurrence, DoseStatus.Taken);
        App.Scheduler.Acknowledge(_reminder, _occurrence);
        this.Close();
    }

    private void Skipped_Click(object sender, RoutedEventArgs e)
    {
        _resolved = true;
        _audio.Stop();
        App.Scheduler.LogDose(_reminder, _occurrence, DoseStatus.Skipped);
        App.Scheduler.Acknowledge(_reminder, _occurrence);
        this.Close();
    }

    private static void CenterOnScreen(AppWindow appWindow)
    {
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        var x = area.WorkArea.X + (area.WorkArea.Width - appWindow.Size.Width) / 2;
        var y = area.WorkArea.Y + (area.WorkArea.Height - appWindow.Size.Height) / 2;
        appWindow.Move(new Windows.Graphics.PointInt32(x, y));
    }

    internal static Color ParseColor(string hex)
    {
        try
        {
            var h = hex.TrimStart('#');
            return Color.FromArgb(
                Convert.ToByte(h.Substring(0, 2), 16),
                Convert.ToByte(h.Substring(2, 2), 16),
                Convert.ToByte(h.Substring(4, 2), 16),
                Convert.ToByte(h.Substring(6, 2), 16));
        }
        catch { return Color.FromArgb(0xFF, 0x00, 0x78, 0xD4); }
    }
}
