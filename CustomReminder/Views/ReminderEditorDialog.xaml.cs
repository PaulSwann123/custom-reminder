using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace CustomReminder.Views;

public sealed partial class ReminderEditorDialog : ContentDialog
{
    private readonly Reminder? _editing;
    public Reminder? Result { get; private set; }
    private readonly AudioService _preview = new(App.Settings);
    private readonly NotificationColourEditor _notificationColours;
    private sealed record ZoneOption(string Id, string DisplayName);

    public ReminderEditorDialog(Reminder? existing)
    {
        this.InitializeComponent();
        _editing = existing?.Copy();
        _notificationColours = new NotificationColourEditor(existing);
        NotificationColourHost.Children.Add(_notificationColours);
        Title = existing is null ? "New reminder" : "Edit reminder";

        LoadCategories();
        TimeZoneCombo.Items.Add(new ZoneOption("", "Follow Windows time zone"));
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones()) TimeZoneCombo.Items.Add(new ZoneOption(zone.Id, zone.DisplayName));
        TimeZoneCombo.SelectedIndex = 0;
        foreach (var (name, color) in Category.Palette) NewCategoryColor.Items.Add(new ComboBoxItem { Content = name, Tag = color });
        NewCategoryColor.SelectedIndex = 0;
        NewCategoryParent.ItemsSource = App.Database.GetCategories().Where(c => c.ParentId is null).ToList();
        Closed += (_, _) => _preview.Dispose();

        var now = DateTime.Now.AddMinutes(5);
        DatePicker.Date = new DateTimeOffset(now.Date);
        TimePicker.Time = now.TimeOfDay;
        RecurrenceCombo.SelectedIndex = 0;
        SnoozeBox.Value = App.Settings.DefaultSnoozeMinutes;

        if (existing is not null) Populate(existing);
        ApplyLicenseState();

        // Medication UI is only offered when Medication Reminder Mode is enabled,
        // or when editing a reminder that already uses dose tracking.
        MedicationSection.Visibility =
            App.Settings.MedicationMode || _editing?.IsMedication == true
                ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Disable premium-gated controls for free users.</summary>
    private void ApplyLicenseState()
    {
        if (App.Licensing.IsPremium) return;

        PremiumInfoBar.IsOpen = true;

        // Existing premium-configured reminders keep their values (read-only).
        var hadCustomSound = !string.IsNullOrEmpty(_editing?.SoundPath);
        if (!hadCustomSound) SoundPathBox.IsEnabled = false;
        BrowseButton.IsEnabled = hadCustomSound;
        PreviewButton.IsEnabled = hadCustomSound;
        ClearButton.IsEnabled = hadCustomSound;

        TtsCheck.IsEnabled = _editing?.UseTts == true;
        TtsTextBox.IsEnabled = false;
        FullScreenSwitch.IsEnabled = _editing?.FullScreenNotification == true;
        PersistentSwitch.IsEnabled = _editing?.RequiresAcknowledgement == true;
        SnoozeBox.IsEnabled = _editing is not null && _editing.SnoozeMinutes != App.Settings.DefaultSnoozeMinutes;
        MedicationSwitch.IsEnabled = _editing?.IsMedication == true;

        foreach (var cb in new[] { Adv5, Adv10, Adv15, Adv30, Adv60, Adv120, Adv1440, Adv2880, Adv10080 })
            cb.IsEnabled = false;
        Adv5.IsEnabled = true;
        AdvPresetCombo.IsEnabled = false;
        AdvAddButton.IsEnabled = false;
        foreach (var row in AdvCustomList.Children.OfType<Grid>())
            if (row.Children.Last() is Button rm) rm.IsEnabled = false;
        FadeCheck.IsEnabled = false;
        RefillPicker.IsEnabled = false;
        var hadDailyTimes = _editing?.Options.DailyTimes.Count > 0;
        MultiTimesCheck.IsEnabled = hadDailyTimes;
        AddTimeButton.IsEnabled = hadDailyTimes;

        // Recurring alarms are Premium-only. Existing recurring reminders keep
        // their schedule editable; new free reminders cannot repeat.
        var hadRecurrence = _editing?.Recurrence is not null and not Models.RecurrenceType.None;
        RecurrenceCombo.IsEnabled = hadRecurrence;
        if (!hadRecurrence && RecurrenceCombo.SelectedIndex != 0) RecurrenceCombo.SelectedIndex = 0;
        IntervalBox.IsEnabled = hadRecurrence;
        EndDateCheck.IsEnabled = hadRecurrence;
        EndDatePicker.IsEnabled = hadRecurrence && EndDateCheck.IsChecked == true;
        MaxOccCheck.IsEnabled = hadRecurrence;
        MaxOccBox.IsEnabled = hadRecurrence && MaxOccCheck.IsChecked == true;
    }

    private void PremiumInfo_Click(object sender, RoutedEventArgs e)
    {
        this.Hide();
        App.MainWindowInstance?.NavigateTo("premium");
    }

    private void MultiTimes_Changed(object sender, RoutedEventArgs e) => UpdateDailyTimesVisibility();

    private void UpdateDailyTimesVisibility()
    {
        DailyTimesPanel.Visibility = MultiTimesCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (MultiTimesCheck.IsChecked == true && DailyTimesList.Children.Count == 0)
        {
            AddTimeRow(new TimeSpan(8, 0, 0));
            AddTimeRow(new TimeSpan(20, 0, 0));
        }
    }

    private void AddTime_Click(object sender, RoutedEventArgs e) => AddTimeRow(null);

    /// <summary>Add a scroll-pickable time row (up to 8) with its own remove button.</summary>
    private void AddTimeRow(TimeSpan? initial)
    {
        if (DailyTimesList.Children.Count >= 8) return;
        var picker = new TimePicker
        {
            Time = initial ?? new TimeSpan(12, 0, 0),
            ClockIdentifier = "24HourClock",
            Header = $"Time {DailyTimesList.Children.Count + 1}",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var remove = new Button { Content = "✕", VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(10, 6, 10, 6) };
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(picker);
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        remove.Click += (_, _) => DailyTimesList.Children.Remove(row);
        DailyTimesList.Children.Add(row);
    }

    private void AdvAdd_Click(object sender, RoutedEventArgs e)
    {
        if (AdvPresetCombo.SelectedItem is not ComboBoxItem item) return;
        if (!int.TryParse(item.Tag?.ToString(), out var minutes)) return;
        if (AdvCustomList.Children.OfType<Grid>().Any(row => row.Tag is int m && m == minutes))
        {
            AdvPresetCombo.SelectedIndex = -1;
            return;
        }
        AddAdvanceRow(minutes);
        AdvPresetCombo.SelectedIndex = -1;
    }

    private static string DescribeMinutes(int minutes)
    {
        if (minutes < 60) return $"{minutes} minute{(minutes == 1 ? "" : "s")}";
        if (minutes < 1440)
        {
            var h = minutes / 60.0;
            return $"{h:0.#} hour{(h == 1 ? "" : "s")}";
        }
        if (minutes < 10080)
        {
            var d = minutes / 1440.0;
            return $"{d:0.#} day{(d == 1 ? "" : "s")}";
        }
        var w = minutes / 10080.0;
        return $"{w:0.#} week{(w == 1 ? "" : "s")}";
    }

    private void AddAdvanceRow(int minutes)
    {
        if (AdvCustomList.Children.Count >= 10) return;
        var label = new TextBlock
        {
            Text = $"{DescribeMinutes(minutes)} before",
            VerticalAlignment = VerticalAlignment.Center
        };
        var remove = new Button { Content = "✕", VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 6, 10, 6) };
        var row = new Grid { ColumnSpacing = 8, Tag = minutes };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(label);
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        remove.Click += (_, _) => AdvCustomList.Children.Remove(row);
        AdvCustomList.Children.Add(row);
    }

    private void LoadCategories()
    {
        CategoryCombo.ItemsSource = App.Database.GetCategories();
    }

    private void Populate(Reminder r)
    {
        TitleBox.Text = r.Title;
        MessageBox.Text = r.Message;
        DatePicker.Date = new DateTimeOffset(r.Start.Date);
        TimePicker.Time = r.Start.TimeOfDay;
        RecurrenceCombo.SelectedIndex = (int)r.Recurrence;
        IntervalBox.Value = r.Interval;

        foreach (var d in r.WeekDays)
        {
            (d switch
            {
                DayOfWeek.Sunday => CbSun, DayOfWeek.Monday => CbMon, DayOfWeek.Tuesday => CbTue,
                DayOfWeek.Wednesday => CbWed, DayOfWeek.Thursday => CbThu, DayOfWeek.Friday => CbFri,
                _ => CbSat
            }).IsChecked = true;
        }

        EndDateCheck.IsChecked = r.End is not null;
        if (r.End is DateTime e) EndDatePicker.Date = new DateTimeOffset(e.Date);
        MaxOccCheck.IsChecked = r.MaxOccurrences is not null;
        if (r.MaxOccurrences is int mo) MaxOccBox.Value = mo;

        SoundPathBox.Text = r.SoundPath ?? "";
        TtsCheck.IsChecked = r.UseTts;
        TtsTextBox.Text = r.TtsText;
        CustomVolumeCheck.IsChecked = r.VolumeOverride is not null;
        VolumeSlider.Value = r.VolumeOverride ?? App.Settings.Volume;
        FullScreenSwitch.IsOn = r.FullScreenNotification;
        PersistentSwitch.IsOn = r.RequiresAcknowledgement;
        SnoozeBox.Value = r.SnoozeMinutes;

        var adv = r.AdvanceMinutes.ToHashSet();
        Adv5.IsChecked = adv.Contains(5);
        Adv10.IsChecked = adv.Contains(10);
        Adv15.IsChecked = adv.Contains(15);
        Adv30.IsChecked = adv.Contains(30);
        Adv60.IsChecked = adv.Contains(60);
        Adv120.IsChecked = adv.Contains(120);
        Adv1440.IsChecked = adv.Contains(1440);
        Adv2880.IsChecked = adv.Contains(2880);
        Adv10080.IsChecked = adv.Contains(10080);

        MedicationSwitch.IsOn = r.IsMedication;
        MedicationNameBox.Text = r.MedicationName;
        DosageBox.Text = r.Dosage;
        PriorityCombo.SelectedIndex = (int)r.Options.Priority;
        TagsBox.Text = string.Join(", ", r.Options.Tags);
        SilentCheck.IsChecked = r.Options.Silent;
        FadeCheck.IsChecked = r.Options.GradualVolume;
        PopupCheck.IsChecked = r.Options.DesktopPopup;
        MultiTimesCheck.IsChecked = r.Options.DailyTimes.Count > 0;
        foreach (var t in r.Options.DailyTimes) AddTimeRow(t);
        UpdateDailyTimesVisibility();
        TimeZoneCombo.SelectedItem = TimeZoneCombo.Items.Cast<ZoneOption>().FirstOrDefault(z => z.Id == r.Options.TimeZoneId);
        if (r.Options.RefillDate is { } refill) RefillPicker.Date = new DateTimeOffset(refill);
        foreach (var minutes in r.AdvanceMinutes.Except(new[] { 5, 10, 15, 30, 60, 120, 1440, 2880, 10080 }))
            AddAdvanceRow(minutes);

        if (r.CategoryId is int cid)
        {
            foreach (var item in CategoryCombo.Items)
                if (item is Category c && c.Id == cid) { CategoryCombo.SelectedItem = item; break; }
        }
    }

    private void RecurrenceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var tag = (RecurrenceCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        WeekDaysPanel.Visibility = tag == "Weeks" ? Visibility.Visible : Visibility.Collapsed;
        EndPanel.Visibility = tag is "None" ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EndCheck_Changed(object sender, RoutedEventArgs e) =>
        EndDatePicker.IsEnabled = EndDateCheck.IsChecked == true;

    private void MaxOccCheck_Changed(object sender, RoutedEventArgs e) =>
        MaxOccBox.IsEnabled = MaxOccCheck.IsChecked == true;

    private void TtsCheck_Changed(object sender, RoutedEventArgs e) =>
        TtsTextBox.IsEnabled = TtsCheck.IsChecked == true;

    private void VolCheck_Changed(object sender, RoutedEventArgs e) =>
        VolumeSlider.IsEnabled = CustomVolumeCheck.IsChecked == true;

    private void MedicationSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        MedicationNameBox.IsEnabled = MedicationSwitch.IsOn;
        DosageBox.IsEnabled = MedicationSwitch.IsOn;
    }

    private async void BrowseSound_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.MusicLibrary };
        picker.FileTypeFilter.Add(".mp3");
        picker.FileTypeFilter.Add(".wav");

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindowInstance!);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file is null) return;

        var imported = App.ImportSoundFile(file.Path);
        if (imported is not null) SoundPathBox.Text = imported;
    }

    private void PreviewSound_Click(object sender, RoutedEventArgs e)
    {
        if (_preview.IsPlaying) { _preview.Stop(); return; }
        _ = _preview.PlayOnceAsync(new Reminder { SoundPath = SoundPathBox.Text,
            VolumeOverride = CustomVolumeCheck.IsChecked == true ? (int)VolumeSlider.Value : null,
            Options = new() { GradualVolume = FadeCheck.IsChecked == true, Silent = SilentCheck.IsChecked == true } });
    }

    private void ClearSound_Click(object sender, RoutedEventArgs e) => SoundPathBox.Text = "";

    private void NewCategory_Click(object sender, RoutedEventArgs e) =>
        NewCategoryPanel.Visibility = NewCategoryPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void Save_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        try { SaveValidated(args); }
        catch (Exception ex)
        {
            args.Cancel = true;
            LimitInfoBar.Title = "Check reminder";
            LimitInfoBar.Message = ex.Message;
            LimitInfoBar.IsOpen = true;
        }
    }

    private void SaveValidated(ContentDialogButtonClickEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            throw new ArgumentException("Enter a reminder title.");
        }

        // Free tier: at most 5 active (enabled) reminders.
        var candidate = _editing ?? new Reminder { IsEnabled = true };
        if (candidate.IsEnabled && !App.Licensing.IsPremium &&
            !App.Licensing.CanEnableReminder(App.Scheduler.Snapshot(), candidate))
        {
            LimitInfoBar.IsOpen = true;
            LimitInfoBar.Message =
                $"The free version supports up to {LicensingService.FreeReminderLimit} active reminders. " +
                "Upgrade to Premium for unlimited reminders.";
            args.Cancel = true;
            return;
        }

        var recurrenceTag = (RecurrenceCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "None";
        var recurrence = Enum.Parse<RecurrenceType>(recurrenceTag);

        // Recurring alarms are Premium-only; existing recurring reminders are grandfathered.
        if (recurrence != RecurrenceType.None && !App.Licensing.CanUseRecurrence &&
            _editing?.Recurrence is null or RecurrenceType.None)
        {
            LimitInfoBar.IsOpen = true;
            LimitInfoBar.Title = "Premium feature";
            LimitInfoBar.Message = "Repeating alarms need Premium. Upgrade for recurring reminders — monthly or yearly.";
            args.Cancel = true;
            return;
        }

        var weekDays = new List<DayOfWeek>();
        if (CbSun.IsChecked == true) weekDays.Add(DayOfWeek.Sunday);
        if (CbMon.IsChecked == true) weekDays.Add(DayOfWeek.Monday);
        if (CbTue.IsChecked == true) weekDays.Add(DayOfWeek.Tuesday);
        if (CbWed.IsChecked == true) weekDays.Add(DayOfWeek.Wednesday);
        if (CbThu.IsChecked == true) weekDays.Add(DayOfWeek.Thursday);
        if (CbFri.IsChecked == true) weekDays.Add(DayOfWeek.Friday);
        if (CbSat.IsChecked == true) weekDays.Add(DayOfWeek.Saturday);

        var advances = new List<int>();
        if (Adv5.IsChecked == true) advances.Add(5);
        if (Adv10.IsChecked == true) advances.Add(10);
        if (Adv15.IsChecked == true) advances.Add(15);
        if (Adv30.IsChecked == true) advances.Add(30);
        if (Adv60.IsChecked == true) advances.Add(60);
        if (Adv120.IsChecked == true) advances.Add(120);
        if (Adv1440.IsChecked == true) advances.Add(1440);
        if (Adv2880.IsChecked == true) advances.Add(2880);
        if (Adv10080.IsChecked == true) advances.Add(10080);
        foreach (var row in AdvCustomList.Children.OfType<Grid>())
            if (row.Tag is int customMinutes) advances.Add(customMinutes);

        var date = DatePicker.Date?.Date ?? DateTime.Now.Date;
        var start = date + TimePicker.Time;

        // Free users schedule at most 48 hours ahead; unchanged existing
        // reminders keep their original start time either way.
        var startUnchanged = _editing is not null && start == _editing.Start;
        if (!startUnchanged && !App.Licensing.CanScheduleAt(new DateTimeOffset(start)))
        {
            LimitInfoBar.IsOpen = true;
            LimitInfoBar.Title = "Premium feature";
            LimitInfoBar.Message =
                "The free version schedules reminders up to 48 hours ahead. " +
                "Upgrade to Premium to schedule further into the future.";
            args.Cancel = true;
            return;
        }

        var r = _editing?.Copy() ?? new Reminder();
        r.Title = TitleBox.Text.Trim();
        r.Message = MessageBox.Text.Trim();
        r.CategoryId = (CategoryCombo.SelectedItem as Category)?.Id;
        r.CategoryName = (CategoryCombo.SelectedItem as Category)?.Name ?? "";
        r.CategoryColor = (CategoryCombo.SelectedItem as Category)?.Color ?? "#FF0078D4";
        r.Start = start;
        r.Recurrence = recurrence;
        r.Interval = (int)Math.Max(1, double.IsNaN(IntervalBox.Value) ? 1 : IntervalBox.Value);
        r.WeekDays = weekDays;
        r.End = EndDateCheck.IsChecked == true ? EndDatePicker.Date?.Date : null;
        r.MaxOccurrences = MaxOccCheck.IsChecked == true && !double.IsNaN(MaxOccBox.Value)
            ? (int)MaxOccBox.Value : null;
        r.SoundPath = string.IsNullOrWhiteSpace(SoundPathBox.Text) ? null : SoundPathBox.Text;
        r.UseTts = TtsCheck.IsChecked == true;
        r.TtsText = TtsTextBox.Text.Trim();
        r.VolumeOverride = CustomVolumeCheck.IsChecked == true ? (int)VolumeSlider.Value : null;
        r.FullScreenNotification = FullScreenSwitch.IsOn;
        r.RequiresAcknowledgement = PersistentSwitch.IsOn;
        r.SnoozeMinutes = Math.Max(1, (int)(double.IsNaN(SnoozeBox.Value) ? 10 : SnoozeBox.Value));
        r.AdvanceMinutes = advances.Distinct().OrderBy(x => x).ToList();
        r.IsMedication = MedicationSwitch.IsOn;
        r.MedicationName = MedicationNameBox.Text.Trim();
        r.Dosage = DosageBox.Text.Trim();
        r.Options.Priority = (ReminderPriority)Math.Max(0, PriorityCombo.SelectedIndex);
        r.Options.Tags = TagsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(20).ToList();
        r.Options.Silent = SilentCheck.IsChecked == true;
        r.Options.GradualVolume = FadeCheck.IsChecked == true;
        r.Options.DesktopPopup = PopupCheck.IsChecked == true;
        r.Options.TimeZoneId = (TimeZoneCombo.SelectedItem as ZoneOption)?.Id ?? "";
        r.Options.RefillDate = RefillPicker.Date?.Date;
        r.Options.DailyTimes.Clear();
        if (MultiTimesCheck.IsChecked == true)
        {
            foreach (var row in DailyTimesList.Children.OfType<Grid>())
                if (row.Children.FirstOrDefault() is TimePicker picker)
                    r.Options.DailyTimes.Add(picker.Time);
        }
        r.Options.DailyTimes = r.Options.DailyTimes.Distinct().Order().ToList();
        r.Options.Colours = App.Licensing.IsPremium ? _notificationColours.Read() : _editing?.Options.Colours ?? new();

        if (r.IsMedication && string.IsNullOrWhiteSpace(r.MedicationName))
            r.MedicationName = r.Title;

        // Free tier: strip premium-only settings but preserve values that were
        // already configured (e.g. reminders created while Premium was active).
        if (!App.Licensing.IsPremium)
        {
            r.SoundPath = _editing?.SoundPath;
            r.UseTts = _editing?.UseTts == true && TtsCheck.IsChecked == true;
            r.TtsText = _editing?.TtsText ?? "";
            r.FullScreenNotification = _editing?.FullScreenNotification == true;
            r.RequiresAcknowledgement = _editing?.RequiresAcknowledgement == true;
            r.IsMedication = _editing?.IsMedication == true;
            r.MedicationName = _editing?.MedicationName ?? "";
            r.Dosage = _editing?.Dosage ?? "";
            r.SnoozeMinutes = _editing?.SnoozeMinutes ?? App.Settings.DefaultSnoozeMinutes;
            r.VolumeOverride = _editing?.VolumeOverride;
            r.AdvanceMinutes = _editing?.AdvanceMinutes.Count > 1 ? _editing.AdvanceMinutes.ToList() :
                advances.Take(App.Licensing.MaxAdvanceNotifications).ToList();
            r.Options.GradualVolume = _editing?.Options.GradualVolume ?? false;
            r.Options.DailyTimes = _editing?.Options.DailyTimes.ToList() ?? new();
            r.Options.RefillDate = _editing?.Options.RefillDate;
            r.Recurrence = _editing?.Recurrence ?? RecurrenceType.None;
            r.Interval = _editing?.Interval ?? 1;
            r.WeekDays = _editing?.WeekDays.ToList() ?? new();
            r.End = _editing?.End;
            r.MaxOccurrences = _editing?.MaxOccurrences;
        }

        ReminderValidation.Validate(r);
        if (r.IsEnabled && r.Start < ScheduleClock.WallNow(r, DateTimeOffset.Now) && r.Recurrence == RecurrenceType.None &&
            (_editing is null || r.Start != _editing.Start))
            throw new ArgumentException("Choose a future date and time.");
        if (NewCategoryPanel.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(NewCategoryName.Text))
        {
            var category = new Category { Name = NewCategoryName.Text.Trim(),
                Color = (NewCategoryColor.SelectedItem as ComboBoxItem)?.Tag as string ?? "#FF0078D4",
                ParentId = (NewCategoryParent.SelectedItem as Category)?.Id };
            App.Database.UpsertCategory(category);
            r.CategoryId = category.Id;
            r.CategoryName = category.Name;
            r.CategoryColor = category.Color;
        }
        Result = r;
    }
}
