using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WindowParakeet.Core.Dictation;

namespace WindowParakeet.App;

/// <summary>The small pill near the bottom of the screen. It never takes focus or blocks clicks.</summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;

    private readonly DispatcherTimer _notice = new();
    private DictationState _state;
    private string? _working;
    private string? _message;
    private bool _shown;

    public OverlayWindow()
    {
        InitializeComponent();
        _notice.Tick += (_, _) => { _notice.Stop(); _message = null; Render(); };
        SizeChanged += (_, _) => Place();
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate);
        };
    }

    public void SetDictation(DictationState state)
    {
        _state = state;
        if (state is DictationState.Recording or DictationState.HandsFree) { _message = null; Meter.Clear(); }
        Render();
    }

    public void SetLevel(float level) => Meter.SetLevel(level);
    public void ShowWorking(string text) { _working = text; Render(); }
    public void HideWorking() { _working = null; Render(); }

    public void ShowNotice(string message)
    {
        _message = message;
        _notice.Interval = TimeSpan.FromSeconds(Math.Clamp(message.Length / 14.0, 3, 9));
        _notice.Stop();
        _notice.Start();
        Render();
        UIElementAutomationPeer.CreatePeerForElement(Label)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Render()
    {
        var recording = _state is DictationState.Recording or DictationState.HandsFree;
        var thinking = !recording && _message is null && (_working is not null || _state == DictationState.Transcribing);
        var text = recording ? (_state == DictationState.HandsFree ? "Listening. Tap the key to finish, Esc to cancel" : "")
            : _message ?? _working ?? (thinking ? "Transcribing..." : null);
        if (text is null) { Fade(false); return; }

        Meter.IsThinking = thinking;
        Meter.Visibility = recording || thinking ? Visibility.Visible : Visibility.Collapsed;
        Label.Text = text;
        Label.Margin = new Thickness(Meter.Visibility == Visibility.Visible && text.Length > 0 ? 12 : 0, 0, 0, 0);
        if (!IsVisible) Show();
        Place();
        Fade(true);
    }

    private void Fade(bool show)
    {
        if (show == _shown) return;
        _shown = show;
        var time = TimeSpan.FromMilliseconds(!SystemParameters.ClientAreaAnimation ? 0 : show ? 160 : 120);
        var ease = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
        var fade = new DoubleAnimation(show ? 1 : 0, time) { EasingFunction = ease };
        fade.Completed += (_, _) => { if (!_shown) Hide(); };
        Pill.BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(show ? 0 : 14, time) { EasingFunction = ease });
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 24;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint window, int index, int value);
}
