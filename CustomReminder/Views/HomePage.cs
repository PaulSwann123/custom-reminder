using System.Collections.ObjectModel;
using CustomReminder.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace CustomReminder.Views;

public sealed class DashboardCard
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public override string ToString() => Title;
}

public sealed class HomePage : Page, IRefreshable
{
    private readonly ListView _cards = new() { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
    private readonly TextBlock _edition = Ui.Text("");
    private static readonly string[] DefaultWidgets = ["Today", "Tasks", "Habits", "Focus", "Notes"];
    public HomePage()
    {
        _cards.ItemTemplate = (DataTemplate)Application.Current.Resources["DashboardCardTemplate"];
        _cards.ItemClick += (_, e) =>
        {
            var key = ((DashboardCard)e.ClickedItem).Key;
            App.MainWindowInstance?.NavigateTo(key switch { "Today" => "reminders", "Focus" => "focus", _ => "workspace" });
        };
        _cards.DragItemsCompleted += (_, _) =>
        {
            if (!Ui.Premium()) return;
            App.Settings.Set("DashboardOrder", string.Join(",", _cards.Items.Cast<DashboardCard>().Select(c => c.Key)));
        };
        Content = Ui.PageContent(Ui.Stack(Ui.Text("Make room for what matters", 32),
            Ui.Text(DateTime.Today.ToString("dddd, d MMMM yyyy"), 18), _edition,
            Ui.Row(Ui.Button("New reminder", () => App.MainWindowInstance?.OpenEditor(null), true),
                Ui.Button("Open workspace", () => App.MainWindowInstance?.NavigateTo("workspace")),
                Ui.AsyncButton("Customise dashboard", Customise)),
            _cards,
            Ui.Card(Ui.Stack(Ui.Text("Reminders work in the background", 18),
                Ui.Text("Closing the window keeps reminders running when “Keep running in the system tray” is enabled. Fully exiting stops alerts until you open the app again. Turn on automatic startup to recover after signing in."),
                Ui.Button("Background settings", () => App.MainWindowInstance?.NavigateTo("settings")))),
            Ui.AsyncButton("Take the quick tour", () => ShowTour(XamlRoot))));
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        var reminders = App.Scheduler.Snapshot().Where(r => r.IsEnabled).ToList();
        var items = App.Database.GetItems();
        var upcoming = reminders.Where(r => r.NextTrigger.HasValue).OrderBy(r => r.NextTrigger).Take(3);
        var details = new Dictionary<string, DashboardCard>
        {
            ["Today"] = new() { Key = "Today", Title = $"{reminders.Count} active reminders",
                Detail = string.Join("\n", upcoming.Select(r => $"{r.Title} · {r.NextTriggerText}")) },
            ["Tasks"] = new() { Key = "Tasks", Title = "Tasks", Detail = $"{items.Count(i => i.Kind == ProductivityKind.Task && i.CompletedUtc is null)} to do · {items.Count(i => i.Kind == ProductivityKind.Task && i.CompletedUtc?.ToLocalTime().Date == DateTime.Today)} completed today" },
            ["Habits"] = new() { Key = "Habits", Title = "Habits & routines", Detail = Ui.Premium() ? $"{items.Count(i => i.Kind is ProductivityKind.Habit or ProductivityKind.Routine && i.DoneToday)} completed today" : "Build repeatable days with Premium." },
            ["Focus"] = new() { Key = "Focus", Title = "Focus & timers", Detail = $"{App.Focus.State.Mode} · {(App.Focus.State.Running ? "Running" : "Ready")} · Open timers" },
            ["Notes"] = new() { Key = "Notes", Title = "Quick notes", Detail = $"{items.Count(i => i.Kind == ProductivityKind.Note)} saved ideas" }
        };
        var order = Ui.Premium() ? App.Settings.Get("DashboardOrder", string.Join(",", DefaultWidgets)).Split(',') : DefaultWidgets;
        _cards.ItemsSource = new ObservableCollection<DashboardCard>(order.Where(details.ContainsKey).Distinct().Select(k => details[k]));
        _cards.CanDragItems = _cards.CanReorderItems = _cards.AllowDrop = Ui.Premium();
        _edition.Text = App.Licensing.IsDevelopmentPreview ? "Premium development preview" : Ui.Premium() ? "Premium · everything unlocked" : "Free edition · five active reminders";
    }

    private async Task Customise()
    {
        if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var current = App.Settings.Get("DashboardOrder", string.Join(",", DefaultWidgets)).Split(',').ToList();
        var checks = DefaultWidgets.Select(k => new CheckBox { Content = k, IsChecked = current.Contains(k) }).ToList();
        var panel = Ui.Stack(Ui.Text("Choose dashboard cards. Drag cards on the home page to change their order."));
        foreach (var check in checks) panel.Children.Add(check);
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Your dashboard", Content = panel, PrimaryButtonText = "Save", CloseButtonText = "Cancel" };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        var selected = checks.Where(c => c.IsChecked == true).Select(c => (string)c.Content).ToList();
        App.Settings.Set("DashboardOrder", string.Join(",", current.Where(selected.Contains).Concat(selected.Except(current))));
        Refresh();
    }

    public static async Task ShowTour(XamlRoot root)
    {
        var steps = new[]
        {
            ("Welcome to Custom Reminder", "Start with a title and time. Add a repeat schedule, category and priority when you need them. Free includes five active reminders, tasks, notes and basic timers."),
            ("Keep reminders running", "Close to tray keeps the scheduler active. Fully exiting stops alerts. Enable automatic startup in Settings to recover pending and missed reminders after signing in. Windows cannot display alarms while powered off."),
            ("Organise your day", "Use the workspace for tasks and checklists. Premium adds daily routines, habits, sticky notes and Pomodoro sessions. Your work saves locally."),
            ("Make it yours", "Light, dark and system themes are free. Premium adds accents, fonts, spacing, dashboard layouts, templates, backups and weekly statistics. Ctrl+N creates a reminder; Ctrl+K searches everything; Ctrl+L locks the app when a password is set.")
        };
        foreach (var (title, text) in steps)
        {
            var result = await new ContentDialog { XamlRoot = root, Title = title, Content = Ui.Text(text),
                PrimaryButtonText = title == steps[^1].Item1 ? "Finish" : "Next", CloseButtonText = "Skip tour"
            }.ShowAsync();
            if (result != ContentDialogResult.Primary) break;
        }
        App.Settings.Set("TourSeen", "true");
    }
}
