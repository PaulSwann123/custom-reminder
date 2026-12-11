using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed partial class RemindersPage : Page, IRefreshable
{
    private bool _refreshing;
    private bool _ready;
    private bool _editorOpen;
    private List<Reminder> _deleted = new();

    public RemindersPage()
    {
        this.InitializeComponent();
        Loaded += (_, _) => { _ready = true; Refresh(); };
    }

    public void Refresh()
    {
        if (!_ready) return;
        _refreshing = true;
        try
        {
            var query = App.Scheduler.Snapshot().Where(r =>
                $"{r.Title} {r.Message} {r.CategoryName} {r.TagsText}".Contains(SearchBox.Text, StringComparison.OrdinalIgnoreCase));
            query = FilterCombo.SelectedIndex switch {
                1 => query.Where(r => r.IsEnabled), 2 => query.Where(r => !r.IsEnabled),
                3 => query.Where(r => r.Options.Priority >= ReminderPriority.High),
                4 => query.Where(r => r.IsMedication), _ => query
            };
            var items = (SortCombo.SelectedIndex switch {
                1 => query.OrderBy(r => r.Title),
                2 => query.OrderByDescending(r => r.Options.Priority),
                _ => query.OrderBy(r => r.SnoozeUntil ?? r.NextTrigger ?? DateTime.MaxValue)
            }).ToList();
            var selected = RemindersList.SelectedItems.Cast<Reminder>().Select(r => r.Id).ToHashSet();
            RemindersList.ItemsSource = items;
            foreach (var r in items.Where(r => selected.Contains(r.Id))) RemindersList.SelectedItems.Add(r);
            EmptyState.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var enabled = items.Count(r => r.IsEnabled);
            StatusText.Text = App.Licensing.IsPremium
                ? $"{items.Count} reminder(s) — {enabled} enabled — Premium"
                : $"{items.Count} reminder(s) — {enabled}/{Services.LicensingService.FreeReminderLimit} active (free)";
        }
        finally { _refreshing = false; }
    }

    private async void NewButton_Click(object sender, RoutedEventArgs e) => await ShowEditor(null);

    public async Task ShowEditor(Reminder? existing)
    {
        if (_editorOpen) return;
        // Home, tray and keyboard actions may navigate here before this Page is loaded.
        // The window's root is already attached and is the stable owner of every dialog.
        var root = XamlRoot ?? (App.MainWindowInstance?.Content as FrameworkElement)?.XamlRoot;
        if (root is null) return;
        _editorOpen = true;
        try
        {
            var dialog = new ReminderEditorDialog(existing) { XamlRoot = root };
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && dialog.Result is Reminder r)
            {
                App.Scheduler.Upsert(r);
                Refresh();
                StatusText.Text = "Reminder saved.";
            }
        }
        catch (Exception ex) { await Ui.Error(root, ex); }
        finally { _editorOpen = false; }
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Reminder r) await ShowEditor(r);
    }

    private async void Enabled_Toggled(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        if ((sender as FrameworkElement)?.Tag is Reminder r && sender is ToggleSwitch ts)
        {
            if (r.IsEnabled == ts.IsOn) return;
            if (ts.IsOn && !App.Licensing.CanEnableReminder(App.Scheduler.Snapshot(), r))
            {
                _refreshing = true;
                ts.IsOn = false;
                _refreshing = false;
                var dlg = new ContentDialog
                {
                    Title = "Free version limit",
                    Content = $"The free version supports up to {Services.LicensingService.FreeReminderLimit} " +
                              "active reminders. Upgrade to Premium for unlimited reminders.",
                    PrimaryButtonText = "View Premium",
                    CloseButtonText = "Not now",
                    XamlRoot = this.XamlRoot
                };
                if (await dlg.ShowAsync() == ContentDialogResult.Primary)
                    App.MainWindowInstance?.NavigateTo("premium");
                return;
            }
            App.Scheduler.SetEnabled(r, ts.IsOn);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Reminder r) return;

        var confirm = new ContentDialog
        {
            Title = "Delete reminder",
            Content = $"Delete \"{r.Title}\"? Undo is available until you leave this page.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            _deleted = new() { r.Copy() };
            App.Scheduler.Delete(r);
            Refresh();
            StatusText.Text = "Reminder deleted. Use Undo delete to restore.";
        }
    }

    private void Filter_Changed(object sender, TextChangedEventArgs e) => Refresh();
    private void Sort_Changed(object sender, SelectionChangedEventArgs e) => Refresh();
    private void SelectAll_Click(object sender, RoutedEventArgs e) => RemindersList.SelectAll();
    private async void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Reminder r) return;
        var copy = r.Duplicate();
        if (copy.Recurrence == RecurrenceType.None && copy.Start < DateTime.Now) copy.Start = DateTime.Now.AddMinutes(5);
        await ShowEditor(copy);
    }
    private void EnableSelected_Click(object sender, RoutedEventArgs e) => SetSelectedEnabled(true);
    private void DisableSelected_Click(object sender, RoutedEventArgs e) => SetSelectedEnabled(false);
    private async void SetSelectedEnabled(bool enabled)
    {
        var selected = RemindersList.SelectedItems.Cast<Reminder>().ToList();
        try
        {
            if (enabled && !App.Licensing.IsPremium &&
                App.Scheduler.Snapshot().Count(r => r.IsEnabled || selected.Any(s => s.Id == r.Id)) > LicensingService.FreeReminderLimit)
                throw new InvalidOperationException("That would exceed five active reminders. Choose fewer or upgrade.");
            foreach (var r in selected) App.Scheduler.SetEnabled(r, enabled);
            Refresh(); StatusText.Text = $"{selected.Count} reminders updated.";
        }
        catch (Exception ex) { await Ui.Error(XamlRoot, ex); }
    }
    private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = RemindersList.SelectedItems.Cast<Reminder>().ToList();
        if (selected.Count == 0) return;
        if (!await Ui.Confirm(XamlRoot, "Delete selected reminders?", $"Delete {selected.Count} reminders? Undo is available on this page.", "Delete")) return;
        _deleted = selected.Select(r => r.Copy()).ToList();
        foreach (var r in selected) App.Scheduler.Delete(r);
        Refresh(); StatusText.Text = "Reminders deleted. Undo is available.";
    }
    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_deleted.Count == 0) return;
        try
        {
            // Restore disabled to avoid unexpectedly firing old or snoozed occurrences.
            App.Scheduler.WithPaused(() => App.Database.Atomic(() => {
                foreach (var r in _deleted) App.Database.RestoreDeletedReminder(r);
            }));
            _deleted.Clear(); Refresh(); StatusText.Text = "Reminders restored, disabled. Review and enable their schedules.";
        }
        catch (Exception ex) { await Ui.Error(XamlRoot, ex); }
    }
    private async void BulkEdit_Click(object sender, RoutedEventArgs e)
    {
        var selected = RemindersList.SelectedItems.Cast<Reminder>().ToList();
        if (selected.Count == 0) return;
        var priority = new ComboBox { Header = "Priority", ItemsSource = Enum.GetNames<ReminderPriority>(), SelectedIndex = 1 };
        var category = new ComboBox { Header = "Category (leave empty to keep existing)", ItemsSource = App.Database.GetCategories(), DisplayMemberPath = "DisplayName" };
        var tags = new TextBox { Header = "Add tags (comma separated)" };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = $"Edit {selected.Count} reminders", Content = Ui.Stack(priority, category, tags),
            PrimaryButtonText = "Apply", CloseButtonText = "Cancel" };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            foreach (var r in selected)
            {
                r.Options.Priority = (ReminderPriority)priority.SelectedIndex;
                if (category.SelectedItem is Category c) r.CategoryId = c.Id;
                r.Options.Tags = r.Options.Tags.Concat(tags.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct().Take(20).ToList();
                App.Scheduler.Upsert(r);
            }
            Refresh(); StatusText.Text = "Selected reminders updated.";
        }
        catch (Exception ex) { await Ui.Error(XamlRoot, ex); }
    }
    private async void SaveTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        if (RemindersList.SelectedItems.Count != 1) { StatusText.Text = "Select one reminder to save as a template."; return; }
        var r = (Reminder)RemindersList.SelectedItems[0];
        var name = new TextBox { Header = "Template name", Text = r.Title };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Save reminder template", Content = name,
            PrimaryButtonText = "Save", CloseButtonText = "Cancel" };
        dialog.PrimaryButtonClick += (_, args) => args.Cancel = string.IsNullOrWhiteSpace(name.Text);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        App.Database.SaveItem(new() { Kind = ProductivityKind.Template, Title = name.Text.Trim(), Template = r.Copy() });
        StatusText.Text = "Template saved.";
    }
    private async void FromTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var templates = App.Database.GetItems(ProductivityKind.Template);
        if (templates.Count == 0) { StatusText.Text = "Select a reminder and choose Save template first."; return; }
        var list = new ListView { ItemsSource = templates, DisplayMemberPath = "Title", SelectionMode = ListViewSelectionMode.Single, MaxHeight = 300 };
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Choose a template", Content = list,
            PrimaryButtonText = "Use template", SecondaryButtonText = "Delete template", CloseButtonText = "Cancel" };
        var result = await dialog.ShowAsync();
        if (list.SelectedItem is not ProductivityItem item) return;
        if (result == ContentDialogResult.Secondary)
        {
            if (await Ui.Confirm(XamlRoot, "Delete template?", item.Title, "Delete")) App.Database.DeleteItem(item.Id);
            return;
        }
        if (result != ContentDialogResult.Primary || item.Template is null) return;
        var reminder = item.Template.Duplicate();
        reminder.Title = item.Template.Title; reminder.Start = DateTime.Now.AddMinutes(5); reminder.End = null;
        reminder.IsEnabled = true;
        await ShowEditor(reminder);
    }
}
