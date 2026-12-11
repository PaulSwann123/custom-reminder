using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed partial class HistoryPage : Page, IRefreshable
{
    public HistoryPage()
    {
        this.InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        if (HistoryList is null) return;
        var filter = (FilterCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        HistoryList.ItemsSource = App.Database.GetLogs(
            500, string.IsNullOrEmpty(filter) ? null : filter);
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e) => Refresh();

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ContentDialog
        {
            Title = "Clear history",
            Content = "Delete all history entries?",
            PrimaryButtonText = "Clear",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            App.Database.ClearLogs();
            Refresh();
        }
    }
}
