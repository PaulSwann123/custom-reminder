using System.Reflection;
using System.Text.Json;
using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed class ColourStudioDialog : ContentDialog
{
    private readonly ColourPalette[] _palettes = [AppearanceService.ReadSavedPalette(false), AppearanceService.ReadSavedPalette(true)];
    private readonly Dictionary<string, ColourField> _fields = new();
    private readonly ComboBox _profile = new() { Header = "Edit palette for", ItemsSource = new[] { "Light theme", "Dark theme" } };
    private readonly ToggleSwitch _enabled = new() { Header = "Enable custom colour mode", IsOn = true };
    private readonly ComboBox _renderer = new() { Header = "Standard reminder presentation",
        ItemsSource = new[] { "Custom desktop notification", "Windows system notification" } };
    private readonly InfoBar _feedback = new() { IsClosable = false };
    private readonly Border _preview = new() { Padding = new(16), CornerRadius = new(10) };
    private readonly TextBlock _contrast = new() { TextWrapping = TextWrapping.Wrap };
    private int _current;
    private bool _loading;
    private static readonly (string Key, string Label)[] Fields =
    [
        ("Background", "App background"), ("Surface", "Cards and panels"), ("Text", "Primary text"),
        ("SecondaryText", "Secondary text"), ("Border", "Borders"), ("Accent", "Accent and primary buttons"),
        ("NotificationBackground", "Notification background"), ("NotificationText", "Notification text"),
        ("NotificationAccent", "Notification highlight and buttons"), ("NotificationBorder", "Notification border")
    ];

    public ColourStudioDialog()
    {
        Title = "Custom colour mode";
        PrimaryButtonText = "Save colours"; CloseButtonText = "Cancel";
        SecondaryButtonText = "Reset this theme";
        _renderer.SelectedIndex = App.Settings.Get("NotificationRenderer", "Custom") == "Windows" ? 1 : 0;
        var panel = Ui.Stack(_enabled, _profile, Ui.Text("Choose any colour with the spectrum picker or enter a #RRGGBB hex code. Light and dark themes have separate palettes."),
            _preview, _contrast, _feedback);
        foreach (var (key, label) in Fields)
        {
            var field = new ColourField(label, (string)typeof(ColourPalette).GetProperty(key)!.GetValue(_palettes[0])!);
            field.Changed += RefreshPreview;
            _fields[key] = field; panel.Children.Add(field);
        }
        panel.Children.Add(_renderer);
        panel.Children.Add(Ui.Text("Custom desktop notifications and full-screen alarms use your colours. Windows system notifications use Windows' own colours."));
        panel.Children.Add(Ui.Button("Preview notification", () =>
        {
            try
            {
            var p = ReadFields();
            ToastWindow.Show("Notification preview", "Your reminder will use these colours.",
                preview: new() { Background = p.NotificationBackground, Text = p.NotificationText,
                    Accent = p.NotificationAccent, Border = p.NotificationBorder });
            }
            catch (ArgumentException ex) { ShowError(ex.Message); }
        }));
        panel.Children.Add(Ui.Button("Choose readable text colours", () =>
        {
            try
            {
            var p = ReadFields();
            _fields["Text"].Value = Colours.ReadableText(p.Background);
            _fields["SecondaryText"].Value = Colours.ReadableText(p.Background);
            _fields["NotificationText"].Value = Colours.ReadableText(p.NotificationBackground);
            }
            catch (ArgumentException ex) { ShowError(ex.Message); }
        }));
        Content = new ScrollViewer { Content = panel, MaxHeight = 560, MinWidth = 300, MaxWidth = 540 };
        _profile.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            try
            {
                _palettes[_current] = ReadFields();
                _current = _profile.SelectedIndex;
                LoadFields(_palettes[_current]);
            }
            catch (ArgumentException ex)
            {
                _loading = true; _profile.SelectedIndex = _current; _loading = false;
                ShowError(ex.Message);
            }
        };
        _loading = true; _current = AppearanceService.IsDark ? 1 : 0; _profile.SelectedIndex = _current; _loading = false;
        LoadFields(_palettes[_current]);
        SecondaryButtonClick += (_, args) => { args.Cancel = true; LoadFields(ColourPalette.Default(_current == 1)); };
        PrimaryButtonClick += (_, args) =>
        {
            try
            {
                if (!App.Licensing.IsPremium) throw new InvalidOperationException("Custom colours require Premium.");
                _palettes[_current] = ReadFields();
                App.Settings.SetMany(new Dictionary<string, string> {
                    ["Palette.Light"] = JsonSerializer.Serialize(_palettes[0]),
                    ["Palette.Dark"] = JsonSerializer.Serialize(_palettes[1]),
                    ["CustomColourMode"] = (_enabled.IsOn ? "true" : "false"),
                    ["NotificationRenderer"] = _renderer.SelectedIndex == 1 ? "Windows" : "Custom",
                    ["AccentColor"] = ""
                });
                App.MainWindowInstance?.RefreshThemeResources();
            }
            catch (Exception ex) { args.Cancel = true; ShowError(ex.Message); }
        };
    }
    private void LoadFields(ColourPalette palette)
    {
        _loading = true;
        foreach (var (key, field) in _fields) field.Value = (string)typeof(ColourPalette).GetProperty(key)!.GetValue(palette)!;
        _loading = false; RefreshPreview();
    }
    private ColourPalette ReadFields()
    {
        var p = new ColourPalette();
        foreach (var (key, field) in _fields) typeof(ColourPalette).GetProperty(key)!.SetValue(p, field.Value);
        return p;
    }
    private void RefreshPreview()
    {
        if (_loading) return;
        try
        {
            var p = ReadFields();
            _preview.Background = AppearanceService.Brush(p.Background);
            var title = new TextBlock { Text = "Your workspace", FontSize = 22, Foreground = AppearanceService.Brush(p.Text) };
            var caption = new TextBlock { Text = "A calm place to plan your day", Foreground = AppearanceService.Brush(p.SecondaryText), TextWrapping = TextWrapping.Wrap };
            var button = new Border { Background = AppearanceService.Brush(p.Accent), CornerRadius = new(6), Padding = new(12, 8, 12, 8),
                Child = new TextBlock { Text = "Primary button preview", Foreground = AppearanceService.Brush(Colours.ReadableText(p.Accent)) } };
            var card = new Border { Padding = new(12), CornerRadius = new(8), BorderThickness = new(1),
                Background = AppearanceService.Brush(p.Surface), BorderBrush = AppearanceService.Brush(p.Border),
                Child = Ui.Stack(new TextBlock { Text = "Card preview", Foreground = AppearanceService.Brush(p.Text) }, button) };
            var notification = new Border { Padding = new(12), CornerRadius = new(8), BorderThickness = new(2),
                Background = AppearanceService.Brush(p.NotificationBackground), BorderBrush = AppearanceService.Brush(p.NotificationBorder),
                Child = Ui.Stack(new TextBlock { Text = "Reminder preview", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = AppearanceService.Brush(p.NotificationText) },
                    new Border { Height = 4, Background = AppearanceService.Brush(p.NotificationAccent) }) };
            _preview.Child = Ui.Stack(title, caption, card, notification);
            var bodyRatio = Math.Min(Colours.Contrast(p.Text, p.Background), Colours.Contrast(p.Text, p.Surface));
            var notificationRatio = Colours.Contrast(p.NotificationText, p.NotificationBackground);
            _contrast.Text = $"Text contrast: app {bodyRatio:0.0}:1 · notification {notificationRatio:0.0}:1";
            _feedback.IsOpen = bodyRatio < 4.5 || notificationRatio < 4.5 || Colours.Contrast(p.SecondaryText, p.Background) < 4.5;
            _feedback.Severity = InfoBarSeverity.Warning;
            _feedback.Title = "Some text may be hard to read";
            _feedback.Message = "Aim for at least 4.5:1 contrast for normal text, or use “Choose readable text colours”.";
        }
        catch (ArgumentException ex) { ShowError(ex.Message); }
    }
    private void ShowError(string message)
    {
        _feedback.IsOpen = true; _feedback.Severity = InfoBarSeverity.Error;
        _feedback.Title = "Check colour"; _feedback.Message = message;
    }
}
