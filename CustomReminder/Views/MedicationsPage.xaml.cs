using CustomReminder.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed partial class MedicationsPage : Page, IRefreshable
{
    public MedicationsPage()
    {
        this.InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        PremiumInfoBar.IsOpen = !App.Licensing.IsPremium;
        var meds = App.Scheduler.Snapshot().Where(r => r.IsMedication).ToList();
        MedList.ItemsSource = meds;
        NoMedsText.Visibility = meds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var doses = App.Database.GetMedicationLog();
        DoseList.ItemsSource = doses;

        var taken = doses.Count(d => d.Status == nameof(DoseStatus.Taken));
        AdherenceText.Text = doses.Count == 0
            ? "No doses logged yet."
            : $"{doses.Count} doses logged — {taken} taken ({taken * 100 / doses.Count}%), " +
              $"{doses.Count(d => d.Status == nameof(DoseStatus.Skipped))} skipped, " +
              $"{doses.Count(d => d.Status == nameof(DoseStatus.Missed))} missed.";
    }

    private void Premium_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.NavigateTo("premium");

    private async void LogTaken_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        if ((sender as FrameworkElement)?.Tag is not Reminder r) return;
        var occurrences = App.Database.GetOccurrences(r.Id, false)
            .Where(o => Services.ScheduleClock.ToInstant(r, o.WallTime) <= DateTimeOffset.Now && o.Status != "Cancelled")
            .OrderByDescending(o => o.WallTime).Take(100).ToList();
        if (occurrences.Count == 0) { await Ui.Message(XamlRoot, "No doses due yet", "Scheduled occurrences will appear here after their due time."); return; }
        var dates = new ComboBox { Header = "Scheduled dose", ItemsSource = occurrences.Select(o => o.WallTime.ToString("g")).ToList(), SelectedIndex = 0 };
        var status = new ComboBox { Header = "Status", ItemsSource = new[] { "Taken", "Skipped", "Missed" }, SelectedIndex = 0 };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = r.MedicationName,
            Content = Ui.Stack(Ui.Text("Choose the scheduled dose. Saving replaces any previous status for that occurrence."), dates, status),
            PrimaryButtonText = "Save status", CloseButtonText = "Cancel" };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            var occurrence = occurrences[dates.SelectedIndex].WallTime;
            App.Scheduler.LogDose(r, occurrence, (DoseStatus)status.SelectedIndex);
            App.Scheduler.Acknowledge(r, occurrence);
            App.Current.CloseAlarm(r.Id);
            Refresh();
        }
        catch (Exception ex) { await Ui.Error(XamlRoot, ex); }
    }

    private void NewMedication_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        App.MainWindowInstance?.OpenEditor(new Reminder { IsMedication = true, Start = DateTime.Now.AddMinutes(5), Recurrence = RecurrenceType.Days });
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Reminder r) return;
        var dialog = new ReminderEditorDialog(r) { XamlRoot = this.XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && dialog.Result is Reminder updated)
        {
            App.Scheduler.Upsert(updated);
            Refresh();
        }
    }
}
