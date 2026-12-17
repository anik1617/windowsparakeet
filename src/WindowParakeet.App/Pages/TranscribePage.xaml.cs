using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform.Audio;
using KeyGesture = WindowParakeet.Core.Dictation.KeyGesture;

namespace WindowParakeet.App.Pages;

public partial class TranscribePage : UserControl
{
    private sealed record Job(Guid Id, string Title, string Stage, double Fraction, bool IsUnknown);

    // Shared, so progress is still there after visiting another page.
    private static readonly Dictionary<Guid, JobProgress> Progress = [];
    private static CancellationTokenSource? _setup;
    private static double _setupFraction;

    private readonly AppServices _services;
    private readonly Action<Guid> _open;
    private readonly SpeechModel _model;

    public TranscribePage(AppServices services, Action<Guid> open)
    {
        (_services, _open) = (services, open);
        _model = ModelCatalog.Get(services.Settings.Current.SpeechModel);
        InitializeComponent();
        Ui.OfferPeople(People);

        var s = services.Settings.Current;
        var handsFree = s.HandsFreeKey.Length > 0 ? $", or press {KeyGesture.Display(s.HandsFreeKey)}," : "";
        DictationHint.Text = s.HoldToTalkKey.Length > 0
            ? $"Hold {KeyGesture.Display(s.HoldToTalkKey)} while you speak, and the text appears where your cursor is. " +
              $"Double-tap it{handsFree} to talk hands-free. Press Esc to cancel."
            : s.HandsFreeKey.Length > 0 ? $"Press {KeyGesture.Display(s.HandsFreeKey)} to start talking, and again to finish. Press Esc to cancel."
            : "Choose a dictation shortcut in Settings.";
        ShowSetup();
        this.RefreshOnChange(services, Refresh);
        Loaded += (_, _) =>
        {
            services.Transcription.Progress += OnProgress;
            services.Transcription.Finished += OnFinished;
            services.Meetings.StateChanged += OnMeetingChanged;
        };
        Unloaded += (_, _) =>
        {
            services.Transcription.Progress -= OnProgress;
            services.Transcription.Finished -= OnFinished;
            services.Meetings.StateChanged -= OnMeetingChanged;
        };
    }

    private void OnProgress(JobProgress p) => Dispatcher.BeginInvoke(() => { Progress[p.Id] = p; Refresh(); });
    private void OnMeetingChanged() => Dispatcher.BeginInvoke(Refresh);
    private void OnFinished(Transcript t) => Dispatcher.BeginInvoke(() =>
    {
        Progress.Remove(t.Id);
        Refresh();
        // Jump to the result when it is the only thing the user was waiting for.
        if (t.Status == TranscriptStatus.Completed && t.Kind != TranscriptKind.Meeting && Jobs.Items.Count == 0 && IsVisible) _open(t.Id);
    });

    private void Refresh()
    {
        var jobs = _services.Library.Transcripts().Where(t => t.Status == TranscriptStatus.Processing).Reverse().Select(t =>
        {
            var p = Progress.GetValueOrDefault(t.Id);
            return new Job(t.Id, t.Title, p?.Stage ?? "Waiting", p?.Fraction ?? 0, p?.Fraction is null && p?.Stage is not (null or "Waiting"));
        }).ToList();
        Jobs.ItemsSource = jobs;
        JobsTitle.Visibility = jobs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MeetingButton.Content = _services.Meetings.IsRecording ? "Stop and save" : "Start recording";
        MeetingButton.IsEnabled = _services.SpeechModelInstalled;
    }

    // ---- First download

    private void ShowSetup()
    {
        SetupCard.Visibility = _services.SpeechModelInstalled ? Visibility.Collapsed : Visibility.Visible;
        SetupText.Text = $"{_model.Name} turns speech into text on this PC, so your voice never leaves it. " +
            $"It is a {_model.Bytes / 1e6:F0} MB download from the sherpa-onnx project on GitHub.";
        SetupButton.Content = _setup is null ? "Download" : "Cancel";
        SetupProgress.Visibility = _setup is null ? Visibility.Collapsed : Visibility.Visible;
        SetupProgress.Value = _setupFraction;
        if (_setup is not null) FollowSetup();
    }

    /// <summary>Keeps this page in step with a download that was started from an earlier visit.</summary>
    private async void FollowSetup()
    {
        while (_setup is not null && IsInitialized)
        {
            SetupProgress.Value = _setupFraction;
            SetupStatus.Text = _setupFraction >= 0.999 ? "Unpacking..." : $"{_setupFraction:P0}";
            await Task.Delay(200);
        }
    }

    private async void OnSetup(object sender, RoutedEventArgs e)
    {
        if (_setup is not null) { _setup.Cancel(); return; }
        _setup = new CancellationTokenSource();
        _setupFraction = 0;
        ShowSetup();
        var message = "";
        try
        {
            await Task.Run(() => _services.Models.InstallAsync(_model, f => _setupFraction = f, _setup.Token));
            _ = App.Current.WarmUpAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { message = error.Message; }
        finally { _setup = null; }
        ShowSetup();
        Refresh();
        SetupStatus.Text = message;
    }

    // ---- Adding work

    private void AddFiles(IEnumerable<string> paths)
    {
        if (!_services.SpeechModelInstalled) { App.Current.ShowNotice("Download the speech model first."); return; }
        var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p).Order() : (IEnumerable<string>)[p]).ToList();
        var supported = files.Where(MediaFiles.IsSupported).ToList();
        foreach (var file in supported) _services.Transcription.AddFile(file, Ui.People(People));
        if (supported.Count < files.Count)
            App.Current.ShowNotice(supported.Count == 0 ? "Those are not audio or video files." : $"Skipped {files.Count - supported.Count} files that are not audio or video.");
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true, Filter = $"Audio and video|{string.Join(';', MediaFiles.Extensions.Select(x => "*" + x))}|All files|*.*",
        };
        if (dialog.ShowDialog() == true) AddFiles(dialog.FileNames);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) AddFiles(paths);
    }

    private void OnLinkChanged(object sender, TextChangedEventArgs e) => LinkButton.IsEnabled = MediaDownloader.IsLink(Link.Text);
    private void OnLinkKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && LinkButton.IsEnabled) OnLink(sender, e); }

    private void OnLink(object sender, RoutedEventArgs e)
    {
        if (!_services.SpeechModelInstalled) { App.Current.ShowNotice("Download the speech model first."); return; }
        _services.Transcription.AddUrl(Link.Text.Trim(), Ui.People(People));
        Link.Clear();
    }

    private void OnMeeting(object sender, RoutedEventArgs e) => App.Current.ToggleMeeting();
    private void OnCancelJob(object sender, RoutedEventArgs e) => _services.Transcription.Cancel((Guid)((Button)sender).Tag);
}
