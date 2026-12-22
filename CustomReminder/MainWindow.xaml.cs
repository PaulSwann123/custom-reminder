using CustomReminder.Models;
using CustomReminder.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using CustomReminder.Services;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Microsoft.Win32;

namespace CustomReminder;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        this.InitializeComponent();

        Title = App.IsTestMode ? "Custom Reminder [Test]" : "Custom Reminder";
        var appWindow = this.AppWindow;
        appWindow.Resize(new Windows.Graphics.SizeInt32(1180, 780));
        try { appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")); } catch { }

        // Close-to-tray: hide instead of closing when the setting is on.
        appWindow.Closing += AppWindow_Closing;

        App.ApplyTheme(RootGrid);
        App.Settings.SettingsChanged += (_, _) =>
            DispatcherQueue.TryEnqueue(() => { ApplyAppearance(); UpdateMedicationVisibility(); });

        UpdateMedicationVisibility();

        // Wrap navigation labels onto multiple lines instead of clipping them:
        // every label must stay fully readable at any text size.
        foreach (var item in NavView.MenuItems.Cast<NavigationViewItem>()
                     .Concat(NavView.FooterMenuItems.Cast<NavigationViewItem>()))
            if (item.Content is string label)
                item.Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };

        if (App.Licensing.IsPremium) SetPremiumNavText();

        // Command hookup lives in code — the XAML compiler crashes on
        // event/command attributes on third-party TaskbarIcon markup.
        TrayIcon.DoubleClickCommand = new RelayCommand(_ => BringToFront());
        // IconSource rasterisation crashes under Windows App SDK 2.7 on
        // Windows 10; apply the .ico through GDI instead.
        try { TrayIcon.UpdateIcon(new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"))); } catch { }

        NavView.SelectedItem = NavView.MenuItems[0];
        ContentFrame.Navigated += (_, _) => DispatcherQueue.TryEnqueue(ApplyAppearance);
        AddShortcut(VirtualKey.N, () => OpenEditor(null));
        AddShortcut(VirtualKey.K, () => { if (!App.IsLocked) GlobalSearch.Focus(FocusState.Keyboard); });
        AddShortcut(VirtualKey.L, Lock);
        RootGrid.Loaded += (_, _) =>
        {
            ApplyAppearance();
            if (App.Settings.Get("AppLock", "").Length > 0) Lock();
            else RestorePinnedNotes();
        };
        RootGrid.ActualThemeChanged += (_, _) => ApplyAppearance();
        SystemEvents.UserPreferenceChanged += AccessibilityChanged;
        SystemEvents.SessionSwitch += SessionChanged;
        Closed += (_, _) => { SystemEvents.SessionSwitch -= SessionChanged; SystemEvents.UserPreferenceChanged -= AccessibilityChanged; };
    }

    /// <summary>Hide the Medications page entry unless Medication Reminder Mode is on.</summary>
    public void UpdateMedicationVisibility()
    {
        var on = App.Settings.MedicationMode;
        MedicationsNavItem.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on && ContentFrame.Content is MedicationsPage) NavigateTo("home");
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        // During ShutdownApp the close must not be cancelled — otherwise the
        // window stays alive hidden while services are already disposed.
        if (!App.IsShuttingDown && App.Settings.CloseToTray)
        {
            args.Cancel = true;
            sender.Hide();
        }
    }

    public void BringToFront()
    {
        try
        {
            this.AppWindow.Show();
            this.Activate();
        }
        catch { }
    }

    private void AddShortcut(VirtualKey key, Action action)
    {
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
        shortcut.Invoked += (_, e) => { action(); e.Handled = true; };
        RootGrid.KeyboardAccelerators.Add(shortcut);
    }

    private bool _applyingAppearance;
    public void RefreshThemeResources()
    {
        _applyingAppearance = true;
        try
        {
            AppearanceService.UpdateResources();
            var requested = RootGrid.RequestedTheme;
            RootGrid.RequestedTheme = RootGrid.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            RootGrid.RequestedTheme = requested;
        }
        finally { _applyingAppearance = false; }
        ApplyAppearance();
    }
    public void ApplyAppearance()
    {
        if (_applyingAppearance) return;
        _applyingAppearance = true;
        try
        {
        AppearanceService.UpdateResources();
        App.ApplyTheme(RootGrid);
        var palette = AppearanceService.Palette();
        // Native Window content is transparent unless we explicitly paint it.
        RootGrid.Background = AppearanceService.Brush(palette.Background);
        NavView.Background = AppearanceService.Brush(palette.Background);
        AppearanceService.Apply(RootGrid);
        UpdatePaneLength(AppearanceService.TextScale());
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var titleBar = AppWindow.TitleBar;
            titleBar.BackgroundColor = AppearanceService.Color(palette.Background);
            titleBar.ForegroundColor = AppearanceService.Color(palette.Text);
            titleBar.ButtonBackgroundColor = AppearanceService.Color(palette.Background);
            titleBar.ButtonForegroundColor = AppearanceService.Color(palette.Text);
        }
        if (ContentFrame.Content is Page page && page.Content is FrameworkElement content)
        {
            var spacing = App.Licensing.IsPremium ? App.Settings.Get("Spacing", "Comfortable") : "Comfortable";
            var padding = new Thickness(spacing == "Compact" ? 12 : spacing == "Spacious" ? 32 : 24);
            if (content is Grid grid) grid.Padding = padding;
            if (content is ScrollViewer scroll) scroll.Padding = padding;
        }
        }
        finally { _applyingAppearance = false; }
    }

    /// <summary>
    /// Scale the navigation pane with the text size: wider so labels like "Personalisation &amp; data"
    /// are never clipped, and taller items so large text is not cut off vertically.
    /// </summary>
    private void UpdatePaneLength(double scale)
    {
        NavView.OpenPaneLength = Math.Min(250 * scale, 420);
        var itemHeight = 36 * scale;
        foreach (var item in NavView.MenuItems.Cast<NavigationViewItem>()
                     .Concat(NavView.FooterMenuItems.Cast<NavigationViewItem>()))
            item.MinHeight = itemHeight;
    }

    /// <summary>Preview an unsaved text scale across the whole window (reverted by ApplyAppearance).</summary>
    public void PreviewTextScale(double scale)
    {
        scale = Math.Clamp(scale, 0.9, 1.5);
        AppearanceService.Apply(RootGrid, scale);
        UpdatePaneLength(scale);
    }

    private void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) DispatcherQueue.TryEnqueue(Lock);
    }
    private void AccessibilityChanged(object sender, UserPreferenceChangedEventArgs args) =>
        DispatcherQueue.TryEnqueue(ApplyAppearance);
    private DateTime _unlockAfter;
    public void Lock()
    {
        if (App.Settings.Get("AppLock", "").Length == 0) return;
        App.IsLocked = true;
        App.Current.HideAuxiliaryWindows();
        GlobalSearch.Text = ""; GlobalSearch.ItemsSource = null;
        NavView.Visibility = Visibility.Collapsed;
        var password = new PasswordBox { Header = "Password", Width = 300 };
        var status = Ui.Text("");
        async Task Unlock()
        {
            if (DateTime.UtcNow < _unlockAfter) { status.Text = "Please wait a few seconds before trying again."; return; }
            if (!PasswordLock.Verify(password.Password, App.Settings.Get("AppLock", "")))
            { status.Text = "Incorrect password."; _unlockAfter = DateTime.UtcNow.AddSeconds(3); return; }
            App.IsLocked = false;
            LockOverlay.Visibility = Visibility.Collapsed;
            NavView.Visibility = Visibility.Visible;
            App.Current.ShowAuxiliaryWindows();
            App.Scheduler.ReleaseDeliveries();
            RestorePinnedNotes();
            await Task.CompletedTask;
        }
        var panel = Ui.Stack(Ui.Text("Custom Reminder is locked", 28), password,
            Ui.AsyncButton("Unlock", Unlock, true), status);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        LockOverlay.Child = panel;
        LockOverlay.Visibility = Visibility.Visible;
        password.KeyDown += async (_, e) => { if (e.Key == VirtualKey.Enter) await Unlock(); };
        password.Focus(FocusState.Programmatic);
    }
    private static void RestorePinnedNotes()
    {
        if (!App.Licensing.IsPremium || App.IsLocked) return;
        foreach (var item in App.Database.GetItems(ProductivityKind.Note).Where(i => i.Pinned))
            StickyNoteWindow.ShowNote(item);
    }

    private NavigationViewItem? _lastContentItem;
    private bool _revertingNav;

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_revertingNav) { _revertingNav = false; return; }
        var item = args.SelectedItem as NavigationViewItem;
        var tag = item?.Tag as string;
        if (tag == "donate")
        {
            // Free app, optional support: open Ko-fi in the browser and keep
            // the current page selected instead of navigating anywhere.
            _ = Windows.System.Launcher.LaunchUriAsync(new Uri("https://ko-fi.com/paul_swann"));
            _revertingNav = true;
            NavView.SelectedItem = _lastContentItem;
            return;
        }
        _lastContentItem = item;
        Type page = tag switch
        {
            "home" => typeof(HomePage),
            "workspace" => typeof(ProductivityPage),
            "focus" => typeof(FocusPage),
            "statistics" => typeof(StatisticsPage),
            "personalise" => typeof(PersonalisationPage),
            "calendar" => typeof(CalendarPage),
            "medications" => typeof(MedicationsPage),
            "history" => typeof(HistoryPage),
            "settings" => typeof(SettingsPage),
            "premium" => typeof(PremiumPage),
            _ => typeof(RemindersPage)
        };
        ContentFrame.Content = (Page)Activator.CreateInstance(page)!;
        DispatcherQueue.TryEnqueue(ApplyAppearance);
    }

    public void NavigateTo(string tag)
    {
        foreach (var item in NavView.MenuItems.Cast<NavigationViewItem>()
                     .Concat(NavView.FooterMenuItems.Cast<NavigationViewItem>()))
        {
            if (item.Tag as string == tag) { NavView.SelectedItem = item; return; }
        }
    }

    public void RefreshCurrentPage()
    {
        if (ContentFrame.Content is IRefreshable p) p.Refresh();
    }

    public void SetPremiumNavText()
    {
        var text = App.Licensing.IsPremium ? "Premium" : "Upgrade to Premium";
        if (PremiumNavItem.Content is TextBlock block) block.Text = text;
        else PremiumNavItem.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
    }

    public void OpenEditor(Reminder? existing)
    {
        if (App.IsLocked) return;
        if (ContentFrame.Content is not RemindersPage)
            NavigateTo("reminders");
        if (ContentFrame.Content is RemindersPage p) _ = p.ShowEditor(existing);
    }

    // ---------- Tray ----------

    private void TrayOpen_Click(object sender, RoutedEventArgs e) => BringToFront();

    private void TrayNewReminder_Click(object sender, RoutedEventArgs e)
    {
        BringToFront();
        OpenEditor(null);
    }

    private void TrayExit_Click(object sender, RoutedEventArgs e) => App.Current.ShutdownApp();

    [Microsoft.UI.Xaml.Data.Bindable]
    public sealed record SearchResult(string Title, Reminder? Reminder, ProductivityItem? Item);
    private void Search_Changed(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput || App.IsLocked) return;
        var query = sender.Text.Trim();
        if (query.Length < 2) { sender.ItemsSource = null; return; }
        sender.ItemsSource = App.Database.GetReminders()
            .Where(r => $"{r.Title} {r.Message} {r.CategoryName} {r.TagsText}".Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(r => new SearchResult($"Reminder · {r.Title}", r, null))
            .Concat(App.Database.GetItems().Where(i => $"{i.Title} {i.Body}".Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(i => new SearchResult($"{i.Kind} · {i.Title}", null, i))).Take(30).ToList();
    }
    private async void Search_Chosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is not SearchResult result || App.IsLocked) return;
        sender.Text = ""; sender.ItemsSource = null;
        if (result.Reminder is { } r) OpenEditor(r);
        else if (result.Item is { } item)
        {
            if (item.Kind is ProductivityKind.Routine or ProductivityKind.Habit or ProductivityKind.Template && !App.Licensing.IsPremium)
            { NavigateTo("premium"); return; }
            NavigateTo("workspace");
            if (ContentFrame.Content is ProductivityPage workspace) await workspace.Edit(item);
        }
    }
}

public interface IRefreshable
{
    void Refresh();
}

/// <summary>Minimal ICommand for the tray icon's DoubleClickCommand.</summary>
public sealed class RelayCommand : System.Windows.Input.ICommand
{
    private readonly Action<object?> _run;
    public RelayCommand(Action<object?> run) => _run = run;
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _run(parameter);
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}
