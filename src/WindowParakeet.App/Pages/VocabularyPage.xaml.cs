using System.Windows;
using System.Windows.Controls;
using WindowParakeet.Core.Text;

namespace WindowParakeet.App.Pages;

public partial class VocabularyPage : UserControl
{
    /// <summary>One row. Item is a CustomWord or a TextSnippet.</summary>
    private sealed record Entry(object Item, string From, string To, bool Enabled)
    {
        public override string ToString() => $"{From}, {To}";
    }

    private readonly AppServices _services;

    public VocabularyPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        this.RefreshOnChange(services, Refresh);
    }

    private void Refresh()
    {
        Words.ItemsSource = _services.Library.Words().Select(w => new Entry(w, w.Word, string.IsNullOrWhiteSpace(w.Replacement) ? w.Word : w.Replacement, w.IsEnabled));
        var snippets = _services.Library.Snippets();
        Snippets.ItemsSource = snippets.Where(s => s.Action is null).Select(s => new Entry(s, s.Trigger, s.Expansion.ReplaceLineEndings(" ↵ "), s.IsEnabled));
        Actions.ItemsSource = snippets.Where(s => s.Action is not null).Select(s => new Entry(s, s.Trigger, "Enter", s.IsEnabled));
        ShowTry();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        switch ((string)((Button)sender).Tag)
        {
            case "word": EditWord(new CustomWord("")); break;
            case "snippet": EditSnippet(new TextSnippet("", "")); break;
            case "action": EditAction(new TextSnippet("", "", Action: KeyAction.Return)); break;
        }
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        switch (((Entry)((Button)sender).Tag).Item)
        {
            case CustomWord word: EditWord(word); break;
            case TextSnippet { Action: null } snippet: EditSnippet(snippet); break;
            case TextSnippet action: EditAction(action); break;
        }
    }

    private void EditWord(CustomWord word)
    {
        if (Ui.Ask("Word", "Save", ("When this is heard", word.Word), ("Write this (leave empty to only fix capitals)", word.Replacement ?? "")) is [var from, var to] && from.Trim().Length > 0)
            _services.Library.SaveWord(word with { Word = from.Trim(), Replacement = to.Trim().Length > 0 ? to.Trim() : null });
    }

    private void EditSnippet(TextSnippet snippet)
    {
        // "\n" stands for a new line, because the box only holds one.
        if (Ui.Ask("Snippet", "Save", ("When you say", snippet.Trigger), (@"Insert this (\n for a new line)", snippet.Expansion.Replace("\n", @"\n"))) is [var from, var to]
            && from.Trim().Length > 0 && to.Length > 0)
            _services.Library.SaveSnippet(snippet with { Trigger = from.Trim(), Expansion = to.Replace(@"\n", "\n") });
    }

    private void EditAction(TextSnippet snippet)
    {
        if (Ui.Ask("Voice Return", "Save", ("Press Enter when I finish with", snippet.Trigger.Length > 0 ? snippet.Trigger : "press return")) is [var phrase] && phrase.Trim().Length > 0)
            _services.Library.SaveSnippet(snippet with { Trigger = phrase.Trim() });
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        var enabled = ((CheckBox)sender).IsChecked == true;
        switch (((Entry)((CheckBox)sender).Tag).Item)
        {
            case CustomWord word: _services.Library.SaveWord(word with { IsEnabled = enabled }); break;
            case TextSnippet snippet: _services.Library.SaveSnippet(snippet with { IsEnabled = enabled }); break;
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var entry = (Entry)((Button)sender).Tag;
        if (!Ui.Confirm($"Delete \"{entry.From}\"?", "delete")) return;
        if (entry.Item is CustomWord word) _services.Library.DeleteWord(word.Id);
        else _services.Library.DeleteSnippet(((TextSnippet)entry.Item).Id);
    }

    private void OnTry(object sender, TextChangedEventArgs e) => ShowTry();

    private void ShowTry()
    {
        var s = _services.Settings.Current;
        var result = TextPipeline.Process(Try.Text, _services.Library.Words(), _services.Library.Snippets(), new TextPipelineOptions(s.InsertionStyle, s.SpokenPunctuation, s.RemoveUm));
        TryResult.Text = Try.Text.Length == 0 ? "Type something to see how it would be cleaned up."
            : result.Text + (result.PostPasteAction is not null ? "  [presses Enter]" : "");
    }
}
