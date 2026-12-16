using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;

namespace WindowParakeet.App.Pages;

public partial class LibraryPage : UserControl
{
    private sealed record Row(Guid Id, string Title, string Preview, string When, string Length, string Glyph)
    {
        public override string ToString() => $"{Title}, {When}";
    }

    private readonly AppServices _services;
    private readonly TranscriptKind? _only;
    private readonly Action<Guid> _open;

    public LibraryPage(AppServices services, TranscriptKind? only, Action<Guid> open)
    {
        (_services, _only, _open) = (services, only, open);
        InitializeComponent();
        Heading.Text = only == TranscriptKind.Meeting ? "Meetings" : "Library";
        if (only is not null) Filter.Visibility = Visibility.Collapsed;
        this.RefreshOnChange(services, Refresh);
        Loaded += (_, _) => Search.Focus();
    }

    private void Refresh()
    {
        if (!IsInitialized) return;
        var kind = _only ?? Filter.SelectedIndex switch { 2 => TranscriptKind.File, 3 => TranscriptKind.Url, 4 => TranscriptKind.Meeting, _ => (TranscriptKind?)null };
        var rows = _services.Library.Transcripts(Search.Text, kind, Filter.SelectedIndex == 1).Select(t => new Row(
            t.Id, (t.IsFavorite ? "★ " : "") + t.Title,
            t.Status switch
            {
                TranscriptStatus.Processing => "Transcribing...",
                TranscriptStatus.Failed => $"Not transcribed: {t.Error}",
                _ => t.Text.Length > 200 ? t.Text[..200] : t.Text.Length > 0 ? t.Text : "No speech found",
            },
            Ui.When(t.CreatedAt), t.DurationSeconds > 0 ? Exporter.Clock(t.DurationSeconds) : "",
            t.Kind switch { TranscriptKind.Meeting => "", TranscriptKind.Url => "", _ => "" })).ToList();

        var selected = (List.SelectedItem as Row)?.Id;
        List.ItemsSource = rows;
        List.SelectedItem = rows.FirstOrDefault(r => r.Id == selected);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = Search.Text.Trim().Length > 0 ? "Nothing matches that search."
            : _only == TranscriptKind.Meeting ? $"Meetings you record appear here.\nPress {Core.Dictation.KeyGesture.Display(_services.Settings.Current.MeetingKey)} to start one."
            : "Transcripts appear here.";
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Refresh();
    private void OnFilter(object sender, SelectionChangedEventArgs e) => Refresh();
    private void OnListKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OpenSelected(); }

    private void OnListClick(object sender, MouseButtonEventArgs e)
    {
        // Only clicks on a row count, not on the scroll bar or the empty space below.
        for (var at = e.OriginalSource as DependencyObject; at is not null and not System.Windows.Documents.Run; at = VisualTreeHelper.GetParent(at))
            if (at is ListBoxItem) { OpenSelected(); return; }
    }

    private void OpenSelected() { if (List.SelectedItem is Row row) _open(row.Id); }
}
