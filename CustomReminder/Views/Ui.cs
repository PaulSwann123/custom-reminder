using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace CustomReminder.Views;

internal static class Ui
{
    public static TextBlock Text(string text, double size = 14) => new() {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Tag = "Appearance.Text",
        Foreground = Services.AppearanceService.Brush(Services.AppearanceService.Palette().Text)
    };
    public static Button Button(string text, Action action, bool accent = false)
    {
        var button = new Button { Content = text };
        if (accent) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { _ = Error(button.XamlRoot, ex); } };
        return button;
    }
    public static Button AsyncButton(string text, Func<Task> action, bool accent = false)
    {
        var button = new Button { Content = text };
        if (accent) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            catch (Exception ex) { await Error(button.XamlRoot, ex); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }
    public static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = 12 };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
    public static ScrollViewer Row(params UIElement[] children)
    {
        var panel = Stack(children); panel.Orientation = Orientation.Horizontal;
        return new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }
    public static Border Card(UIElement content) => new() {
        Child = content, Padding = new Thickness(18), CornerRadius = new CornerRadius(12),
        BorderThickness = new Thickness(1), Tag = "Appearance.Card",
        BorderBrush = Services.AppearanceService.Brush(Services.AppearanceService.Palette().Border),
        Background = Services.AppearanceService.Brush(Services.AppearanceService.Palette().Surface)
    };
    public static ScrollViewer PageContent(StackPanel panel) => new() {
        Content = panel, Padding = new Thickness(24), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
    public static Task Error(XamlRoot root, Exception ex)
    {
        App.ReportError("User action", ex);
        return Message(root, "Could not complete this action", ex.Message);
    }
    public static async Task Message(XamlRoot root, string title, string text) =>
        await new ContentDialog { XamlRoot = root, Title = title, Content = Text(text),
            CloseButtonText = "OK" }.ShowAsync();
    public static async Task<bool> Confirm(XamlRoot root, string title, string text, string action = "Continue") =>
        await new ContentDialog { XamlRoot = root, Title = title, Content = Text(text),
            PrimaryButtonText = action, CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
        }.ShowAsync() == ContentDialogResult.Primary;
    public static bool Premium() => App.Licensing.IsPremium;
    public static UIElement Upgrade(string feature) => Card(Stack(Text($"{feature} is included with Premium.", 18),
        Text("A Premium subscription (£1.99/month or £10.99/year) unlocks every advanced feature."),
        Button("View Premium", () => App.MainWindowInstance?.NavigateTo("premium"), true)));
}
