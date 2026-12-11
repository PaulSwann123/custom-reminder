using CustomReminder.Services;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Microsoft.UI.Xaml;
using CustomReminder.Models;

namespace CustomReminder.Views;

public sealed partial class CalendarPage : Page, IRefreshable
{
    [Microsoft.UI.Xaml.Data.Bindable]
    public class DayItem
    {
        public string Time { get; set; } = "";
        public string Title { get; set; } = "";
        public string Detail { get; set; } = "";
        public Color Color { get; set; }
        public Reminder? Reminder { get; set; }
    }

    public CalendarPage()
    {
        this.InitializeComponent();
        Loaded += (_, _) =>
        {
            Calendar.SelectedDates.Add(DateTimeOffset.Now);
            ShowDay(DateTime.Today);
        };
    }

    public void Refresh() => ShowDay(
        Calendar.SelectedDates.Count > 0 ? Calendar.SelectedDates[0].Date : DateTime.Today);

    private void Calendar_SelectedDatesChanged(CalendarView sender, CalendarViewSelectedDatesChangedEventArgs args)
    {
        if (args.AddedDates.Count > 0) ShowDay(args.AddedDates[0].Date);
    }

    private void ShowDay(DateTime date)
    {
        SelectedDateText.Text = date.ToString("dddd, d MMMM yyyy");
        var items = new List<DayItem>();
        foreach (var r in App.Scheduler.Snapshot().Where(x => x.IsEnabled))
        {
            foreach (var t in RecurrenceEngine.OccurrencesOn(r, date))
            {
                items.Add(new DayItem
                {
                    Time = t.ToString("HH:mm"),
                    Title = r.IsMedication ? $"💊 {r.Title}" : r.Title,
                    Detail = r.CategoryName,
                    Color = ParseColor(r.CategoryColor),
                    Reminder = r
                });
            }
        }
        DayList.ItemsSource = items.OrderBy(i => i.Time).ToList();
    }

    private void Day_Click(object sender, ItemClickEventArgs e)
    {
        if ((e.ClickedItem as DayItem)?.Reminder is { } reminder) App.MainWindowInstance?.OpenEditor(reminder);
    }
    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var day = Calendar.SelectedDates.Count > 0 ? Calendar.SelectedDates[0].Date : DateTime.Today;
        App.MainWindowInstance?.OpenEditor(new Reminder { Start = day.AddHours(9) > DateTime.Now ? day.AddHours(9) : DateTime.Now.AddMinutes(5) });
    }
    private void Layout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DayPanel is null) return;
        var narrow = e.NewSize.Width < 720;
        Grid.SetRow(DayPanel, narrow ? 1 : 0);
        Grid.SetColumn(DayPanel, narrow ? 0 : 1);
        Grid.SetColumnSpan(DayPanel, narrow ? 2 : 1);
    }

    private static Color ParseColor(string hex)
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
