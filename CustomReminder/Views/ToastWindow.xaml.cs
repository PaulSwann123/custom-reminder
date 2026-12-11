using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using CustomReminder.Models;
using CustomReminder.Services;

namespace CustomReminder.Views;

/// <summary>
/// In-app toast popup — used when real Windows toast notifications are
/// unavailable (unpackaged mode) or when custom colours are configured.
/// Entrance/exit animation, position, timing and stacking are fully
/// user-configurable and honour Windows reduced-motion settings.
/// </summary>
public sealed partial class ToastWindow : Window
{
    private const int PopupWidth = 400;
    private const int PopupHeight = 160;
    private const double TickMs = 15;

    private static readonly List<ToastWindow> _open = new();
    private static bool? _animationsEnabled;

    private readonly DispatcherTimer _life;
    private DispatcherTimer? _anim;
    private readonly Stopwatch _animClock = new();
    private readonly int _slot;
    private bool _exiting;

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

    /// <summary>Windows "Show animations" accessibility setting (SPI_GETCLIENTAREAANIMATION).</summary>
    private static bool AnimationsEnabled
    {
        get
        {
            if (_animationsEnabled is null)
            {
                var v = 1;
                try { SystemParametersInfo(0x1042, 0, ref v, 0); } catch { v = 1; }
                _animationsEnabled = v != 0;
            }
            return _animationsEnabled.Value;
        }
    }

    private ToastWindow(string title, string message, string colorHex, Reminder? reminder, NotificationColours? preview)
    {
        this.InitializeComponent();
        App.ApplyTheme(Card);

        TitleText.Text = title;
        MessageText.Text = message;
        DescText.Text = string.IsNullOrWhiteSpace(reminder?.CategoryName)
            ? "Custom Reminder" : reminder!.CategoryName;
        try
        {
            IconImage.Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "LogoSource.png")));
        }
        catch { }

        var colours = preview ?? AppearanceService.Notification(reminder);
        if (preview is null && reminder is null && !AppearanceService.CustomColours)
            colours.Accent = Colours.Normalize(colorHex);
        Card.Background = AppearanceService.Brush(colours.Background);
        Card.BorderBrush = AppearanceService.Brush(colours.Border);
        TitleText.Foreground = MessageText.Foreground = DescText.Foreground = AppearanceService.Brush(colours.Text);
        AccentBar.Background = AppearanceService.Brush(colours.Accent);
        Card.Loaded += (_, _) => AppearanceService.Apply(Card);

        var appWindow = this.AppWindow;
        appWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        if (appWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsResizable = false;
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.SetBorderAndTitleBar(false, false);
        }
        appWindow.Resize(new SizeInt32(PopupWidth, PopupHeight));

        _slot = LowestFreeSlot();
        _open.Add(this);

        var (start, end) = PositionsFor(App.Settings.PopupEntrance, entrance: true);
        appWindow.Move(start);
        Card.Opacity = OpacityAt(App.Settings.PopupEntrance, entrance: true, progress: 0);
        ApplyScale(App.Settings.PopupEntrance, entrance: true, progress: 0);

        _life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
        _life.Tick += (_, _) => BeginExit();
        this.Closed += (_, _) => { _anim?.Stop(); _life.Stop(); _open.Remove(this); };
        _life.Start();

        RunAnimation(App.Settings.PopupEntrance, entrance: true, start, end, null);
    }

    // ---------- Geometry ----------

    private static int LowestFreeSlot()
    {
        var slot = 0;
        while (_open.Any(w => w._slot == slot)) slot++;
        return slot;
    }

    /// <summary>Final on-screen position for the given stack slot.</summary>
    private PointInt32 FinalPosition()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var wa = area.WorkArea;
        var m = App.Settings.PopupMargin;
        var s = App.Settings.PopupSpacing;
        var right = App.Settings.PopupPosition is "BottomRight" or "TopRight";
        var top = App.Settings.PopupPosition is "TopRight" or "TopLeft";

        var x = right ? wa.X + wa.Width - PopupWidth - m : wa.X + m;
        var y = top
            ? wa.Y + m + _slot * (PopupHeight + s)
            : wa.Y + wa.Height - m - _slot * (PopupHeight + s) - PopupHeight;
        return new PointInt32(x, Math.Max(wa.Y, y));
    }

    /// <summary>Start (entrance) or target (exit) positions for a slide kind.</summary>
    private (PointInt32 from, PointInt32 to) PositionsFor(string kind, bool entrance)
    {
        var end = FinalPosition();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var wa = area.WorkArea;
        var outside = kind switch
        {
            "SlideRight" => new PointInt32(wa.X + wa.Width, end.Y),
            "SlideLeft" => new PointInt32(wa.X - PopupWidth, end.Y),
            "SlideTop" => new PointInt32(end.X, wa.Y - PopupHeight),
            "SlideBottom" => new PointInt32(end.X, wa.Y + wa.Height),
            _ => end
        };
        return (outside, end);
    }

    // ---------- Animation ----------

    private static double Ease(double t, string easing) => easing switch
    {
        "Linear" => t,
        "EaseIn" => t * t * t,
        "EaseInOut" => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2,
        "Spring" => 1 - Math.Cos(t * Math.PI * 2.2) * Math.Pow(1 - t, 3),
        _ => 1 - Math.Pow(1 - t, 3) // EaseOut (default)
    };

    private static bool IsSlide(string kind) => kind.StartsWith("Slide", StringComparison.Ordinal);
    private static double OpacityAt(string kind, bool entrance, double progress) =>
        kind == "Fade" ? (entrance ? progress : 1 - progress) :
        kind == "Scale" ? (entrance ? progress : 1 - progress) : 1;

    private void ApplyScale(string kind, bool entrance, double progress)
    {
        if (kind != "Scale") { CardTransform.ScaleX = CardTransform.ScaleY = 1; return; }
        var s = entrance ? 0.6 + 0.4 * progress : 1 - 0.4 * progress;
        CardTransform.ScaleX = CardTransform.ScaleY = s;
    }

    /// <summary>Timer-driven interpolation — moves the real HWND for slides so the
    /// animation is identical whether the app is minimised or the user is elsewhere.</summary>
    private void RunAnimation(string kind, bool entrance, PointInt32 from, PointInt32 to, Action? done)
    {
        if (kind == "Instant" || !AnimationsEnabled)
        {
            AppWindow.Move(to);
            Card.Opacity = OpacityAt(kind, entrance, entrance ? 1 : 0);
            ApplyScale(kind, entrance, 1);
            done?.Invoke();
            return;
        }

        _anim?.Stop();
        _animClock.Restart();
        var durationMs = App.Settings.PopupDurationMs * 100.0 / App.Settings.PopupSpeedPercent;
        var easing = App.Settings.PopupEasing;
        _anim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
        _anim.Tick += (_, _) =>
        {
            var raw = Math.Min(1.0, _animClock.ElapsedMilliseconds / durationMs);
            var p = Ease(raw, easing);
            if (IsSlide(kind))
                AppWindow.Move(new PointInt32(
                    (int)(from.X + (to.X - from.X) * p),
                    (int)(from.Y + (to.Y - from.Y) * p)));
            Card.Opacity = OpacityAt(kind, entrance, p);
            ApplyScale(kind, entrance, p);
            if (raw >= 1.0)
            {
                _anim?.Stop();
                AppWindow.Move(to);
                Card.Opacity = OpacityAt(kind, entrance, 1);
                ApplyScale(kind, entrance, 1);
                done?.Invoke();
            }
        };
        _anim.Start();
    }

    private void BeginExit()
    {
        if (_exiting) return;
        _exiting = true;
        _life.Stop();
        var kind = App.Settings.PopupExit;
        var (from, to) = PositionsFor(kind, entrance: false);
        // Slide exits travel from the popup's current spot to the screen edge.
        RunAnimation(kind, entrance: false, AppWindow.Position, to, () => this.Close());
    }

    // ---------- Events ----------

    private void Close_Click(object sender, RoutedEventArgs e) => BeginExit();
    private void Dismiss_Click(object sender, RoutedEventArgs e) => BeginExit();

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindowInstance?.BringToFront();
        BeginExit();
    }

    public static void Show(string title, string message, string colorHex = "#FF0078D4", Reminder? reminder = null, NotificationColours? preview = null)
    {
        try
        {
            var win = new ToastWindow(title, message, colorHex, reminder, preview);
            win.Activate();
        }
        catch (Exception ex) { App.ReportError("Show desktop notification", ex); }
    }
}
