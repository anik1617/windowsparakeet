using System.Windows;
using System.Windows.Controls;

namespace WindowParakeet.App.Pages;

public partial class DictationsPage : UserControl
{
    private sealed record Row(Guid Id, string Text, string Details)
    {
        public override string ToString() => Text;
    }

    private readonly AppServices _services;

    public DictationsPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        this.RefreshOnChange(services, Refresh);
    }

    private void Refresh()
    {
        var rows = _services.Library.Dictations(Search.Text)
            .Select(d => new Row(d.Id, d.Text, $"{Ui.When(d.CreatedAt)} · {d.WordCount} words{(d.App is { } app ? $" · {app}" : "")}")).ToList();
        List.ItemsSource = rows;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = Search.Text.Trim().Length > 0 ? "Nothing matches that search."
            : _services.Settings.Current.KeepDictationHistory ? "What you dictate appears here."
            : "Dictation history is off. You can turn it on in Settings.";

        var stats = _services.Library.Stats();
        var streak = stats.StreakDays(DateOnly.FromDateTime(DateTime.Now));
        Stats.Children.Clear();
        AddStat($"{stats.Words:N0}", "words");
        AddStat($"{stats.WordsPerMinute:N0}", "words a minute");
        AddStat($"{stats.Count:N0}", "dictations");
        AddStat($"{streak}", streak == 1 ? "day in a row" : "days in a row");
    }

    private void AddStat(string value, string label) => Stats.Children.Add(new Border
    {
        Style = (Style)FindResource("Card"), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 12, 0),
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = value, FontSize = 22, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = label, Style = (Style)FindResource("Muted") },
            },
        },
    });

    private void OnSearch(object sender, TextChangedEventArgs e) => Refresh();

    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        await _services.Inserter.CopyAsync(((Row)((Button)sender).Tag).Text);
        App.Current.ShowNotice("Copied.");
    }

    private void OnDelete(object sender, RoutedEventArgs e) => _services.Library.DeleteDictation(((Row)((Button)sender).Tag).Id);

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (Ui.Confirm("Delete all dictation history? Your totals are kept. This cannot be undone.", "delete it")) _services.Library.ClearDictations();
    }
}
