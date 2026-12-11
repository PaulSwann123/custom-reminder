using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace CustomReminder.Views;

public sealed partial class PremiumPage : Page, IRefreshable
{
    private static readonly (string Feature, string Free, string Premium)[] Rows =
    {
        ("Active reminders",           "Up to 5",   "Unlimited"),
        ("Scheduling ahead",           "48 hours",  "Any time"),
        ("Recurring / repeat alarms",  "—",         "✓"),
        ("Standard notifications",     "✓",         "✓"),
        ("Snooze",                     "✓",         "✓"),
        ("Light / dark themes",        "✓",         "✓"),
        ("Categories & colour coding", "✓",         "✓"),
        ("Custom app colour palettes", "—",         "Any RGB colour"),
        ("Per-reminder notification colours", "—",   "Any RGB colour"),
        ("Calendar & history",         "✓",         "✓"),
        ("Custom MP3 / WAV sounds",    "—",         "✓"),
        ("Text-to-speech reminders",   "—",         "✓"),
        ("Full-screen notifications",  "—",         "✓"),
        ("Persistent alarms",          "—",         "✓"),
        ("Advance notifications",      "1",         "Multiple"),
        ("Medication tracking",        "—",         "✓"),
        ("Custom snooze per reminder", "—",         "✓"),
        ("Future feature updates",     "—",         "✓"),
        ("Tasks, checklists & notes",   "Yes",       "Yes"),
        ("Countdown & stopwatch",      "Yes",       "Yes"),
        ("Routines, habits & Pomodoro","—",         "Yes"),
        ("Sticky notes & templates",   "—",         "Yes"),
        ("Fonts, spacing & dashboard", "—",         "Yes"),
        ("Backup & restoration",       "—",         "Yes"),
        ("Productivity statistics",    "Today",     "Daily + weekly"),
        ("Quiet hours & gradual audio","—",         "Yes"),
    };

    public PremiumPage()
    {
        this.InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    public void Refresh() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        BuildTable();
        UpdateOwned();

        var monthly = await App.Licensing.GetPriceTextAsync(LicensingService.MonthlyOfferToken, "£1.99");
        var yearly = await App.Licensing.GetPriceTextAsync(LicensingService.YearlyOfferToken, "£10.99");
        BuyButtonText.Text = $"Monthly — {monthly}/month";
        BuyYearlyButtonText.Text = $"Yearly — {yearly}/year";
    }

    private void UpdateOwned()
    {
        var premium = App.Licensing.IsPremium;
        OwnedBanner.Visibility = premium ? Visibility.Visible : Visibility.Collapsed;
        BuyButton.Visibility = premium ? Visibility.Collapsed : Visibility.Visible;
        BuyYearlyButton.Visibility = premium ? Visibility.Collapsed : Visibility.Visible;
        if (App.Licensing.IsDevelopmentPreview) StatusText.Text = "Premium development preview. No Store purchase has been recorded.";
    }

    private void BuildTable()
    {
        var grid = CompareGrid;
        // Remove any previously generated rows (keep the header row 0).
        var extra = grid.Children.Where(c => Grid.GetRow((FrameworkElement)c) > 0).ToList();
        foreach (var c in extra) grid.Children.Remove(c);
        while (grid.RowDefinitions.Count > 1 + Rows.Length)
            grid.RowDefinitions.RemoveAt(grid.RowDefinitions.Count - 1);
        while (grid.RowDefinitions.Count < 1 + Rows.Length)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < Rows.Length; i++)
        {
            var (feature, free, premium) = Rows[i];
            var row = i + 1;
            grid.Children.Add(new TextBlock { Text = feature, VerticalAlignment = VerticalAlignment.Center }
                .WithRow(row).WithColumn(0));
            grid.Children.Add(new TextBlock
            {
                Text = free, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center
            }.WithRow(row).WithColumn(1));
            grid.Children.Add(new TextBlock
            {
                Text = premium, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
                VerticalAlignment = VerticalAlignment.Center
            }.WithRow(row).WithColumn(2));
        }
    }

    private void Buy_Click(object sender, RoutedEventArgs e) => _ = PurchaseAsync(LicensingService.MonthlyOfferToken);
    private void BuyYearly_Click(object sender, RoutedEventArgs e) => _ = PurchaseAsync(LicensingService.YearlyOfferToken);

    private async Task PurchaseAsync(string offerToken)
    {
        BuyButton.IsEnabled = false;
        BuyYearlyButton.IsEnabled = false;
        StatusText.Text = "Contacting the Microsoft Store…";
        var outcome = await App.Licensing.PurchaseAsync(offerToken);
        switch (outcome)
        {
            case LicensingService.PurchaseOutcome.Purchased:
                StatusText.Text = "Purchase complete — Premium unlocked. Enjoy!";
                break;
            case LicensingService.PurchaseOutcome.AlreadyOwned:
                StatusText.Text = "You already own Premium — licence applied.";
                break;
            case LicensingService.PurchaseOutcome.Cancelled:
                StatusText.Text = "Purchase cancelled.";
                break;
            default:
                StatusText.Text = App.HasPackageIdentity
                    ? "Purchase unavailable right now. Check your Store connection and try again."
                    : "Purchases require the Microsoft Store (MSIX) version of the app.";
                break;
        }
        UpdateOwned();
        App.MainWindowInstance?.SetPremiumNavText();
        BuyButton.IsEnabled = true;
        BuyYearlyButton.IsEnabled = true;
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Checking for an existing Premium licence…";
        var outcome = await App.Licensing.RestoreAsync();
        StatusText.Text = outcome == LicensingService.PurchaseOutcome.AlreadyOwned
            ? "Premium licence restored."
            : "No Premium licence found on this Microsoft account.";
        UpdateOwned();
        App.MainWindowInstance?.SetPremiumNavText();
    }
}

internal static class GridExtensions
{
    public static T WithRow<T>(this T element, int row) where T : FrameworkElement
    {
        Grid.SetRow(element, row);
        return element;
    }

    public static T WithColumn<T>(this T element, int column) where T : FrameworkElement
    {
        Grid.SetColumn(element, column);
        return element;
    }
}
