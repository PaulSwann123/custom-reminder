using CustomReminder.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace CustomReminder.Views;

public sealed partial class SettingsPage : Page, IRefreshable
{
    private bool _loading;

    public SettingsPage()
    {
        this.InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        _loading = true;
        try
        {
            ThemeCombo.SelectedIndex = App.Settings.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
            VolumeSlider.Value = App.Settings.Volume;
            VolumeText.Text = $"{App.Settings.Volume}%";
            SnoozeBox.Value = App.Settings.DefaultSnoozeMinutes;
            GraceBox.Value = App.Settings.MissedGraceMinutes;
            SoundLimitBox.Value = App.Settings.SoundLimitSeconds;
            SoundFadeSwitch.IsOn = App.Settings.SoundFadeOut;
            MedicationModeSwitch.IsOn = App.Settings.MedicationMode;
            ToastSwitch.IsOn = App.Settings.UseWindowsToasts;
            StartupSwitch.IsOn = App.Settings.RunAtStartup;
            _ = LoadStartupAsync();
            TraySwitch.IsOn = App.Settings.CloseToTray;
            DataPathText.Text = $"Data folder: {App.Database.DataFolder}";
            CategoriesList.ItemsSource = App.Database.GetCategories();
            LoadAccentState();
        }
        finally { _loading = false; }
    }

    // ---------- Accent colour (Premium) ----------

    private void LoadAccentState()
    {
        var premium = App.Licensing.IsPremium;
        AccentPremiumBar.IsOpen = !premium;
        AccentCombo.IsEnabled = premium;
        RedSlider.IsEnabled = GreenSlider.IsEnabled = BlueSlider.IsEnabled = premium;
        AccentPanel.Opacity = premium ? 1 : 0.45;

        var saved = App.Settings.AccentColor;
        if (string.IsNullOrEmpty(saved))
        {
            AccentCombo.SelectedIndex = 0;
        }
        else
        {
            var found = false;
            for (var i = 1; i < AccentCombo.Items.Count - 1; i++)
            {
                if ((AccentCombo.Items[i] as ComboBoxItem)?.Tag as string == saved)
                {
                    AccentCombo.SelectedIndex = i;
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                AccentCombo.SelectedIndex = AccentCombo.Items.Count - 1; // Custom…
                ParseHex(saved);
            }
        }
        CustomAccentPanel.Visibility = (AccentCombo.SelectedItem as ComboBoxItem)?.Tag as string == "Custom" ? Visibility.Visible : Visibility.Collapsed;
        ParseHex(string.IsNullOrEmpty(saved) ? "#FF0078D4" : saved);
        UpdateAccentPreview();
    }

    private void AccentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !App.Licensing.IsPremium) return;
        var tag = (AccentCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        CustomAccentPanel.Visibility = tag == "Custom" ? Visibility.Visible : Visibility.Collapsed;

        if (tag == "Custom")
        {
            // Initialize sliders from the current preview colour, then apply.
            ApplyCustomAccent();
        }
        else
        {
            App.Settings.AccentColor = tag; // "" = Windows default
            App.ApplyAccentColor();
        }
        UpdateAccentPreview();
    }

    private void CustomColor_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading || !App.Licensing.IsPremium) return;
        if ((AccentCombo.SelectedItem as ComboBoxItem)?.Tag as string == "Custom")
            ApplyCustomAccent();
        UpdateAccentPreview();
    }

    private void ApplyCustomAccent()
    {
        var hex = $"#FF{(int)RedSlider.Value:X2}{(int)GreenSlider.Value:X2}{(int)BlueSlider.Value:X2}";
        AccentHexText.Text = hex;
        App.Settings.AccentColor = hex;
        App.ApplyAccentColor();
    }

    private void ParseHex(string hex)
    {
        try
        {
            var h = hex.TrimStart('#');
            RedSlider.Value = Convert.ToByte(h.Substring(2, 2), 16);
            GreenSlider.Value = Convert.ToByte(h.Substring(4, 2), 16);
            BlueSlider.Value = Convert.ToByte(h.Substring(6, 2), 16);
            AccentHexText.Text = hex;
        }
        catch { }
    }

    private void UpdateAccentPreview()
    {
        var hex = App.Settings.AccentColor;
        AccentPreview.Background = string.IsNullOrEmpty(hex)
            ? new Microsoft.UI.Xaml.Media.SolidColorBrush(AlarmWindow.ParseColor("#FF0078D4"))
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(AlarmWindow.ParseColor(hex));
        if (string.IsNullOrEmpty(hex)) AccentHexText.Text = "";
    }

    private void Premium_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.NavigateTo("premium");

    private async void AnimationSettings_Click(object sender, RoutedEventArgs e) =>
        await new NotificationAnimationDialog { XamlRoot = XamlRoot }.ShowAsync();

    private async void ColourStudio_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        await new ColourStudioDialog { XamlRoot = XamlRoot }.ShowAsync();
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var tag = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "System";
        App.Settings.Theme = tag;
        if (App.MainWindowInstance is not null)
            App.ApplyTheme((FrameworkElement)App.MainWindowInstance.Content);
    }

    private void Volume_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.Volume = (int)e.NewValue;
        VolumeText.Text = $"{(int)e.NewValue}%";
    }

    private void Snooze_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading && !double.IsNaN(args.NewValue)) App.Settings.DefaultSnoozeMinutes = (int)args.NewValue;
    }

    private void Grace_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading && !double.IsNaN(args.NewValue)) App.Settings.MissedGraceMinutes = (int)args.NewValue;
    }

    private void SoundLimit_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading && !double.IsNaN(args.NewValue)) App.Settings.SoundLimitSeconds = (int)args.NewValue;
    }

    private void SoundFade_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) App.Settings.SoundFadeOut = SoundFadeSwitch.IsOn;
    }

    private void MedicationMode_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) App.Settings.MedicationMode = MedicationModeSwitch.IsOn;
    }

    private void Toast_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) App.Settings.UseWindowsToasts = ToastSwitch.IsOn;
    }

    private async Task LoadStartupAsync()
    {
        try { var enabled = await App.Startup.IsEnabledAsync(); _loading = true; StartupSwitch.IsOn = enabled; }
        catch (Exception ex) { BackupStatus.Text = ex.Message; }
        finally { _loading = false; }
    }

    private async void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        try
        {
            await App.Startup.SetEnabledAsync(StartupSwitch.IsOn);
            App.Settings.RunAtStartup = StartupSwitch.IsOn;
        }
        catch (Exception ex) { BackupStatus.Text = ex.Message; await LoadStartupAsync(); }
    }

    private void Tray_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) App.Settings.CloseToTray = TraySwitch.IsOn;
    }

    private async void DeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Category c) return;
        var dlg = new ContentDialog
        {
            Title = "Delete category",
            Content = $"Delete category \"{c.Name}\"? Reminders using it become uncategorised.",
            PrimaryButtonText = "Delete", CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            App.Database.DeleteCategory(c.Id);
            Refresh();
        }
    }

    private async void AddCategory_Click(object sender, RoutedEventArgs e) => await EditCategory(null);
    private async void EditCategory_Click(object sender, RoutedEventArgs e) =>
        await EditCategory((sender as FrameworkElement)?.Tag as Category);
    private async Task EditCategory(Category? category)
    {
        var name = new TextBox { Header = "Name", Text = category?.Name ?? "", MaxLength = 100 };
        var color = new ComboBox { Header = "Colour", ItemsSource = Category.Palette.Select(p => p.Name).ToList(), SelectedIndex = 0 };
        var parent = new ComboBox { Header = "Parent (optional)", DisplayMemberPath = "Name" };
        var categories = App.Database.GetCategories();
        parent.Items.Add(new Category { Id = 0, Name = "No parent" });
        foreach (var item in categories.Where(c => c.ParentId is null && c.Id != category?.Id)) parent.Items.Add(item);
        parent.SelectedItem = parent.Items.Cast<Category>().FirstOrDefault(c => c.Id == (category?.ParentId ?? 0));
        color.SelectedIndex = Math.Max(0, Array.FindIndex(Category.Palette, p => p.Color == category?.Color));
        parent.IsEnabled = category is null || !categories.Any(c => c.ParentId == category.Id);
        var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Category", Content = Ui.Stack(name, color, parent),
            PrimaryButtonText = "Save", CloseButtonText = "Cancel" };
        dialog.PrimaryButtonClick += (_, args) => args.Cancel = string.IsNullOrWhiteSpace(name.Text);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            var parentId = (parent.SelectedItem as Category)?.Id ?? 0;
            App.Database.UpsertCategory(new() { Id = category?.Id ?? 0, Name = name.Text.Trim(),
                Color = Category.Palette[color.SelectedIndex].Color, ParentId = parentId == 0 ? null : parentId });
            App.Scheduler.Reload(); Refresh();
        }
        catch (Exception ex) { await Ui.Error(XamlRoot, ex); }
    }

    private void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        try
        {
            var path = App.Backup.BackupNow();
            BackupStatus.Text = $"Backup saved: {path}";
        }
        catch (Exception ex) { BackupStatus.Text = $"Backup failed: {ex.Message}"; }
    }

    private async void ExportBackup_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"customreminder-backup-{DateTime.Now:yyyyMMdd-HHmmss}"
        };
        picker.FileTypeChoices.Add("Custom Reminder backup (includes sounds)", new List<string> { ".crbackup" });
        InitializePicker(picker);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            App.Backup.BackupTo(file.Path);
            BackupStatus.Text = $"Backup exported to {file.Path}";
        }
        catch (Exception ex) { BackupStatus.Text = $"Export failed: {ex.Message}"; }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Licensing.IsPremium) { App.MainWindowInstance?.NavigateTo("premium"); return; }
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".db");
        picker.FileTypeFilter.Add(".crbackup");
        InitializePicker(picker);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var confirm = new ContentDialog
        {
            Title = "Restore backup",
            Content = "This replaces reminders, notes, history and settings with the backup. A safety backup is saved first. Your Store licence and privacy password are kept.",
            PrimaryButtonText = "Restore",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            App.Current.CloseAuxiliaryWindows();
            App.Scheduler.WithPaused(() => {
                App.Backup.BackupNow();
                App.Backup.RestoreFrom(file.Path);
            });
            App.Focus.Reload();
            App.ApplyAccentColor();
            App.MainWindowInstance?.ApplyAppearance();
            Refresh();
            BackupStatus.Text = "Backup restored successfully.";
        }
        catch (Exception ex) { BackupStatus.Text = $"Restore failed: {ex.Message}"; }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = App.Database.DataFolder,
                UseShellExecute = true
            });
        }
        catch { }
    }

    private static void InitializePicker(object picker)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
    }
}
