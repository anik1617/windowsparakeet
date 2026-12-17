using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Text;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform;

namespace WindowParakeet.App.Pages;

public partial class TranscriptPage : UserControl
{
    private sealed class Paragraph(Segment segment, string? speaker, Brush color) : INotifyPropertyChanged
    {
        private bool _isPlaying;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string? Speaker => speaker;
        public string? SpeakerId => segment.Speaker;
        public Visibility SpeakerVisibility => speaker is null ? Visibility.Collapsed : Visibility.Visible;
        public Brush Color => color;
        public double Start => segment.Start;
        public string Clock => Exporter.Clock(segment.Start);
        public string Text => segment.Text;
        public bool IsPlaying
        {
            get => _isPlaying;
            set { if (_isPlaying == value) return; _isPlaying = value; PropertyChanged?.Invoke(this, new(nameof(IsPlaying))); }
        }
        public override string ToString() => $"{speaker} {Text}";
    }

    private static readonly Brush[] SpeakerColors = new[] { "#3382D6", "#B854A3", "#299975", "#D1851F", "#CC4747", "#668F3D" }
        .Select(c => { var b = (Brush)new BrushConverter().ConvertFromString(c)!; b.Freeze(); return b; }).ToArray();

    private readonly AppServices _services;
    private readonly Guid _id;
    private readonly Action _back;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly CancellationTokenSource _closed = new();
    // Do not set ScrubbingEnabled: with it, a file that is not played at once never finishes opening.
    private readonly MediaPlayer _player = new();
    private Transcript _transcript;
    private List<Paragraph> _paragraphs = [];
    private bool _playing, _moving, _findingSpeakers;

    public TranscriptPage(AppServices services, Guid id, Action back)
    {
        (_services, _id, _back) = (services, id, back);
        _transcript = services.Library.Transcript(id)!;
        InitializeComponent();
        Prompts.ItemsSource = services.Library.Prompts(PromptCategory.Result);
        Prompts.SelectedIndex = 0;
        Notes.Text = _transcript.Notes;
        ShowTranscript();
        _player.MediaOpened += OnOpened;
        _player.MediaEnded += OnEnded;
        _player.MediaFailed += OnPlayerFailed;
        OpenPlayer();
        _clock.Tick += (_, _) => FollowPlayer();
        this.RefreshOnChange(services, Refresh);
        Unloaded += (_, _) => { SaveNotes(); _clock.Stop(); _player.Close(); _closed.Cancel(); };
    }

    private void Refresh()
    {
        if (_services.Library.Transcript(_id) is not { } latest) { _back(); return; }
        var textChanged = latest.Text != _transcript.Text || latest.Status != _transcript.Status || !latest.Words.SequenceEqual(_transcript.Words)
            || !latest.SpeakerNames.OrderBy(p => p.Key).SequenceEqual(_transcript.SpeakerNames.OrderBy(p => p.Key));
        _transcript = latest;
        if (textChanged) ShowTranscript();
        ShowHeader();
        ShowResults();
        ShowChat();
    }

    private void ShowHeader()
    {
        ShowPeopleMenu();
        if (!TitleBox.IsKeyboardFocused) TitleBox.Text = _transcript.Title;
        Details.Text = Exporter.Describe(_transcript);
        Favorite.Content = _transcript.IsFavorite ? "" : "";
        Problem.Visibility = _transcript.Status == TranscriptStatus.Failed ? Visibility.Visible : Visibility.Collapsed;
        ProblemText.Text = $"This was not transcribed: {_transcript.Error}";
    }

    private void ShowTranscript()
    {
        var speakers = new List<string>();
        Brush ColorOf(string? id)
        {
            if (id is null) return SpeakerColors[0];
            if (!speakers.Contains(id)) speakers.Add(id);
            return SpeakerColors[speakers.IndexOf(id) % SpeakerColors.Length];
        }
        _paragraphs = Segments.Paragraphs(_transcript.Words)
            .Select(s => new Paragraph(s, s.Speaker is { } id ? _transcript.SpeakerName(id) : null, ColorOf(s.Speaker))).ToList();
        Paragraphs.ItemsSource = _paragraphs;
        ShowHeader();
    }

    // ---- Playback

    private void OpenPlayer()
    {
        var path = _transcript.PlayablePath;
        PlayerCard.Visibility = File.Exists(path) ? Visibility.Visible : Visibility.Collapsed;
        if (!File.Exists(path)) return;
        _player.Open(new Uri(path));
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (_player.NaturalDuration.HasTimeSpan) Seek.Maximum = _player.NaturalDuration.TimeSpan.TotalSeconds;
        if (_player.HasVideo)
        {
            Video.Height = Video.Width * _player.NaturalVideoHeight / _player.NaturalVideoWidth;
            Video.Fill = new DrawingBrush(new VideoDrawing { Player = _player, Rect = new Rect(0, 0, Video.Width, Video.Height) });
            Video.Visibility = Visibility.Visible;
        }
        ShowTime();
    }

    private void OnPlayerFailed(object? sender, ExceptionEventArgs e) => PlayerCard.Visibility = Visibility.Collapsed;
    private void OnEnded(object? sender, EventArgs e) { SetPlaying(false); _player.Position = TimeSpan.Zero; FollowPlayer(); }
    private void OnPlay(object sender, RoutedEventArgs e) => SetPlaying(!_playing);

    private void SetPlaying(bool playing)
    {
        _playing = playing;
        Play.Content = playing ? "" : "";
        if (playing) { _player.Play(); _player.SpeedRatio = SelectedSpeed; _clock.Start(); }
        else { _player.Pause(); _clock.Stop(); }
    }

    private double SelectedSpeed => double.Parse((string)((ComboBoxItem)Speed.SelectedItem).Tag, CultureInfo.InvariantCulture);
    private void OnSpeed(object sender, SelectionChangedEventArgs e) { if (IsInitialized) _player.SpeedRatio = SelectedSpeed; }

    private void FollowPlayer()
    {
        _moving = true;
        Seek.Value = _player.Position.TotalSeconds;
        _moving = false;
        ShowTime();
        var now = _player.Position.TotalSeconds;
        var current = _paragraphs.LastOrDefault(p => p.Start <= now + 0.1);
        foreach (var p in _paragraphs) p.IsPlaying = _playing && p == current;
    }

    private void ShowTime() => Time.Text = $"{Exporter.Clock(_player.Position.TotalSeconds)} / {Exporter.Clock(Seek.Maximum)}";

    private void OnSeek(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_moving || !IsInitialized) return;
        _player.Position = TimeSpan.FromSeconds(e.NewValue);
        ShowTime();
    }

    private void OnJump(object sender, RoutedEventArgs e)
    {
        if (PlayerCard.Visibility != Visibility.Visible) return;
        _player.Position = TimeSpan.FromSeconds((double)((Button)sender).Tag);
        SetPlaying(true);
    }

    // ---- Header actions

    private void OnBack(object sender, RoutedEventArgs e) => _back();
    private void OnFavorite(object sender, RoutedEventArgs e) => _services.Library.SetFavorite(_id, !_transcript.IsFavorite);
    private void OnTitleKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Tabs.Focus(); }
    private void OnNotes(object sender, RoutedEventArgs e) => SaveNotes();

    private void OnTitle(object sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text.Trim();
        if (title.Length == 0) TitleBox.Text = _transcript.Title;
        else if (title != _transcript.Title) _services.Library.SetTitle(_id, title);
    }

    private void SaveNotes()
    {
        if (Notes.Text == _transcript.Notes) return;
        _transcript = _transcript with { Notes = Notes.Text };
        _services.Library.SetNotes(_id, Notes.Text);
    }

    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        await _services.Inserter.CopyAsync(Exporter.ToText(_transcript));
        App.Current.ShowNotice("Transcript copied.");
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu!.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var format = (string)((MenuItem)sender).Tag;
        var dialog = new SaveFileDialog { FileName = Exporter.FileName(_transcript.Title), DefaultExt = format, Filter = $"{format.ToUpperInvariant()} file|*.{format}" };
        if (dialog.ShowDialog() != true) return;
        SaveNotes();
        var results = _services.Library.Results(_id);
        try
        {
            switch (format)
            {
                case "txt": File.WriteAllText(dialog.FileName, Exporter.ToText(_transcript)); break;
                case "md": File.WriteAllText(dialog.FileName, Exporter.ToMarkdown(_transcript, results)); break;
                case "docx": File.WriteAllBytes(dialog.FileName, Exporter.ToDocx(_transcript, results)); break;
                case "pdf": PdfExporter.Save(_transcript, results, dialog.FileName); break;
                case "srt": File.WriteAllText(dialog.FileName, Exporter.ToSrt(_transcript)); break;
                case "vtt": File.WriteAllText(dialog.FileName, Exporter.ToVtt(_transcript)); break;
                case "json": File.WriteAllText(dialog.FileName, Exporter.ToJson(_transcript, results)); break;
            }
            App.Current.ShowNotice($"Saved {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            App.Current.ShowNotice($"Could not save the file. It may be open in another app. ({error.Message})");
        }
    }

    private void OnSpeaker(object sender, RoutedEventArgs e)
    {
        var id = (string)((Button)sender).Tag;
        if (Ui.Ask("Rename speaker", "Rename", ("Name", _transcript.SpeakerName(id))) is not [var name]) return;
        var names = new Dictionary<string, string>(_transcript.SpeakerNames);
        if (name.Trim().Length == 0) names.Remove(id); else names[id] = name.Trim();
        _services.Library.SetSpeakerNames(_id, names);
    }

    private void ShowPeopleMenu()
    {
        PeopleMenu.Header = _transcript.Kind == TranscriptKind.Meeting ? "How many other people" : "How many people";
        PeopleMenu.IsEnabled = _transcript.Status == TranscriptStatus.Completed && _transcript.Words.Count > 0 && !_findingSpeakers;
        PeopleMenu.Items.Clear();
        foreach (var count in Enumerable.Range(0, 11).Select(n => n == 0 ? (int?)null : n))
        {
            var item = new MenuItem { Header = count?.ToString(CultureInfo.CurrentCulture) ?? "Automatic", IsChecked = _transcript.SpeakerCount == count };
            item.Click += (_, _) => FindSpeakers(count);
            PeopleMenu.Items.Add(item);
        }
    }

    private async void FindSpeakers(int? count)
    {
        if (_transcript.SpeakerNames.Count > 0 && !Ui.Confirm("Splitting the speakers again clears the names you gave them.", "continue")) return;
        _findingSpeakers = true;
        ShowPeopleMenu();
        App.Current.ShowNotice("Finding the speakers again...");
        try
        {
            await _services.Transcription.RedetectSpeakersAsync(_id, count, _closed.Token);
            App.Current.ShowNotice("Speakers updated.");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { App.Current.ShowNotice(error.Message); }
        _findingSpeakers = false;
        ShowPeopleMenu();
    }

    private void OnReplace(object sender, RoutedEventArgs e)
    {
        if (Ui.Ask("Find and replace", "Replace all", ("Find", ""), ("Replace with", "")) is not [var find, var replace] || find.Trim().Length == 0) return;
        var (words, count) = TranscriptEditor.Replace(_transcript.Words, find, replace);
        if (count > 0) _services.Library.SetEditedText(_id, string.Join(' ', words.Select(w => w.Text)), words);
        App.Current.ShowNotice(count == 0 ? "No matches found." : $"Replaced {count}.");
    }

    private void OnRetry(object sender, RoutedEventArgs e)
    {
        if (_transcript.Text.Length > 0 && !Ui.Confirm("Transcribing again replaces the current text, including your corrections.", "continue")) return;
        _services.Transcription.Retry(_id);
        ((MainWindow)Window.GetWindow(this)).ShowSection("Transcribe");
    }

    private void OnShowFile(object sender, RoutedEventArgs e)
    {
        var path = _transcript.PlayablePath;
        if (File.Exists(path) || Directory.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
        else App.Current.ShowNotice("The file has been moved or deleted.");
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var managed = ManagedFiles();
        var question = $"Delete \"{_transcript.Title}\", with its summaries, chat and notes?" +
            (managed is not null ? "\nThe recording made by WindowParakeet is deleted too." : "\nYour original file is not touched.") + "\nThis cannot be undone.";
        if (!Ui.Confirm(question, "delete")) return;
        _player.Close();
        Notes.Text = _transcript.Notes;
        _services.Library.DeleteTranscript(_id);
        try
        {
            if (Directory.Exists(managed)) Directory.Delete(managed, true);
            else if (File.Exists(managed)) File.Delete(managed);
        }
        catch (IOException) { App.Current.ShowNotice("The transcript was deleted, but its audio is still in use and was left behind."); }
        _back();
    }

    /// <summary>The audio this app created, or null when the transcript came from the user's own file.</summary>
    private string? ManagedFiles() => _transcript.Kind switch
    {
        TranscriptKind.Meeting => _transcript.SourcePath,
        TranscriptKind.Url => _transcript.AudioPath,
        _ => null,
    };

    // ---- AI

    private bool AiReady()
    {
        if (_services.Ai.IsConfigured) return true;
        App.Current.ShowNotice("Choose an AI provider in Settings first.");
        return false;
    }

    private static Border AnswerCard(UIElement content, string? title = null, Button? action = null)
    {
        var panel = new DockPanel();
        if (title is not null)
        {
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (action is not null) { DockPanel.SetDock(action, Dock.Right); header.Children.Add(action); }
            header.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("Heading"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
        }
        panel.Children.Add(content);
        return new Border { Style = (Style)Application.Current.FindResource("Card"), Padding = new Thickness(16, 12, 16, 8), Child = panel };
    }

    private static RichTextBox Rich(string markdown) => new()
    {
        IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
        Document = Ui.Markdown(markdown),
    };

    private void ShowResults()
    {
        if (!RunPrompt.IsEnabled) return; // an answer is streaming in
        Results.Children.Clear();
        foreach (var result in Enumerable.Reverse(_services.Library.Results(_id)))
        {
            var delete = new Button { Content = "", Style = (Style)FindResource("IconButton"), ToolTip = "Delete" };
            System.Windows.Automation.AutomationProperties.SetName(delete, $"Delete {result.PromptName}");
            delete.Click += (_, _) => { if (Ui.Confirm($"Delete this \"{result.PromptName}\"?", "delete")) _services.Library.DeleteResult(result.Id); };
            Results.Children.Add(AnswerCard(Rich(result.Content), $"{result.PromptName}", delete));
        }
        if (Results.Children.Count == 0)
            Results.Children.Add(new TextBlock { Text = "Choose a prompt and press Run.", Style = (Style)FindResource("Muted") });
    }

    private async void OnRunPrompt(object sender, RoutedEventArgs e)
    {
        if (Prompts.SelectedItem is not Prompt prompt || !AiReady()) return;
        SaveNotes();
        var live = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, Text = "Thinking..." };
        Results.Children.Insert(0, AnswerCard(live, prompt.Name));
        await WorkAsync(RunPrompt, ct => _services.Ai.RunPromptAsync(_transcript, prompt, text => Dispatcher.BeginInvoke(() => live.Text = text), ct));
        ShowResults();
    }

    private void ShowChat()
    {
        if (!SendQuestion.IsEnabled) return;
        Chat.Children.Clear();
        foreach (var message in _services.Library.Chat(_id)) Chat.Children.Add(Bubble(message.Role == "user", message.Content));
        if (Chat.Children.Count == 0)
            Chat.Children.Add(new TextBlock { Text = "Ask anything about this transcript.", Style = (Style)FindResource("Muted") });
        ChatScroll.ScrollToEnd();
    }

    private static Border Bubble(bool isUser, string text)
    {
        if (!isUser) return AnswerCard(Rich(text));
        var card = AnswerCard(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
        card.HorizontalAlignment = HorizontalAlignment.Right;
        card.MaxWidth = 520;
        return card;
    }

    private void OnQuestionKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnAsk(sender, e); }

    private async void OnAsk(object sender, RoutedEventArgs e)
    {
        var question = Question.Text.Trim();
        if (question.Length == 0 || !SendQuestion.IsEnabled || !AiReady()) return;
        SaveNotes();
        Question.Clear();
        if (_services.Library.Chat(_id).Count == 0) Chat.Children.Clear();
        var live = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, Text = "Thinking..." };
        Chat.Children.Add(Bubble(true, question));
        Chat.Children.Add(AnswerCard(live));
        ChatScroll.ScrollToEnd();
        if (!await WorkAsync(SendQuestion, ct => _services.Ai.AskAsync(_transcript, question,
                text => Dispatcher.BeginInvoke(() => { live.Text = text; ChatScroll.ScrollToEnd(); }), ct))) Question.Text = question;
        ShowChat();
    }

    private void OnClearChat(object sender, RoutedEventArgs e)
    {
        if (_services.Library.Chat(_id).Count > 0 && Ui.Confirm("Clear this conversation?", "clear")) _services.Library.ClearChat(_id);
    }

    /// <summary>Runs an AI request with its button disabled. Leaving the page cancels it. Returns whether it worked.</summary>
    private async Task<bool> WorkAsync(Button button, Func<CancellationToken, Task> work)
    {
        button.IsEnabled = false;
        try { await work(_closed.Token); return true; }
        catch (OperationCanceledException) { return false; }
        catch (Exception e) { App.Current.ShowNotice(e.Message); return false; }
        finally { button.IsEnabled = true; }
    }
}
