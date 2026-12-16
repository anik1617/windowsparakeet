using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WindowParakeet.Core.Dictation;

namespace WindowParakeet.App;

/// <summary>The small pill near the bottom of the screen. It never takes focus or blocks clicks.</summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const int BarCount = 9;

    private readonly DispatcherTimer _notice = new();
    private readonly float[] _levels = new float[BarCount];
    private DictationState _state;
    private string? _working;
    private string? _message;

    public OverlayWindow()
    {
        InitializeComponent();
        for (var i = 0; i < BarCount; i++)
            Bars.Children.Add(new Rectangle { Width = 3, Height = 4, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1.5, 0, 1.5, 0), Fill = (Brush)FindResource("Coral") });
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
        if (state is DictationState.Recording or DictationState.HandsFree) { _message = null; Array.Clear(_levels); DrawBars(); }
        Render();
    }

    public void SetLevel(float level)
    {
        Array.Copy(_levels, 1, _levels, 0, BarCount - 1);
        _levels[^1] = level;
        DrawBars();
    }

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
        var text = recording ? (_state == DictationState.HandsFree ? "Listening. Tap the key to finish, Esc to cancel" : "")
            : _message ?? _working ?? (_state == DictationState.Transcribing ? "Transcribing..." : null);
        Bars.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        Label.Text = text ?? "";
        Label.Margin = new Thickness(recording && text?.Length > 0 ? 10 : 0, 0, 0, 0);
        if (text is null) { Hide(); return; }
        if (!IsVisible) Show();
        Place();
    }

    private void DrawBars()
    {
        for (var i = 0; i < BarCount; i++)
            // Speech sits in the upper half of the range, so the quiet end is cut off to make movement visible.
            ((Rectangle)Bars.Children[i]).Height = 4 + 16 * Math.Clamp((_levels[i] - 0.25) / 0.55, 0, 1);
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
