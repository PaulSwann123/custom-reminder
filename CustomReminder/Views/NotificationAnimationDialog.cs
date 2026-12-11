using CustomReminder.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace CustomReminder.Views;

/// <summary>
/// Customises the desktop notification popup's entrance/exit animation,
/// timing, easing, position and stacking. Changes apply and persist
/// immediately; a live preview replays them inside the dialog and the
/// Test button fires a real popup.
/// </summary>
public sealed class NotificationAnimationDialog : ContentDialog
{
    private static readonly (string Key, string Label)[] Entrances =
    [
        ("SlideRight", "Slide in from right (default)"), ("SlideBottom", "Slide in from bottom"),
        ("SlideLeft", "Slide in from left"), ("SlideTop", "Slide in from top"),
        ("Fade", "Fade in"), ("Scale", "Scale in"), ("Instant", "Instant")
    ];
    private static readonly (string Key, string Label)[] Exits =
    [
        ("SlideRight", "Slide out to right (default)"), ("SlideBottom", "Slide out to bottom"),
        ("SlideLeft", "Slide out to left"), ("SlideTop", "Slide out to top"),
        ("Fade", "Fade out"), ("Scale", "Scale out"), ("Instant", "Instant")
    ];
    private static readonly (string Key, string Label)[] Easings =
    [
        ("EaseOut", "Smooth ease-out (default)"), ("Linear", "Linear"), ("EaseIn", "Ease in"),
        ("EaseInOut", "Ease in-out"), ("Spring", "Spring")
    ];
    private static readonly (string Key, string Label)[] Positions =
    [
        ("BottomRight", "Bottom right (default)"), ("BottomLeft", "Bottom left"),
        ("TopRight", "Top right"), ("TopLeft", "Top left")
    ];

    private readonly ComboBox _entrance = new() { Header = "Entrance animation" };
    private readonly ComboBox _exit = new() { Header = "Exit animation" };
    private readonly ComboBox _easing = new() { Header = "Easing" };
    private readonly ComboBox _position = new() { Header = "Popup position" };
    private readonly Slider _duration = new() { Header = "Duration (milliseconds)", Minimum = 100, Maximum = 2000, StepFrequency = 25 };
    private readonly Slider _speed = new() { Header = "Speed", Minimum = 25, Maximum = 400, StepFrequency = 25 };
    private readonly Slider _margin = new() { Header = "Distance from screen edges (px)", Minimum = 0, Maximum = 200, StepFrequency = 4 };
    private readonly Slider _spacing = new() { Header = "Spacing between stacked notifications (px)", Minimum = 0, Maximum = 100, StepFrequency = 4 };
    private readonly TextBlock _speedText = new() { Opacity = 0.7 };

    // Live preview: a mini "desktop" the mock card animates across.
    private const double StageW = 340, StageH = 190, MockW = 150, MockH = 62;
    private readonly Canvas _stage = new() { Width = StageW, Height = StageH };
    private readonly CompositeTransform _mockT = new();
    private readonly DispatcherTimer _replay = new();
    private Storyboard? _sb;
    private bool _loading;

    public NotificationAnimationDialog()
    {
        Title = "Desktop notification animations";
        CloseButtonText = "Done";
        SecondaryButtonText = "Reset to defaults";

        foreach (var (combo, list, current) in new[]
        {
            (_entrance, Entrances, App.Settings.PopupEntrance),
            (_exit, Exits, App.Settings.PopupExit),
            (_easing, Easings, App.Settings.PopupEasing),
            (_position, Positions, App.Settings.PopupPosition)
        })
        {
            combo.ItemsSource = list.Select(i => i.Label);
            combo.SelectedIndex = Math.Max(0, Array.FindIndex(list, i => i.Key == current));
            combo.Width = 320;
        }
        _duration.Value = App.Settings.PopupDurationMs;
        _speed.Value = App.Settings.PopupSpeedPercent;
        _margin.Value = App.Settings.PopupMargin;
        _spacing.Value = App.Settings.PopupSpacing;
        _speedText.Text = $"{(int)_speed.Value}% of normal";

        var mock = BuildMockCard();
        Canvas.SetLeft(mock, 0); Canvas.SetTop(mock, 0);
        _stage.Children.Add(mock);
        var frame = new Border
        {
            CornerRadius = new(8), BorderThickness = new(1), Margin = new(0, 0, 0, 4),
            BorderBrush = AppearanceService.Brush(AppearanceService.Palette().Border),
            Child = _stage, Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry { Rect = new(0, 0, StageW, StageH) }
        };

        var panel = Ui.Stack(
            Ui.Text("Preview"),
            frame,
            _entrance, _exit, _duration, _speed, _speedText, _easing,
            _position, _margin, _spacing,
            Ui.Button("Test notification", () =>
                ToastWindow.Show("Test notification", "Your notification animation settings look like this.")),
            Ui.Text("Animations respect the Windows reduced-motion setting. Changes save automatically.")
        );
        Content = new ScrollViewer { Content = panel, MaxHeight = 640, MinWidth = 360, MaxWidth = 560 };

        _entrance.SelectionChanged += (_, _) => { if (_loading) return; App.Settings.PopupEntrance = Entrances[_entrance.SelectedIndex].Key; Replay(); };
        _exit.SelectionChanged += (_, _) => { if (_loading) return; App.Settings.PopupExit = Exits[_exit.SelectedIndex].Key; Replay(); };
        _easing.SelectionChanged += (_, _) => { if (_loading) return; App.Settings.PopupEasing = Easings[_easing.SelectedIndex].Key; Replay(); };
        _position.SelectionChanged += (_, _) => { if (_loading) return; App.Settings.PopupPosition = Positions[_position.SelectedIndex].Key; Replay(); };
        _duration.ValueChanged += (_, e) => { if (_loading) return; App.Settings.PopupDurationMs = (int)e.NewValue; Replay(); };
        _speed.ValueChanged += (_, e) => { if (_loading) return; App.Settings.PopupSpeedPercent = (int)e.NewValue; _speedText.Text = $"{(int)e.NewValue}% of normal"; Replay(); };
        _margin.ValueChanged += (_, e) => { if (_loading) return; App.Settings.PopupMargin = (int)e.NewValue; Replay(); };
        _spacing.ValueChanged += (_, e) => { if (_loading) return; App.Settings.PopupSpacing = (int)e.NewValue; };

        // Debounced replay of the preview as settings change.
        _replay.Interval = TimeSpan.FromMilliseconds(350);
        _replay.Tick += (_, _) => { _replay.Stop(); PlayPreview(); };
        SecondaryButtonClick += (_, args) => { args.Cancel = true; Reset(); Replay(); };
        Loaded += (_, _) => Replay();
        Closed += (_, _) => { _replay.Stop(); _sb?.Stop(); };
    }

    private void Reset()
    {
        _loading = true;
        App.Settings.SetMany(new Dictionary<string, string>
        {
            ["PopupEntrance"] = "SlideRight", ["PopupExit"] = "SlideRight",
            ["PopupDurationMs"] = "350", ["PopupSpeedPercent"] = "100",
            ["PopupEasing"] = "EaseOut", ["PopupPosition"] = "BottomRight",
            ["PopupMargin"] = "16", ["PopupSpacing"] = "12"
        });
        _entrance.SelectedIndex = _exit.SelectedIndex = 0;
        _easing.SelectedIndex = _position.SelectedIndex = 0;
        _duration.Value = 350; _speed.Value = 100; _margin.Value = 16; _spacing.Value = 12;
        _speedText.Text = "100% of normal";
        _loading = false;
    }

    private UIElement BuildMockCard()
    {
        var p = AppearanceService.Palette();
        var card = new Border
        {
            Width = MockW, Height = MockH, CornerRadius = new(6), Padding = new(8),
            BorderThickness = new(1), RenderTransformOrigin = new(0.5, 0.5),
            RenderTransform = _mockT,
            Background = AppearanceService.Brush(p.Surface),
            BorderBrush = AppearanceService.Brush(p.Border),
            Child = new StackPanel
            {
                Children =
                {
                    new Border { Height = 3, CornerRadius = new(1.5), Background = AppearanceService.Brush(p.Accent) },
                    new TextBlock { Text = "Reminder", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = AppearanceService.Brush(p.Text), Margin = new(0, 3, 0, 0) },
                    new TextBlock { Text = "Notification preview", FontSize = 11, Opacity = 0.7,
                        Foreground = AppearanceService.Brush(p.Text) }
                }
            }
        };
        return card;
    }

    private void Replay()
    {
        _replay.Stop();
        _replay.Start();
    }

    private static EasingFunctionBase? MapEasing(string key) => key switch
    {
        "EaseIn" => new QuadraticEase { EasingMode = EasingMode.EaseIn },
        "EaseInOut" => new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        "Spring" => new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 },
        "Linear" => null,
        _ => new CubicEase { EasingMode = EasingMode.EaseOut } // EaseOut default
    };

    /// <summary>End position of the mock card inside the preview stage.</summary>
    private (double x, double y) MockEnd()
    {
        var m = App.Settings.PopupMargin * 0.5; // scaled down for the mini stage
        var right = App.Settings.PopupPosition is "BottomRight" or "TopRight";
        var top = App.Settings.PopupPosition is "TopRight" or "TopLeft";
        return (right ? StageW - MockW - m : m, top ? m : StageH - MockH - m);
    }

    private void PlayPreview()
    {
        _sb?.Stop();
        var (ex, ey) = MockEnd();
        var ms = App.Settings.PopupDurationMs * 100.0 / App.Settings.PopupSpeedPercent;
        var dur = new Duration(TimeSpan.FromMilliseconds(ms));
        var ease = MapEasing(App.Settings.PopupEasing);
        var mock = (UIElement)_stage.Children[0];
        Canvas.SetLeft(mock, ex); Canvas.SetTop(mock, ey);
        _mockT.TranslateX = _mockT.TranslateY = 0;
        _mockT.ScaleX = _mockT.ScaleY = 1;
        ((FrameworkElement)mock).Opacity = 1;

        var sb = new Storyboard();
        void Add(string property, double from, double to, double beginMs)
        {
            var a = new DoubleAnimation { From = from, To = to, Duration = dur, EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(beginMs) };
            Storyboard.SetTarget(a, _mockT);
            Storyboard.SetTargetProperty(a, property);
            sb.Children.Add(a);
        }
        void AddOpacity(double from, double to, double beginMs)
        {
            var a = new DoubleAnimation { From = from, To = to, Duration = dur, EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(beginMs) };
            Storyboard.SetTarget(a, mock);
            Storyboard.SetTargetProperty(a, "Opacity");
            sb.Children.Add(a);
        }

        var entrance = App.Settings.PopupEntrance;
        var exit = App.Settings.PopupExit;
        var hold = ms + 350; // hold time before the exit animation
        switch (entrance)
        {
            case "SlideRight": Add("TranslateX", StageW - ex, 0, 0); break;
            case "SlideLeft": Add("TranslateX", -(ex + MockW), 0, 0); break;
            case "SlideBottom": Add("TranslateY", StageH - ey, 0, 0); break;
            case "SlideTop": Add("TranslateY", -(ey + MockH), 0, 0); break;
            case "Fade": AddOpacity(0, 1, 0); break;
            case "Scale": Add("ScaleX", 0.6, 1, 0); Add("ScaleY", 0.6, 1, 0); AddOpacity(0, 1, 0); break;
            default: break; // Instant
        }
        switch (exit)
        {
            case "SlideRight": Add("TranslateX", 0, StageW - ex, hold); break;
            case "SlideLeft": Add("TranslateX", 0, -(ex + MockW), hold); break;
            case "SlideBottom": Add("TranslateY", 0, StageH - ey, hold); break;
            case "SlideTop": Add("TranslateY", 0, -(ey + MockH), hold); break;
            case "Fade": AddOpacity(1, 0, hold); break;
            case "Scale": Add("ScaleX", 1, 0.6, hold); Add("ScaleY", 1, 0.6, hold); AddOpacity(1, 0, hold); break;
            default: break; // Instant
        }
        _sb = sb;
        sb.Begin();
    }
}
