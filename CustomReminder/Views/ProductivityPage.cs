using System.Collections.ObjectModel;
using System.Text.Json;
using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace CustomReminder.Views;

public sealed class ProductivityPage : Page, IRefreshable
{
    private readonly ComboBox _kind = new() { Header = "Workspace", ItemsSource = new[] { "Tasks", "Routines", "Habits", "Notes" }, SelectedIndex = 0 };
    private readonly TextBox _search = new() { PlaceholderText = "Search this workspace", MinWidth = 180 };
    private readonly ListView _list = new() { SelectionMode = ListViewSelectionMode.Single, CanDragItems = true, AllowDrop = true, CanReorderItems = true, IsItemClickEnabled = true };
    private readonly Grid _body = new();
    private readonly TextBlock _status = Ui.Text("");
    private readonly ProductivityService _service = new(App.Database);
    private ProductivityItem? _deleted;
    private bool _refreshing;
    private ProductivityKind Kind => _kind.SelectedIndex switch { 1 => ProductivityKind.Routine, 2 => ProductivityKind.Habit, 3 => ProductivityKind.Note, _ => ProductivityKind.Task };
    private bool Available => Kind is ProductivityKind.Task or ProductivityKind.Note || Ui.Premium();

    public ProductivityPage()
    {
        _list.ItemTemplate = (DataTemplate)Application.Current.Resources["ProductivityItemTemplate"];
        _list.ItemClick += async (_, e) => await Edit((ProductivityItem)e.ClickedItem);
        _kind.SelectionChanged += (_, _) => Refresh();
        _search.TextChanged += (_, _) => Refresh();
        _list.DragItemsCompleted += (_, _) =>
        {
            if (_refreshing || _list.ItemsSource is not ObservableCollection<ProductivityItem> items) return;
            App.Database.Atomic(() => { var order = 0; foreach (var item in items) { item.Order = order++; App.Database.SaveItem(item); } });
            _status.Text = "Order saved.";
        };
        ToolTipService.SetToolTip(_list, "Open an item to edit its checklist. Drag items to reorder.");
        var menu = new MenuFlyout();
        var edit = new MenuFlyoutItem { Text = "Edit selected item" };
        edit.Click += async (_, _) => { if (_list.SelectedItem is ProductivityItem item) await Edit(item); };
        var delete = new MenuFlyoutItem { Text = "Delete selected item" };
        delete.Click += async (_, _) => await DeleteSelected();
        menu.Items.Add(edit); menu.Items.Add(delete); _list.ContextFlyout = menu;
        var header = Ui.Stack(Ui.Text("Your workspace", 30), Ui.Text("Keep tasks, routines, habits and ideas together."),
            Ui.Row(_kind, _search),
            Ui.Row(Ui.AsyncButton("New item", () => Edit(null), true),
                Ui.Button("Complete / undo", ToggleComplete),
                Ui.AsyncButton("Delete", DeleteSelected),
                Ui.Button("Undo delete", UndoDelete)));
        var grid = new Grid { Padding = new Thickness(24), RowSpacing = 16 };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.Children.Add(header);
        Grid.SetRow(_body, 1); grid.Children.Add(_body);
        Grid.SetRow(_status, 2); grid.Children.Add(_status);
        Content = grid;
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            _body.Children.Clear();
            if (!Available) { _body.Children.Add(Ui.Upgrade(Kind.ToString())); return; }
            var items = App.Database.GetItems(Kind);
            foreach (var item in items) _service.ResetRoutineForDay(item, DateTime.Today);
            items = items.Where(i => $"{i.Title} {i.Body}".Contains(_search.Text, StringComparison.OrdinalIgnoreCase)).ToList();
            _list.ItemsSource = new ObservableCollection<ProductivityItem>(items);
            _body.Children.Add(_list);
            if (items.Count == 0) _body.Children.Add(Ui.Text("Nothing here yet. Create an item to get started."));
            _status.Text = $"{items.Count} items · {items.Count(i => i.CompletedUtc.HasValue || i.DoneToday)} complete" +
                (Kind is ProductivityKind.Habit or ProductivityKind.Routine ? " today" : "") + " · Drag to reorder";
        }
        finally { _refreshing = false; }
    }

    private void ToggleComplete()
    {
        if (!Available || _list.SelectedItem is not ProductivityItem item || item.Kind == ProductivityKind.Note) return;
        if (item.Kind is ProductivityKind.Habit or ProductivityKind.Routine && item.WeekDays.Count > 0 && !item.WeekDays.Contains(DateTime.Today.DayOfWeek))
            throw new InvalidOperationException("This item is not scheduled for today.");
        var done = item.Kind is ProductivityKind.Habit or ProductivityKind.Routine ? item.DoneToday : item.CompletedUtc.HasValue;
        _service.SetCompleted(item, !done, DateTime.Today);
        Refresh();
    }

    private async Task DeleteSelected()
    {
        if (!Available || _list.SelectedItem is not ProductivityItem item) return;
        if (!await Ui.Confirm(XamlRoot, "Delete item?", $"Delete “{item.Title}”? You can undo this until leaving this page.", "Delete")) return;
        _deleted = item;
        App.Database.DeleteItem(item.Id);
        StickyNoteWindow.CloseNote(item.Id);
        Refresh();
        _status.Text = "Item deleted. Undo delete is available.";
    }
    private void UndoDelete()
    {
        if (_deleted is null) return;
        App.Database.SaveItem(_deleted); _deleted = null; Refresh();
    }

    public async Task Edit(ProductivityItem? original)
    {
        if (!Available) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var item = original is null ? new ProductivityItem { Kind = Kind, Order = App.Database.GetItems(Kind).Count }
            : JsonSerializer.Deserialize<ProductivityItem>(JsonSerializer.Serialize(original))!;
        var title = new TextBox { Header = "Title", Text = item.Title, MaxLength = 200 };
        var body = new TextBox { Header = item.Kind == ProductivityKind.Note ? "Note" : "Details", Text = item.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100, MaxHeight = 200 };
        var due = new CalendarDatePicker { Header = "Optional due date" };
        if (item.Due.HasValue) due.Date = new DateTimeOffset(item.Due.Value);
        var priority = new ComboBox { Header = "Priority", ItemsSource = Enum.GetNames<ReminderPriority>(), SelectedIndex = (int)item.Priority };
        var steps = Ui.Stack();
        void AddStep(ChecklistItem step)
        {
            var check = new CheckBox { Content = step.Text, IsChecked = step.Done };
            check.Checked += (_, _) => step.Done = true;
            check.Unchecked += (_, _) => step.Done = false;
            var remove = Ui.Button("Remove", () => { item.Checklist.Remove(step); steps.Children.Clear(); foreach (var s in item.Checklist.ToList()) AddStep(s); });
            steps.Children.Add(Ui.Row(check, remove));
        }
        foreach (var step in item.Checklist) AddStep(step);
        var newStep = new TextBox { PlaceholderText = "New checklist step or subtask" };
        var add = Ui.Button("Add step", () => {
            if (string.IsNullOrWhiteSpace(newStep.Text)) return;
            var step = new ChecklistItem { Text = newStep.Text.Trim() };
            item.Checklist.Add(step); AddStep(step); newStep.Text = "";
        });
        var days = new List<CheckBox>();
        var daysPanel = Ui.Stack(Ui.Text("Scheduled days (none selected means every day)"));
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var check = new CheckBox { Content = day.ToString(), Tag = day, IsChecked = item.WeekDays.Contains(day) };
            days.Add(check); daysPanel.Children.Add(check);
        }
        var pin = new CheckBox { Content = "Open as a sticky note on the desktop", IsChecked = item.Pinned, IsEnabled = Ui.Premium() };
        var panel = Ui.Stack(title, body);
        if (item.Kind == ProductivityKind.Task) { panel.Children.Add(due); panel.Children.Add(priority); }
        if (item.Kind is ProductivityKind.Task or ProductivityKind.Routine)
        { panel.Children.Add(steps); panel.Children.Add(newStep); panel.Children.Add(add); }
        if (item.Kind is ProductivityKind.Habit or ProductivityKind.Routine) panel.Children.Add(daysPanel);
        if (item.Kind == ProductivityKind.Habit)
            panel.Children.Add(Ui.Text($"Current streak: {_service.HabitStreak(item, DateTime.Today)} scheduled days"));
        if (item.Kind == ProductivityKind.Note) panel.Children.Add(pin);
        var error = Ui.Text(""); panel.Children.Add(error);
        var dialog = new ContentDialog { XamlRoot = XamlRoot ?? (App.MainWindowInstance?.Content as FrameworkElement)?.XamlRoot, Title = original is null ? $"New {item.Kind.ToString().ToLowerInvariant()}" : "Edit item",
            Content = new ScrollViewer { Content = panel, MaxHeight = 500, MinWidth = 300 },
            PrimaryButtonText = "Save", CloseButtonText = "Cancel" };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { e.Cancel = true; error.Text = "Enter a title."; }
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        item.Title = title.Text.Trim(); item.Body = body.Text;
        item.Due = due.Date?.Date; item.Priority = (ReminderPriority)Math.Max(0, priority.SelectedIndex);
        item.WeekDays = days.Where(c => c.IsChecked == true).Select(c => (DayOfWeek)c.Tag).ToList();
        item.Pinned = pin.IsChecked == true && Ui.Premium();
        App.Database.SaveItem(item);
        if (item.Kind == ProductivityKind.Note)
        {
            if (item.Pinned) StickyNoteWindow.ShowNote(item);
            else StickyNoteWindow.CloseNote(item.Id);
        }
        Refresh();
        _status.Text = "Saved.";
    }
}
