using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform.Audio;

namespace WindowParakeet.App.Web;

/// <summary>
/// Everything the interface can ask for, and the events it hears about. Requests run on the window's thread.
/// Only the methods listed here exist, so the page cannot reach anything else on the PC.
/// </summary>
internal sealed partial class Api : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private delegate Task<object?> Handler(AppView view, JsonElement args, IReadOnlyList<string> files);

    private readonly App _app;
    private readonly AppServices _services;
    private readonly List<AppView> _views = [];
    private readonly Dictionary<string, Handler> _handlers = [];
    private readonly Dictionary<string, CancellationTokenSource> _streams = [];
    private readonly Dictionary<Guid, JobProgress> _progress = [];
    private readonly Dictionary<string, (CancellationTokenSource Stop, double Fraction)> _downloads = [];
    private DictationState _dictation;

    public Api(App app)
    {
        (_app, _services) = (app, app.Services);
        AddLibrary();
        AddSettings();
        AddMeeting();
        On("state", State);
        On("jobs", Jobs);
        Do<TextArgs>("notice", a => _app.ShowNotice(a.Text ?? ""));
        Do<IdArgs>("job.cancel", a => _services.Transcription.Cancel(a.Id));
        Do<StreamArgs>("stream.cancel", a => { if (_streams.TryGetValue(a.Stream, out var stream)) stream.Cancel(); });
        Do<PeopleArgs>("files.browse", a => Browse(a.People));
        _handlers["files.add"] = (_, args, files) => { AddFiles(files, args.Deserialize<PeopleArgs>(Json)!.People); return Task.FromResult<object?>(null); };
        Do<LinkArgs>("link.add", a =>
        {
            RequireModel();
            if (!MediaDownloader.IsLink(a.Url)) throw new InvalidOperationException("That is not a web link.");
            _services.Transcription.AddUrl(a.Url.Trim(), a.People);
        });

        _services.Library.Changed += () => Broadcast("library");
        _services.Settings.Changed += _ => Broadcast("state");
        _services.Transcription.Progress += p => OnUi(() => { _progress[p.Id] = p; Broadcast("progress", p); });
        _services.Transcription.Finished += t => OnUi(() => { _progress.Remove(t.Id); Broadcast("finished", new { t.Id, t.Kind, t.Status }); });
        _services.Meetings.StateChanged += () => Broadcast("state");
        _services.Meetings.Level += (source, level) => Broadcast("meetingLevel", new { source, level });
        _services.Microphone.Level += level => Broadcast("level", level);
        _services.Dictation.StateChanged += state => OnUi(() => { _dictation = state; Broadcast("dictation", state); });
    }

    /// <summary>True while an answer is being written, so the window must not go away yet.</summary>
    public bool IsBusy => _streams.Count > 0;

    // ---- Requests

    private void On(string name, Func<object?> handle) => _handlers[name] = (_, _, _) => Task.FromResult(handle());
    private void Do<T>(string name, Action<T> handle) => _handlers[name] = (_, args, _) => { handle(args.Deserialize<T>(Json)!); return Task.FromResult<object?>(null); };
    private void Ask<T>(string name, Func<T, object?> handle) => _handlers[name] = (_, args, _) => Task.FromResult(handle(args.Deserialize<T>(Json)!));
    private void AskAsync<T>(string name, Func<T, AppView, Task<object?>> handle) => _handlers[name] = (view, args, _) => handle(args.Deserialize<T>(Json)!, view);

    public Task<object?> CallAsync(AppView view, string method, JsonElement args, IReadOnlyList<string> files) =>
        _handlers.TryGetValue(method, out var handler) ? handler(view, args, files) : throw new InvalidOperationException($"Unknown request \"{method}\".");

    /// <summary>Runs an AI request and sends its text to the page as it grows. Closing the page or pressing Stop cancels it.</summary>
    private async Task<object?> StreamAsync(AppView view, string stream, Func<Action<string>, CancellationToken, Task> work)
    {
        if (!_services.Ai.IsConfigured) throw new InvalidOperationException("Choose an AI provider in Settings first.");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(view.Closed);
        _streams[stream] = stop;
        try { await work(text => OnUi(() => view.Send("text", new { stream, text })), stop.Token); }
        finally { _streams.Remove(stream); }
        return null;
    }

    // ---- Events

    public void Attach(AppView view) => _views.Add(view);
    public void Detach(AppView view) => _views.Remove(view);

    public void Broadcast(string name, object? data = null) => OnUi(() => { foreach (var view in _views.ToList()) view.Send(name, data); });

    private void OnUi(Action action)
    {
        if (_app.Dispatcher.CheckAccess()) action();
        else _app.Dispatcher.BeginInvoke(action);
    }

    // ---- Home

    private object State()
    {
        var s = _services.Settings.Current;
        return new
        {
            HasModel = _services.SpeechModelInstalled,
            Model = DescribeModel(ModelCatalog.Get(s.SpeechModel)),
            Dictation = _dictation,
            Keys = new { Hold = KeyGesture.Display(s.HoldToTalkKey), HandsFree = KeyGesture.Display(s.HandsFreeKey), Meeting = KeyGesture.Display(s.MeetingKey) },
            HasHold = s.HoldToTalkKey.Length > 0,
            HasHandsFree = s.HandsFreeKey.Length > 0,
            HasMeetingKey = s.MeetingKey.Length > 0,
            Meeting = new { Recording = _services.Meetings.IsRecording, Paused = _services.Meetings.IsPaused, Elapsed = _services.Meetings.Elapsed.TotalSeconds },
            HasAi = _services.Ai.IsConfigured,
            KeepsHistory = s.KeepDictationHistory,
        };
    }

    private object Jobs() => _services.Library.Transcripts().Where(t => t.Status == TranscriptStatus.Processing).Reverse().Select(t =>
    {
        var p = _progress.GetValueOrDefault(t.Id);
        return new { t.Id, t.Title, t.Kind, Stage = p?.Stage ?? "Waiting", p?.Fraction };
    }).ToList();

    private void RequireModel()
    {
        if (!_services.SpeechModelInstalled) throw new InvalidOperationException("Download the speech model first.");
    }

    private void Browse(int? people)
    {
        RequireModel();
        var dialog = new OpenFileDialog
        {
            Multiselect = true, Filter = $"Audio and video|{string.Join(';', MediaFiles.Extensions.Select(x => "*" + x))}|All files|*.*",
        };
        if (dialog.ShowDialog(_app.MainWindow) == true) AddFiles(dialog.FileNames, people);
    }

    private void AddFiles(IReadOnlyList<string> paths, int? people)
    {
        RequireModel();
        var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p).Order() : (IEnumerable<string>)[p]).ToList();
        var supported = files.Where(f => MediaFiles.IsSupported(f) && File.Exists(f)).ToList();
        foreach (var file in supported) _services.Transcription.AddFile(file, people);
        if (supported.Count < files.Count || files.Count == 0)
            _app.ShowNotice(supported.Count == 0 ? "Those are not audio or video files." : $"Skipped {files.Count - supported.Count} files that are not audio or video.");
    }

    public void Dispose()
    {
        foreach (var download in _downloads.Values) download.Stop.Cancel();
        ForgetConverted();
    }
}
