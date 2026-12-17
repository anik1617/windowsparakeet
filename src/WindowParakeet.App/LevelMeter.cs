using System.Windows;
using System.Windows.Media;

namespace WindowParakeet.App;

/// <summary>
/// A small dithered picture of the voice, spreading out from the middle. It is the same idea as the large one in
/// the main window, drawn here without a browser so that it can appear at once.
/// </summary>
public sealed class LevelMeter : FrameworkElement
{
    private const int Columns = 27, Rows = 9, Cell = 3, Gap = 1;
    private static readonly int[] Threshold = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5]; // 4 x 4 Bayer pattern
    private static readonly Brush Gold = Frozen("#F2C744"), Leaf = Frozen("#8FA83A"), Off = Frozen("#1F302A");

    private readonly double[] _history = new double[Columns / 2 + 1];
    private double _target, _level;
    private long _moved, _started;
    private bool _running;

    /// <summary>True while text is being worked out, when a calm wave replaces the voice.</summary>
    public bool IsThinking { get; set; }

    public LevelMeter()
    {
        IsVisibleChanged += (_, _) => Run(IsVisible);
        _started = Environment.TickCount64;
    }

    protected override Size MeasureOverride(Size available) => new(Columns * (Cell + Gap) - Gap, Rows * (Cell + Gap) - Gap);

    // Speech sits in the upper half of the range, so the quiet end is cut off to make movement visible.
    public void SetLevel(float level) => _target = Math.Clamp((level - 0.25) / 0.5, 0, 1);

    public void Clear() { Array.Clear(_history); _target = _level = 0; InvalidateVisual(); }

    private void Run(bool run)
    {
        if (run == _running) return;
        _running = run;
        if (run) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Environment.TickCount64;
        if (now - _moved < 33) return;
        _moved = now;
        _level += (_target - _level) * 0.55;
        Array.Copy(_history, 0, _history, 1, _history.Length - 1);
        _history[0] = _level;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        var time = (Environment.TickCount64 - _started) / 1000.0;
        for (var x = 0; x < Columns; x++)
        {
            var fromMiddle = Math.Abs(x - Columns / 2);
            var level = IsThinking ? 0.35 + 0.3 * Math.Sin(time * 5 - x * 0.55) : 0.1 + 0.9 * _history[fromMiddle];
            level *= 1 - 0.45 * fromMiddle / (Columns / 2.0);
            for (var y = 0; y < Rows; y++)
            {
                var distance = Math.Abs(y - Rows / 2) / (Rows / 2.0 + 0.5);
                var density = Math.Clamp((level - distance) * 2.6 + 0.5, 0, 1);
                var lit = density > (Threshold[y % 4 * 4 + x % 4] + 0.5) / 16;
                context.DrawRectangle(!lit ? Off : distance < 0.35 ? Gold : Leaf, null, new Rect(x * (Cell + Gap), y * (Cell + Gap), Cell, Cell));
            }
        }
    }

    private static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
