using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WindowParakeet.App.Pages;

/// <summary>Grey example text inside an empty text box, which WPF does not offer by itself.</summary>
public static class Hint
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Hint), new PropertyMetadata(null, OnChanged));

    public static string? GetText(DependencyObject box) => (string?)box.GetValue(TextProperty);
    public static void SetText(DependencyObject box, string? value) => box.SetValue(TextProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box || e.OldValue is not null) return;
        box.Loaded += (_, _) =>
        {
            if (AdornerLayer.GetAdornerLayer(box) is not { } layer || layer.GetAdorners(box) is { Length: > 0 }) return;
            var hint = new HintAdorner(box);
            layer.Add(hint);
            box.TextChanged += (_, _) => hint.InvalidateVisual();
            box.IsVisibleChanged += (_, _) => hint.InvalidateVisual();
        };
    }

    private sealed class HintAdorner : Adorner
    {
        private readonly TextBox _box;
        public HintAdorner(TextBox box) : base(box) { _box = box; IsHitTestVisible = false; Opacity = 0.5; }

        protected override void OnRender(DrawingContext context)
        {
            if (_box.Text.Length > 0 || !_box.IsVisible) return;
            var text = new FormattedText(GetText(_box), System.Globalization.CultureInfo.CurrentCulture, _box.FlowDirection,
                new Typeface(_box.FontFamily, _box.FontStyle, _box.FontWeight, _box.FontStretch), _box.FontSize, _box.Foreground,
                VisualTreeHelper.GetDpi(_box).PixelsPerDip) { MaxTextWidth = Math.Max(1, _box.ActualWidth - 24), MaxLineCount = 1 };
            context.DrawText(text, new Point(12, (_box.ActualHeight - text.Height) / 2));
        }
    }
}
