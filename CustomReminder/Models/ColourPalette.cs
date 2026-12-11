using System.Globalization;

namespace CustomReminder.Models;

public sealed class ColourPalette
{
    public string Background { get; set; } = "#F3F3F3";
    public string Surface { get; set; } = "#FFFFFF";
    public string Text { get; set; } = "#1B1B1B";
    public string SecondaryText { get; set; } = "#5D5D5D";
    public string Border { get; set; } = "#D5D5D5";
    public string Accent { get; set; } = "#0067C0";
    public string NotificationBackground { get; set; } = "#FFFFFF";
    public string NotificationText { get; set; } = "#1B1B1B";
    public string NotificationAccent { get; set; } = "#0067C0";
    public string NotificationBorder { get; set; } = "#C5D9ED";

    public static ColourPalette Default(bool dark) => dark ? new() {
        Background = "#202020", Surface = "#2B2B2B", Text = "#F5F5F5", SecondaryText = "#C3C3C3",
        Border = "#454545", Accent = "#60CDFF", NotificationBackground = "#2B2B2B",
        NotificationText = "#FFFFFF", NotificationAccent = "#60CDFF", NotificationBorder = "#536471"
    } : new();

    public void Validate()
    {
        foreach (var property in typeof(ColourPalette).GetProperties())
            property.SetValue(this, Colours.Normalize((string)property.GetValue(this)!));
    }
}

public sealed class NotificationColours
{
    public bool Enabled { get; set; }
    public string Background { get; set; } = "#FFFFFF";
    public string Text { get; set; } = "#1B1B1B";
    public string Accent { get; set; } = "#0067C0";
    public string Border { get; set; } = "#C5D9ED";
    public void Validate()
    {
        Background = Colours.Normalize(Background); Text = Colours.Normalize(Text);
        Accent = Colours.Normalize(Accent); Border = Colours.Normalize(Border);
    }
}

/// <summary>Opaque RGB colours, kept independent of WinUI for persistence and regression tests.</summary>
public static class Colours
{
    public static string Normalize(string text)
    {
        var hex = (text ?? "").Trim().TrimStart('#');
        // Accept legacy opaque ARGB settings, but never make app surfaces transparent.
        if (hex.Length == 8 && hex.StartsWith("FF", StringComparison.OrdinalIgnoreCase)) hex = hex[2..];
        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            throw new ArgumentException("Enter a six-digit colour such as #6B46C1.");
        return "#" + hex.ToUpperInvariant();
    }
    public static (byte R, byte G, byte B) Rgb(string text)
    {
        var value = uint.Parse(Normalize(text)[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }
    private static double Luminance(string text)
    {
        static double Linear(byte value)
        {
            var s = value / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        var (r, g, b) = Rgb(text);
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }
    public static double Contrast(string a, string b)
    {
        var l1 = Luminance(a); var l2 = Luminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }
    public static string ReadableText(string background) =>
        Contrast(background, "#FFFFFF") >= Contrast(background, "#000000") ? "#FFFFFF" : "#000000";
}
