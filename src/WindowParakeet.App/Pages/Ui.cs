using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace WindowParakeet.App.Pages;

internal static partial class Ui
{
    /// <summary>Runs <paramref name="refresh"/> shortly after the library changes, but only while the page is showing.</summary>
    public static void RefreshOnChange(this UserControl page, AppServices services, Action refresh)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) => { timer.Stop(); refresh(); };
        void Changed() => page.Dispatcher.BeginInvoke(() => { timer.Stop(); timer.Start(); });
        page.Loaded += (_, _) => { services.Library.Changed += Changed; refresh(); };
        page.Unloaded += (_, _) => { services.Library.Changed -= Changed; timer.Stop(); };
    }

    /// <summary>Fills a box with "Automatic" and 1 to 10. <see cref="People"/> reads it back.</summary>
    public static void OfferPeople(ComboBox box)
    {
        box.ItemsSource = Enumerable.Range(0, 11).Select(n => n == 0 ? "Automatic" : $"{n}").ToList();
        box.SelectedIndex = 0;
    }

    public static int? People(ComboBox box) => box.SelectedIndex > 0 ? box.SelectedIndex : null;

    public static bool Confirm(string question, string action) =>
        MessageBox.Show($"{question}\n\nPress OK to {action}.", "WindowParakeet", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel) == MessageBoxResult.OK;

    /// <summary>Asks for one or more short texts. Returns null when cancelled.</summary>
    public static string[]? Ask(string title, string action, params (string Label, string Value)[] fields)
    {
        var boxes = fields.Select(f => new TextBox { Text = f.Value, Margin = new Thickness(0, 4, 0, 12) }).ToArray();
        var panel = new StackPanel { Margin = new Thickness(22) };
        for (var i = 0; i < fields.Length; i++)
        {
            panel.Children.Add(new Label { Content = fields[i].Label, Target = boxes[i], Padding = new Thickness(0) });
            panel.Children.Add(boxes[i]);
        }
        var ok = new Button { Content = action, IsDefault = true, Style = (Style)Application.Current.FindResource("Primary") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
        var window = new Window
        {
            Title = title, Content = panel, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Application.Current.MainWindow, ShowInTaskbar = false,
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => { boxes[0].Focus(); boxes[0].SelectAll(); };
        return window.ShowDialog() == true ? boxes.Select(b => b.Text).ToArray() : null;
    }

    public static string When(DateTimeOffset time)
    {
        var day = time.LocalDateTime.Date;
        var clock = time.LocalDateTime.ToString("t", CultureInfo.CurrentCulture);
        if (day == DateTime.Today) return $"Today, {clock}";
        if (day == DateTime.Today.AddDays(-1)) return $"Yesterday, {clock}";
        return time.LocalDateTime.ToString(day.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture) + $", {clock}";
    }

    /// <summary>Shows the Markdown that AI answers use: headings, lists, bold, italics and code.</summary>
    public static FlowDocument Markdown(string text)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0), FontSize = 14, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI") };
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.Trim() is "---" or "***") continue;
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
            if (HeadingLine().Match(line) is { Success: true } heading)
            {
                paragraph.FontSize = heading.Groups[1].Length switch { 1 => 20, 2 => 17, _ => 15 };
                paragraph.FontWeight = FontWeights.SemiBold;
                paragraph.Margin = new Thickness(0, 8, 0, 6);
                line = heading.Groups[2].Value;
            }
            else if (ListLine().Match(line) is { Success: true } item)
            {
                var indent = 18 + item.Groups[1].Length * 8;
                paragraph.Margin = new Thickness(indent, 0, 0, 4);
                paragraph.TextIndent = -16;
                line = (item.Groups[2].Value is "-" or "*" or "+" ? "•" : item.Groups[2].Value) + "  " + item.Groups[3].Value;
            }
            AddInlines(paragraph, line);
            document.Blocks.Add(paragraph);
        }
        return document;
    }

    private static void AddInlines(Paragraph paragraph, string line)
    {
        var at = 0;
        foreach (Match match in InlineStyle().Matches(line))
        {
            paragraph.Inlines.Add(new Run(line[at..match.Index]));
            paragraph.Inlines.Add(match switch
            {
                { Groups: var g } when g[1].Success => new Bold(new Run(g[1].Value)),
                { Groups: var g } when g[2].Success => new Italic(new Run(g[2].Value)),
                var m => new Run(m.Groups[3].Value) { FontFamily = new FontFamily("Cascadia Mono, Consolas") },
            });
            at = match.Index + match.Length;
        }
        paragraph.Inlines.Add(new Run(line[at..]));
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")] private static partial Regex HeadingLine();
    [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")] private static partial Regex ListLine();
    [GeneratedRegex(@"\*\*(.+?)\*\*|(?<![\w*])\*(?!\s)(.+?)\*(?![\w*])|`([^`]+)`")] private static partial Regex InlineStyle();
}
