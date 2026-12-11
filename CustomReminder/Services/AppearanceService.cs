using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Text.Json;
using CustomReminder.Models;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace CustomReminder.Services;

public static class AppearanceService
{
    private sealed class FontSize { public double Value; }
    private static readonly ConditionalWeakTable<DependencyObject, FontSize> Sizes = new();
    private static ResourceDictionary? _overrides;
    private static readonly Dictionary<bool, ResourceDictionary> ThemeResources = new();
    public static bool HighContrast => new AccessibilitySettings().HighContrast;
    public static bool CustomColours => App.Licensing.IsPremium && App.Settings.Get("CustomColourMode", "false") == "true" && !HighContrast;
    public static bool IsDark => App.Settings.Theme switch {
        "Dark" => true, "Light" => false,
        _ => (App.MainWindowInstance?.Content as FrameworkElement)?.ActualTheme == ElementTheme.Dark ||
             (App.MainWindowInstance is null && Application.Current.RequestedTheme == ApplicationTheme.Dark)
    };
    public static Color Color(string hex)
    {
        var (r, g, b) = Colours.Rgb(hex);
        return Windows.UI.Color.FromArgb(255, r, g, b);
    }
    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    public static SolidColorBrush Brush(string hex) => new(Color(hex));

    public static ColourPalette ReadSavedPalette(bool dark)
    {
        try
        {
            var palette = JsonSerializer.Deserialize<ColourPalette>(App.Settings.Get(dark ? "Palette.Dark" : "Palette.Light", "null"));
            if (palette is not null) { palette.Validate(); return palette; }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { App.ReportError("Load colour palette", ex); }
        var fallback = ColourPalette.Default(dark);
        if (!string.IsNullOrEmpty(App.Settings.AccentColor))
            try { fallback.Accent = Colours.Normalize(App.Settings.AccentColor); } catch (ArgumentException) { }
        return fallback;
    }
    public static ColourPalette Palette(bool? dark = null)
    {
        if (HighContrast)
        {
            var ui = new UISettings();
            var background = Hex(ui.UIElementColor(UIElementType.Window));
            var text = Hex(ui.UIElementColor(UIElementType.WindowText));
            var accent = Hex(ui.UIElementColor(UIElementType.Highlight));
            return new() { Background = background, Surface = background, Text = text, SecondaryText = text,
                Border = text, Accent = accent, NotificationBackground = background, NotificationText = text,
                NotificationAccent = accent, NotificationBorder = text };
        }
        var result = CustomColours ? ReadSavedPalette(dark ?? IsDark) : ColourPalette.Default(dark ?? IsDark);
        if (!CustomColours && App.Licensing.IsPremium && !string.IsNullOrEmpty(App.Settings.AccentColor))
            try { result.Accent = Colours.Normalize(App.Settings.AccentColor); } catch (ArgumentException) { }
        return result;
    }
    public static NotificationColours Notification(Reminder? reminder = null)
    {
        if (App.Licensing.IsPremium && !HighContrast && reminder?.Options.Colours.Enabled == true)
            return reminder.Options.Colours;
        var palette = Palette();
        return new() { Background = palette.NotificationBackground, Text = palette.NotificationText,
            Accent = CustomColours || reminder is null ? palette.NotificationAccent : Colours.Normalize(reminder.CategoryColor),
            Border = palette.NotificationBorder };
    }

    /// <summary>Owned, theme-specific brush instances. Mutating them updates existing controls immediately.</summary>
    public static void UpdateResources()
    {
        if (HighContrast)
        {
            if (_overrides is not null) Application.Current.Resources.MergedDictionaries.Remove(_overrides);
            foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2",
                "SystemAccentColorLight3", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3" })
                Application.Current.Resources.Remove(key);
            return;
        }
        if (_overrides is null)
        {
            _overrides = new();
            foreach (var dark in new[] { false, true })
            {
                var dictionary = new ResourceDictionary();
                ThemeResources[dark] = dictionary;
                _overrides.ThemeDictionaries[dark ? "Dark" : "Light"] = dictionary;
            }
        }
        foreach (var dark in new[] { false, true })
        {
            var p = Palette(dark);
            var dictionary = ThemeResources[dark];
            void Set(string key, string value)
            {
                if (dictionary.ContainsKey(key) && dictionary[key] is SolidColorBrush brush) brush.Color = Color(value);
                else dictionary[key] = Brush(value);
            }
            foreach (var key in new[] { "AppBackgroundBrush", "ApplicationPageBackgroundThemeBrush", "SolidBackgroundFillColorBaseBrush",
                "NavigationViewDefaultPaneBackground", "NavigationViewExpandedPaneBackground", "NavigationViewTopPaneBackground",
                "NavigationViewContentBackground" }) Set(key, p.Background);
            foreach (var key in new[] { "AppSurfaceBrush", "CardBackgroundFillColorDefaultBrush", "CardBackgroundFillColorSecondaryBrush",
                "LayerFillColorDefaultBrush", "SolidBackgroundFillColorSecondaryBrush" }) Set(key, p.Surface);
            foreach (var key in new[] { "AppTextBrush", "TextFillColorPrimaryBrush" }) Set(key, p.Text);
            foreach (var key in new[] { "AppSecondaryTextBrush", "TextFillColorSecondaryBrush", "TextFillColorTertiaryBrush" }) Set(key, p.SecondaryText);
            foreach (var key in new[] { "AppBorderBrush", "CardStrokeColorDefaultBrush", "SurfaceStrokeColorDefaultBrush" }) Set(key, p.Border);
            foreach (var key in new[] { "AppAccentBrush", "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush",
                "AccentFillColorTertiaryBrush", "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush",
                "AccentButtonBackground", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
                "ToggleSwitchFillOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
                "CheckBoxCheckBackgroundFillChecked", "RadioButtonOuterEllipseFillChecked" }) Set(key, p.Accent);
            foreach (var key in new[] { "TextOnAccentFillColorPrimaryBrush", "TextOnAccentFillColorSecondaryBrush",
                "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed" })
                Set(key, Colours.ReadableText(p.Accent));
            dictionary["SystemAccentColor"] = Color(p.Accent);
        }
        if (!Application.Current.Resources.MergedDictionaries.Contains(_overrides))
            Application.Current.Resources.MergedDictionaries.Add(_overrides);
        var accent = Palette().Accent;
        foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2",
            "SystemAccentColorLight3", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3" })
            Application.Current.Resources[key] = Color(accent);
    }
    public static double TextScale() =>
        double.TryParse(App.Settings.Get("TextScale", "1"), System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var s) ? Math.Clamp(s, 0.9, 1.5) : 1;

    public static void Apply(DependencyObject root) => Apply(root, TextScale());

/// <param name="scale">Explicit scale, allowing live preview of an unsaved value.</param>
    public static void Apply(DependencyObject root, double scale)
    {
        var premium = App.Licensing.IsPremium;
        var font = premium ? App.Settings.Get("FontFamily", "Segoe UI") : "Segoe UI";
        scale = Math.Clamp(scale, 0.9, 1.5);
        ApplyNode(root, new FontFamily(font), scale, Palette(), double.NaN);
        Models.DisplayFormats.DatePattern = App.Settings.Get("DateFormat", "d");
        Models.DisplayFormats.TimePattern = App.Settings.Get("TimeFormat", "t");
    }

    /// <summary>
    /// Scales every text element from its original recorded baseline. Only FontSize/FontFamily on
    /// genuine TextBlock/Control elements are ever written, since touching control-only font
    /// properties on plain panels crashes the XAML runtime outright.
    /// <paramref name="inheritedScaledSize"/> is the scaled size this node inherits, or NaN at the
    /// root. An element first encountered after scaling began reads its ancestor's already-scaled
    /// value through inheritance; when its value is purely inherited (identical to the context)
    /// that scaling is stripped before the baseline is recorded, so it is never scaled twice.
    /// Once recorded, baselines never change, which makes repeated passes at different scales,
    /// such as live-preview drags, exact in both directions.
    /// </summary>
    private static void ApplyNode(DependencyObject node, FontFamily font, double scale, ColourPalette palette, double inheritedScaledSize)
    {
        // Fluent glyphs must keep their icon font.
        if (node is IconElement) return;
        if (node is Border card && card.Tag as string == "Appearance.Card")
        { card.Background = Brush(palette.Surface); card.BorderBrush = Brush(palette.Border); }

        var childContext = inheritedScaledSize;
        double Baseline(double raw) =>
            !double.IsNaN(inheritedScaledSize) && raw == inheritedScaledSize ? raw / scale : raw;

        if (node is TextBlock text)
        {
            if (text.Tag as string == "Appearance.Text") text.Foreground = Brush(palette.Text);
            var baseline = Sizes.GetValue(text, t => new FontSize { Value = Baseline(((TextBlock)t).FontSize) });
            text.FontFamily = font; text.FontSize = baseline.Value * scale;
            childContext = text.FontSize;
        }
        else if (node is Control control)
        {
            var baseline = Sizes.GetValue(control, t => new FontSize { Value = Baseline(((Control)t).FontSize) });
            control.FontFamily = font; control.FontSize = baseline.Value * scale;
            childContext = control.FontSize;
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            ApplyNode(VisualTreeHelper.GetChild(node, i), font, scale, palette, childContext);
    }
}