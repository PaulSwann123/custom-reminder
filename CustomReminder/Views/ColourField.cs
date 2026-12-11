using CustomReminder.Models;
using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace CustomReminder.Views;

/// <summary>Any opaque RGB colour, entered as hex or selected in the native spectrum picker.</summary>
public sealed class ColourField : StackPanel
{
    private readonly TextBox _hex;
    private readonly Border _swatch;
    private readonly Button _choose;
    public event Action? Changed;
    public string Value { get => Colours.Normalize(_hex.Text); set => _hex.Text = Colours.Normalize(value); }
    public ColourField(string label, string value)
    {
        Spacing = 4;
        _hex = new TextBox { Text = Colours.Normalize(value), Width = 125, MaxLength = 9 };
        AutomationProperties.SetName(_hex, label + " hex colour");
        _swatch = new Border { Width = 32, Height = 32, CornerRadius = new(6),
            Background = AppearanceService.Brush(value), BorderThickness = new(1),
            BorderBrush = AppearanceService.Brush(AppearanceService.Palette().Border) };
        _choose = new Button { Content = "Choose…" };
        AutomationProperties.SetName(_choose, "Choose " + label.ToLowerInvariant() + " colour");
        _choose.Click += (_, _) =>
        {
            string initial;
            try { initial = Value; } catch (ArgumentException) { initial = "#0067C0"; }
            var picker = new ColorPicker { IsAlphaEnabled = false, IsMoreButtonVisible = false,
                IsHexInputVisible = false, Color = AppearanceService.Color(initial) };
            picker.ColorChanged += (_, args) => Value = AppearanceService.Hex(args.NewColor);
            new Flyout { Content = picker }.ShowAt(_choose);
        };
        _hex.TextChanged += (_, _) =>
        {
            try { _swatch.Background = AppearanceService.Brush(Value); }
            catch (ArgumentException) { }
            Changed?.Invoke();
        };
        Children.Add(Ui.Text(label));
        Children.Add(Ui.Row(_hex, _swatch, _choose));
    }
    public void SetEnabled(bool enabled) { _hex.IsEnabled = enabled; _choose.IsEnabled = enabled; }
}
