using Microsoft.UI.Xaml.Controls;
namespace CustomReminder.Views;

public sealed class StatisticsPage : Page, IRefreshable
{
    private readonly StackPanel _panel = new() { Spacing = 18 };
    public StatisticsPage() { Content = Ui.PageContent(_panel); Loaded += (_, _) => Refresh(); }
    public void Refresh()
    {
        _panel.Children.Clear();
        _panel.Children.Add(Ui.Text("Productivity statistics", 30));
        var start = Ui.Premium() ? DateTime.Today.AddDays(-6) : DateTime.Today;
        var activity = App.Database.GetActivity(start, DateTime.Today);
        _panel.Children.Add(Ui.Text(Ui.Premium() ? "Last seven days · based on recorded completions" : "Today · based on recorded completions", 18));
        _panel.Children.Add(Ui.Card(Ui.Stack(
            Ui.Text($"{activity.Where(a => a.Kind == "Task").Sum(a => a.Count)} tasks completed", 22),
            Ui.Text($"{activity.Where(a => a.Kind == "Focus").Sum(a => a.Minutes)} minutes of completed focus"),
            Ui.Text($"{activity.Where(a => a.Kind is "Habit" or "Routine").Sum(a => a.Count)} habit / routine completions"))));
        var max = Math.Max(1, activity.GroupBy(a => a.Day).Select(g => g.Sum(a => a.Count)).DefaultIfEmpty().Max());
        for (var day = start; day <= DateTime.Today; day = day.AddDays(1))
        {
            var count = activity.Where(a => a.Day == day.ToString("yyyy-MM-dd")).Sum(a => a.Count);
            _panel.Children.Add(Ui.Stack(Ui.Text($"{day:ddd, d MMM} · {count} completions"),
                new ProgressBar { Minimum = 0, Maximum = max, Value = count }));
        }
        foreach (var a in activity) _panel.Children.Add(Ui.Text(a.Display));
        if (!Ui.Premium()) _panel.Children.Add(Ui.Upgrade("Weekly statistics"));
    }
}
