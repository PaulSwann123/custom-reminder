using CustomReminder.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed class StickyNoteWindow : Window
{
    private static readonly Dictionary<string, StickyNoteWindow> Open = new();
    private readonly ProductivityItem _item;
    private readonly TextBox _text;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private StickyNoteWindow(ProductivityItem item)
    {
        _item = item;
        Title = item.Title;
        _text = new() { Text = item.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            Header = "Note · saved automatically", MinHeight = 180 };
        _text.TextChanged += (_, _) => { _saveTimer.Stop(); _saveTimer.Start(); };
        _saveTimer.Tick += (_, _) => Save();
        var panel = Ui.Stack(Ui.Text(item.Title, 20), _text,
            Ui.Text("Close this window to unpin. Your note stays in the workspace."));
        Content = Ui.PageContent(panel);
        App.ApplyTheme((FrameworkElement)Content);
        AppWindow.Resize(new(360, 360));
        Closed += (_, _) =>
        {
            Save();
            // Read the latest record so editing the title elsewhere cannot be overwritten.
            var current = App.Database.GetItems(ProductivityKind.Note).Find(i => i.Id == item.Id);
            if (current is not null) { current.Pinned = false; App.Database.SaveItem(current); }
            Open.Remove(item.Id);
        };
    }
    private void Save()
    {
        _saveTimer.Stop();
        var current = App.Database.GetItems(ProductivityKind.Note).Find(i => i.Id == _item.Id);
        if (current is null) return;
        current.Body = _text.Text;
        App.Database.SaveItem(current);
    }
    public static void ShowNote(ProductivityItem item)
    {
        if (Open.TryGetValue(item.Id, out var existing)) { existing.Activate(); return; }
        var window = new StickyNoteWindow(item); Open[item.Id] = window; window.Activate();
    }
    public static void CloseNote(string id) { if (Open.TryGetValue(id, out var window)) window.Close(); }
    public static void CloseAll() { foreach (var window in Open.Values.ToList()) window.Close(); }
    public static void SetVisible(bool visible)
    {
        foreach (var window in Open.Values) { if (visible) window.AppWindow.Show(); else window.AppWindow.Hide(); }
    }
}
