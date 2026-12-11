using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace CustomReminder.Views;

public sealed class PersonalisationPage : Page, IRefreshable
{
    private readonly StackPanel _panel = new() { Spacing = 20 };
    private readonly TextBlock _status = Ui.Text("");
    private bool _previewed;
    public PersonalisationPage()
    {
        Content = Ui.PageContent(_panel);
        Loaded += (_, _) => Refresh();
        // Leaving the page without pressing "Apply appearance" reverts the live preview
        // to the saved scale — the slider itself always reloads from the saved value.
        Unloaded += (_, _) =>
        {
            if (_previewed) { _previewed = false; App.MainWindowInstance?.ApplyAppearance(); }
        };
    }
    private static ComboBox Choice(string header, string[] values, string current)
    {
        var combo = new ComboBox { Header = header, ItemsSource = values, HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.SelectedItem = values.Contains(current) ? current : values[0];
        return combo;
    }
    public void Refresh()
    {
        _panel.Children.Clear();
        _panel.Children.Add(Ui.Text("Personalisation & data", 30));
        _panel.Children.Add(Ui.AsyncButton("Custom colour mode · app and notifications", async () =>
        {
            if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
            await new ColourStudioDialog { XamlRoot = XamlRoot }.ShowAsync();
        }, true));
        var fonts = Choice("Font family", new[] { "Segoe UI", "Arial", "Calibri", "Consolas", "Georgia", "Verdana" }, App.Settings.Get("FontFamily", "Segoe UI"));
        var customFont = new TextBox { Header = "Or enter an installed font family", PlaceholderText = "Font name" };
        fonts.IsEnabled = customFont.IsEnabled = Ui.Premium();
        var size = new Slider { Header = "Text size", Minimum = 90, Maximum = 150, StepFrequency = 5, Value = double.TryParse(App.Settings.Get("TextScale", "1"), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var scale) ? scale * 100 : 100 };
        // Live preview while dragging — nothing is saved until "Apply appearance" is clicked.
        // Navigating away without applying reverts the window to the saved scale.
        size.ValueChanged += (_, e) =>
        {
            _previewed = true;
            App.MainWindowInstance?.PreviewTextScale(e.NewValue / 100);
        };
        var spacing = Choice("Interface spacing", new[] { "Comfortable", "Compact", "Spacious" }, App.Settings.Get("Spacing", "Comfortable"));
        spacing.IsEnabled = Ui.Premium();
        var date = Choice("Date format", new[] { "d", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd" }, App.Settings.Get("DateFormat", "d"));
        var time = Choice("Time format", new[] { "t", "HH:mm", "h:mm tt" }, App.Settings.Get("TimeFormat", "t"));
        _panel.Children.Add(Ui.Card(Ui.Stack(Ui.Text("Make it comfortable", 22), fonts, customFont, size, spacing, date, time,
            Ui.Text("“d” and “t” follow your Windows regional settings. Text size is available in both editions."),
            Ui.Button("Apply appearance", () =>
            {
                if (Ui.Premium())
                {
                    App.Settings.Set("FontFamily", string.IsNullOrWhiteSpace(customFont.Text) ? (string)fonts.SelectedItem : customFont.Text.Trim());
                    App.Settings.Set("Spacing", (string)spacing.SelectedItem);
                }
                App.Settings.Set("TextScale", (size.Value / 100).ToString(System.Globalization.CultureInfo.InvariantCulture));
                App.Settings.Set("DateFormat", (string)date.SelectedItem);
                App.Settings.Set("TimeFormat", (string)time.SelectedItem);
                App.MainWindowInstance?.ApplyAppearance();
                _status.Text = "Appearance saved.";
            }, true))));
        var quiet = new ToggleSwitch { Header = "Quiet hours (mute alarms and speech)", IsOn = App.Settings.QuietHours };
        var from = new TimePicker { Header = "From", Time = App.Settings.QuietStart };
        var until = new TimePicker { Header = "Until", Time = App.Settings.QuietEnd };
        var exception = new CheckBox { Content = "Allow High and Urgent priorities to sound", IsChecked = App.Settings.QuietPriorityException };
        quiet.IsEnabled = from.IsEnabled = until.IsEnabled = exception.IsEnabled = Ui.Premium();
        _panel.Children.Add(Ui.Card(Ui.Stack(Ui.Text("Sound & quiet hours", 22), quiet, Ui.Row(from, until), exception,
            Ui.Button("Save quiet hours", () => {
                if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
                App.Settings.QuietHours = quiet.IsOn; App.Settings.QuietStart = from.Time; App.Settings.QuietEnd = until.Time;
                App.Settings.QuietPriorityException = exception.IsChecked == true; _status.Text = "Quiet hours saved.";
            }), Ui.AsyncButton("Choose default MP3 / WAV", ChooseSound),
            Ui.Button("Reset default sound", () => { if (Ui.Premium()) App.Settings.Set("DefaultSound", ""); }))));

        var autoBackup = new ToggleSwitch { Header = "Daily automatic backups (keep latest 14)", IsOn = App.Settings.AutoBackup, IsEnabled = Ui.Premium() };
        autoBackup.Toggled += (_, _) => { if (Ui.Premium()) App.Settings.AutoBackup = autoBackup.IsOn; };
        _panel.Children.Add(Ui.Card(Ui.Stack(Ui.Text("Your data", 22), autoBackup,
            Ui.Text("Import and export reminders, categories, tasks, routines, habits and notes as JSON. Imports are added as copies; reminders start disabled."),
            Ui.Row(Ui.AsyncButton("Export JSON", Export), Ui.AsyncButton("Import JSON", Import)),
            Ui.Button("Backup and restore", () => App.MainWindowInstance?.NavigateTo("settings")),
            Ui.AsyncButton("Delete all personal data", DeleteData))));
        _panel.Children.Add(Ui.Card(Ui.Stack(Ui.Text("Privacy lock", 22),
            Ui.Text("A password hides app views and reminder details until unlocked. This does not encrypt the database or backups; use Windows device encryption to protect files."),
            Ui.AsyncButton("Set / change password", SetPassword), Ui.AsyncButton("Remove password", RemovePassword),
            Ui.Button("Lock now (Ctrl+L)", () => App.MainWindowInstance?.Lock()))));
        _panel.Children.Add(Ui.AsyncButton("Quick tour & keyboard shortcuts", () => HomePage.ShowTour(XamlRoot)));
        _panel.Children.Add(_status);
    }

    private static void InitPicker(object picker) => WinRT.Interop.InitializeWithWindow.Initialize(picker,
        WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!));
    private async Task ChooseSound()
    {
        if (!Ui.Premium()) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".mp3"); picker.FileTypeFilter.Add(".wav"); InitPicker(picker);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        var path = App.ImportSoundFile(file.Path) ?? throw new IOException("The sound could not be imported.");
        App.Settings.Set("DefaultSound", path); _status.Text = "Default sound saved.";
    }
    private async Task Export()
    {
        var picker = new FileSavePicker { SuggestedFileName = $"CustomReminder-{DateTime.Today:yyyy-MM-dd}" };
        picker.FileTypeChoices.Add("JSON export", new List<string> { ".json" }); InitPicker(picker);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        await File.WriteAllTextAsync(file.Path, new DataTransferService(App.Database).ExportJson());
        _status.Text = "Export saved. It contains personal information; keep it in a private location.";
    }
    private async Task Import()
    {
        var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json"); InitPicker(picker);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (new FileInfo(file.Path).Length > 20_000_000) throw new InvalidDataException("Maximum import size is 20 MB.");
        var transfer = new DataTransferService(App.Database);
        var data = transfer.Read(await File.ReadAllTextAsync(file.Path));
        if (!await Ui.Confirm(XamlRoot, "Import copies?", $"Add {data.Reminders.Count} disabled reminders and {data.Items.Count} productivity items? Existing data will be kept.", "Import")) return;
        App.Scheduler.WithPaused(() => transfer.Import(data));
        _status.Text = "Imported. Review schedules and enable reminders when ready.";
    }
    private async Task DeleteData()
    {
        var confirmation = new TextBox { Header = "Type DELETE to permanently delete your personal data" };
        var dialog = new ContentDialog { Title = "Delete personal data", XamlRoot = XamlRoot,
            Content = Ui.Stack(Ui.Text("Reminders, notes, tasks, history, local sound files and local backups will be deleted. Exported files outside the app folder are not affected. Your Store licence and privacy password remain."), confirmation),
            PrimaryButtonText = "Delete permanently", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close };
        dialog.PrimaryButtonClick += (_, e) => e.Cancel = confirmation.Text != "DELETE";
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        App.Current.CloseAuxiliaryWindows();
        App.Scheduler.WithPaused(() => {
            App.Database.DeleteUserData();
            foreach (var name in new[] { "Sounds", "Backups" })
            {
                var path = Path.Combine(App.Database.DataFolder, name);
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        });
        App.Focus.Reset("Countdown");
        App.MainWindowInstance?.ApplyAppearance();
        Refresh(); _status.Text = "Personal data deleted.";
    }
    private async Task<string?> AskPassword(string title, bool confirm = false)
    {
        var password = new PasswordBox { Header = "Password" };
        var repeat = new PasswordBox { Header = "Repeat password" };
        var error = Ui.Text("");
        var content = Ui.Stack(password);
        if (confirm) content.Children.Add(repeat);
        content.Children.Add(error);
        var dialog = new ContentDialog { Title = title, XamlRoot = XamlRoot, Content = content, PrimaryButtonText = "Continue", CloseButtonText = "Cancel" };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (confirm && (password.Password.Length < 8 || password.Password != repeat.Password))
            { e.Cancel = true; error.Text = "Use at least eight characters and matching passwords."; }
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? password.Password : null;
    }
    private async Task<bool> CheckPassword()
    {
        var stored = App.Settings.Get("AppLock", "");
        if (stored.Length == 0) return true;
        var password = await AskPassword("Enter current password");
        if (password is null) return false;
        if (!PasswordLock.Verify(password, stored)) throw new InvalidOperationException("Incorrect password.");
        return true;
    }
    private async Task SetPassword()
    {
        if (!await CheckPassword()) return;
        var password = await AskPassword("Set privacy password", true);
        if (password is null) return;
        App.Settings.Set("AppLock", PasswordLock.Hash(password)); _status.Text = "Password set. The app will lock on launch and when Windows locks.";
    }
    private async Task RemovePassword()
    {
        if (!await CheckPassword()) return;
        App.Settings.Set("AppLock", ""); _status.Text = "Privacy password removed.";
    }
}
