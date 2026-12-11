using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

public sealed class NotificationColourEditor : StackPanel
{
    private readonly ToggleSwitch _enabled;
    private readonly ColourField _background;
    private readonly ColourField _text;
    private readonly ColourField _accent;
    private readonly ColourField _border;
    public NotificationColourEditor(Reminder? reminder)
    {
        Spacing = 10;
        var colours = AppearanceService.Notification(reminder);
        _enabled = new() { Header = "Custom colours for this reminder · Premium", IsOn = reminder?.Options.Colours.Enabled == true, IsEnabled = App.Licensing.IsPremium };
        _background = new("Notification background", colours.Background);
        _text = new("Notification text", colours.Text);
        _accent = new("Highlight and buttons", colours.Accent);
        _border = new("Notification border", colours.Border);
        var preview = new Border { Padding = new(16), BorderThickness = new(2), CornerRadius = new(8) };
        var contrast = Ui.Text("");
        void Update()
        {
            try
            {
                var p = Read();
                preview.Background = AppearanceService.Brush(p.Background);
                preview.BorderBrush = AppearanceService.Brush(p.Border);
                preview.Child = Ui.Stack(
                    new TextBlock { Text = "Reminder preview", FontSize = 20, Foreground = AppearanceService.Brush(p.Text) },
                    new Border { Height = 4, Background = AppearanceService.Brush(p.Accent) });
                var ratio = Colours.Contrast(p.Background, p.Text);
                contrast.Text = $"Text contrast: {ratio:0.0}:1" + (ratio < 4.5 ? " · Consider a lighter or darker text colour." : "");
            }
            catch (ArgumentException) { contrast.Text = "Enter a six-digit hex colour such as #6B46C1."; }
        }
        var fields = Ui.Stack(Ui.Text("These colours stay fixed across app themes. Turn off to follow your global notification palette."),
            preview, contrast, _background, _text, _accent, _border,
            Ui.Button("Preview this notification", () => {
                try
                {
                    var p = Read();
                    ToastWindow.Show(reminder?.Title ?? "Reminder preview", reminder?.Message ?? "Your custom notification colours.", preview: p);
                }
                catch (ArgumentException ex) { contrast.Text = ex.Message; }
            }));
        fields.Visibility = _enabled.IsOn ? Visibility.Visible : Visibility.Collapsed;
        _enabled.Toggled += (_, _) => fields.Visibility = _enabled.IsOn ? Visibility.Visible : Visibility.Collapsed;
        foreach (var field in new[] { _background, _text, _accent, _border }) { field.SetEnabled(App.Licensing.IsPremium); field.Changed += Update; }
        Children.Add(_enabled); Children.Add(fields); Update();
    }
    public NotificationColours Read() => new() {
        Enabled = _enabled.IsOn, Background = _background.Value, Text = _text.Value, Accent = _accent.Value, Border = _border.Value
    };
}
