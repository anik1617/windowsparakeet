using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using WindowParakeet.App.Pages;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Meetings;

namespace WindowParakeet.App;

/// <summary>The panel that stays on top while a meeting is recorded.</summary>
public partial class MeetingWindow : Window
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly LiveTranscript _live;
    private readonly CancellationTokenSource _closed = new();
    private readonly Dictionary<int, TextBlock> _shown = [];
    private bool _finished, _asking;

    public MeetingWindow(AppServices services)
    {
        _services = services;
        _live = services.Meetings.Live!;
        InitializeComponent();
        Ui.OfferPeople(People);
        MeetingTitle.Text = $"Meeting, {services.Meetings.StartedAt:d MMM HH:mm}";
        MicPanel.Visibility = services.Settings.Current.RecordMicrophone ? Visibility.Visible : Visibility.Collapsed;
        SystemPanel.Visibility = services.Settings.Current.RecordSystemAudio ? Visibility.Visible : Visibility.Collapsed;
        foreach (var quick in BuiltInPrompts.Quick.Take(6))
        {
            var button = new Button { Content = quick.Label, Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
            button.Click += (_, _) => Ask(quick.Prompt);
            Quick.Children.Add(button);
        }

        Left = SystemParameters.WorkArea.Right - Width - 24;
        Top = SystemParameters.WorkArea.Top + 24;
        services.Meetings.Level += OnLevel;
        _live.LineChanged += OnLine;
        _timer.Tick += (_, _) => ShowClock();
        _timer.Start();
        ShowClock();
        Closed += (_, _) => { _timer.Stop(); services.Meetings.Level -= OnLevel; _live.LineChanged -= OnLine; _closed.Cancel(); };
    }

    private void ShowClock()
    {
        var paused = _services.Meetings.IsPaused;
        Clock.Text = Exporter.Clock(_services.Meetings.Elapsed.TotalSeconds) + (paused ? " paused" : "");
        Dot.Opacity = paused ? 0.3 : 1;
        Pause.Content = paused ? "Resume" : "Pause";
    }

    private void OnLevel(MeetingSource source, float level) => Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        (source == MeetingSource.Microphone ? MicLevel : SystemLevel).Value = Math.Clamp((level - 0.2) / 0.6, 0, 1));

    private void OnLine(LiveLine line) => Dispatcher.BeginInvoke(() =>
    {
        LiveHint.Visibility = Visibility.Collapsed;
        var follow = LiveScroll.VerticalOffset >= LiveScroll.ScrollableHeight - 30;
        if (!_shown.TryGetValue(line.Id, out var block))
        {
            block = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 8) };
            block.Inlines.Add(new Run($"{line.Speaker}  ") { FontWeight = FontWeights.SemiBold });
            block.Inlines.Add(new Run());
            _shown[line.Id] = block;
            Live.Children.Add(block);
        }
        ((Run)block.Inlines.LastInline).Text = line.Text;
        block.Opacity = line.IsFinal ? 1 : 0.65; // still being heard, so it may change
        if (line.Text.Length == 0) { Live.Children.Remove(block); _shown.Remove(line.Id); }
        if (follow) LiveScroll.ScrollToEnd();
    });

    private void OnPause(object sender, RoutedEventArgs e) { _services.Meetings.TogglePause(); ShowClock(); }
    private void OnStop(object sender, RoutedEventArgs e) => StopAndSave();

    public void StopAndSave()
    {
        if (_finished) return;
        _finished = true;
        _services.Transcription.Add(_services.Meetings.Stop(MeetingTitle.Text, Notes.Text, Ui.People(People)));
        App.Current.ShowNotice("Meeting saved. The transcript is on its way.");
        Close();
    }

    private void OnDiscard(object sender, RoutedEventArgs e)
    {
        if (!Ui.Confirm("Discard this recording and your notes? This cannot be undone.", "discard") || _finished) return;
        _finished = true;
        _services.Meetings.Discard();
        Close();
    }

    private void OnQuestionKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Question.Text.Trim().Length == 0) return;
        Ask(Question.Text.Trim());
        Question.Clear();
    }

    private async void Ask(string question)
    {
        if (_asking) return;
        if (!_services.Ai.IsConfigured) { Answer.Document = Ui.Markdown("Choose an AI provider in Settings first."); return; }
        if (_live.Lines.Count == 0) { Answer.Document = Ui.Markdown("Nothing has been transcribed yet. Try again in a few seconds."); return; }
        _asking = true;
        Answer.Document = Ui.Markdown("Thinking...");
        try
        {
            var text = await _services.Ai.AskLiveAsync(_live.Text, Notes.Text, question, null, _closed.Token);
            Answer.Document = Ui.Markdown(text);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Answer.Document = Ui.Markdown(e.Message); }
        finally { _asking = false; }
    }

    /// <summary>Closing the window must never lose a meeting, so it offers to stop and save.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            e.Cancel = true;
            if (Ui.Confirm("The meeting is still recording.", "stop and save it")) Dispatcher.BeginInvoke(StopAndSave);
        }
        base.OnClosing(e);
    }
}
