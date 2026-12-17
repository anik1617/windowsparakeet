using System.Media;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WindowParakeet.App.Web;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Speech;
using WindowParakeet.Platform.Audio;
using Forms = System.Windows.Forms;

namespace WindowParakeet.App;

public partial class App : Application
{
    private const string HandsFree = "handsfree", MeetingKey = "meeting", TransformPrefix = "transform:";
    // One copy per library, so a test copy with its own WINDOWPARAKEET_HOME can run beside the real one.
    private static readonly string InstanceName = @"Local\WindowParakeet." +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppPaths.Home.ToUpperInvariant())))[..16];

    private Mutex? _instance;
    private Mutex? _running; // the installer looks for this one, so it never replaces files under a running app
    private EventWaitHandle? _showSignal;
    private Forms.NotifyIcon? _tray;
    private OverlayWindow _overlay = null!;
    private Api _api = null!;
    private SoundPlayer _startSound = null!, _stopSound = null!;
    private bool _transforming;

    public static new App Current => (App)Application.Current;
    public AppServices Services { get; private set; } = null!;
    internal MeetingWindow? Meeting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, error) => { Log(error.Exception); ShowNotice($"Something went wrong: {error.Exception.Message}"); error.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, error) => Log(error.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, error) => Log(error.Exception);

        // A second copy would fight over the shortcuts, so it just brings the first one forward.
        _instance = new Mutex(true, InstanceName, out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first) { _showSignal.Set(); Shutdown(); return; }
        _running = new Mutex(false, @"Local\WindowParakeet.Running");
        ThreadPool.RegisterWaitForSingleObject(_showSignal,(_, _) => Dispatcher.BeginInvoke(ShowMain), null, -1, false);

        Services = new AppServices();
        _api = new Api(this);
        _overlay = new OverlayWindow();
        MainWindow = null; // WPF had just made the overlay the main window, because it came first
        _startSound = LoadSound("start.wav");
        _stopSound = LoadSound("stop.wav");

        ConnectDictation();
        ConnectMeetings();
        CreateTray();
        ApplyShortcuts();
        Services.Settings.Changed += _ => Dispatcher.BeginInvoke(ApplyShortcuts);
        Services.Transcription.Finished += OnTranscribed;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        foreach (var lost in MeetingRecorder.FindOrphans(AppPaths.Meetings, Services.Library)) Services.Transcription.Add(lost);
        Services.Transcription.ResumeInterrupted();
        if (Services.SpeechModelInstalled) _ = WarmUpAsync();
        if (!e.Args.Contains("--background")) ShowMain();

        try { Services.Hook.Start(); }
        catch (Exception error) { Log(error); ShowNotice("Shortcuts are unavailable. Restart the app to try again."); }
    }

    /// <summary>Loads the model ahead of time, so the first dictation is not slow.</summary>
    public async Task WarmUpAsync()
    {
        try { await Services.Speech.WarmUpAsync(); }
        catch (Exception e) { Log(e); ShowNotice($"The speech model could not be loaded: {e.Message}"); }
    }

    // ---- Dictation

    private void ConnectDictation()
    {
        var (hotkeys, dictation) = (Services.Hotkeys, Services.Dictation);
        hotkeys.HoldStarted += dictation.StartHold;
        hotkeys.HoldEnded += dictation.Finish;
        hotkeys.HoldCancelled += dictation.Cancel;
        hotkeys.HandsFreeToggled += ToggleHandsFree;
        hotkeys.EscapePressed += () => { if (dictation.State is DictationState.Recording or DictationState.HandsFree) dictation.Cancel(); };
        hotkeys.ChordPressed += id =>
        {
            if (id == HandsFree) ToggleHandsFree();
            else Dispatcher.BeginInvoke(() =>
            {
                if (id == MeetingKey) ToggleMeeting();
                else if (id.StartsWith(TransformPrefix, StringComparison.Ordinal)) _ = TransformAsync(Guid.Parse(id[TransformPrefix.Length..]));
            });
        };

        Services.Microphone.Level += level => Dispatcher.BeginInvoke(DispatcherPriority.Render, () => _overlay.SetLevel(level));
        dictation.Notice += ShowNotice;
        dictation.StateChanged += state =>
        {
            Services.Hook.WithEngine(e => e.IsHandsFree = state == DictationState.HandsFree);
            Dispatcher.BeginInvoke(() => OnDictationState(state));
        };
    }

    public void ToggleHandsFree()
    {
        if (Services.Dictation.State is DictationState.Recording or DictationState.HandsFree) Services.Dictation.Finish();
        else Services.Dictation.StartHandsFree();
    }

    private void OnDictationState(DictationState state)
    {
        if (Services.Settings.Current.PlaySounds)
        {
            if (state is DictationState.Recording or DictationState.HandsFree) _startSound.Play();
            else if (state == DictationState.Transcribing) _stopSound.Play();
        }
        _overlay.SetDictation(state);
    }

    private SoundPlayer LoadSound(string name)
    {
        var player = new SoundPlayer(typeof(App).Assembly.GetManifestResourceStream(name)!);
        player.Load();
        return player;
    }

    // ---- Transforms

    private async Task TransformAsync(Guid id)
    {
        if (_transforming || Services.Library.Prompts(PromptCategory.Transform).FirstOrDefault(p => p.Id == id) is not { } transform) return;
        if (!Services.Ai.IsConfigured) { ShowNotice("Set up an AI provider in Settings to use Transforms."); return; }
        _transforming = true;
        try
        {
            var window = Services.Inserter.ForegroundWindow;
            if (await Services.Inserter.CopySelectionAsync() is not { } selection) { ShowNotice("Select some text first."); return; }
            _overlay.ShowWorking($"{transform.Name}...");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var rewritten = await Services.Ai.TransformAsync(transform, selection, timeout.Token);
            if (Services.Inserter.ForegroundWindow == window) await Services.Inserter.InsertAsync(rewritten, null);
            else
            {
                // Pasting now would land in whatever the user switched to.
                await Services.Inserter.CopyAsync(rewritten);
                ShowNotice($"{transform.Name} is done. You switched windows, so it is on your clipboard.");
            }
        }
        catch (OperationCanceledException) { ShowNotice($"{transform.Name} took too long."); }
        catch (Exception e) { ShowNotice(e.Message); }
        finally { _transforming = false; _overlay.HideWorking(); }
    }

    // ---- Meetings

    private void ConnectMeetings()
    {
        Services.Meetings.Notice += ShowNotice;
        Services.Meetings.StateChanged += () => Dispatcher.BeginInvoke(UpdateTray);
    }

    public void ToggleMeeting()
    {
        if (Services.Meetings.IsRecording) { Meeting?.StopAndSave(); return; }
        if (!Services.SpeechModelInstalled) { ShowMain(); return; }
        try { Services.Meetings.Start(); }
        catch (Exception e) { ShowNotice($"The meeting could not start: {e.Message}"); return; }
        Meeting = new MeetingWindow(Services, _api);
        Meeting.Closed += (_, _) => Meeting = null;
        Meeting.Show();
    }

    private void OnTranscribed(Transcript transcript)
    {
        if (transcript.Status == TranscriptStatus.Failed)
        {
            if (transcript.Error != "Cancelled") ShowNotice($"\"{transcript.Title}\" could not be transcribed: {transcript.Error}");
            return;
        }
        Dispatcher.BeginInvoke(() =>
        {
            if (MainWindow is not { IsActive: true }) _tray?.ShowBalloonTip(4000, "Transcript ready", transcript.Title, Forms.ToolTipIcon.None);
        });
        _ = Task.Run(async () =>
        {
            try { await Services.Ai.RunAutoPromptsAsync(transcript, default); }
            catch (Exception e) { Log(e); ShowNotice($"The automatic summary failed: {e.Message}"); }
        });
    }

    // ---- Windows, tray and shortcuts

    public void ShowMain()
    {
        if (MainWindow is not WindowParakeet.App.MainWindow) MainWindow = new MainWindow(_api);
        MainWindow.Show();
        if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
        MainWindow.Activate();
    }

    /// <summary>Says once that closing the window does not quit the app.</summary>
    public void NoteStillRunning()
    {
        if (Services.Settings.Current.OnboardingDone) return;
        Services.Settings.Update(s => s with { OnboardingDone = true });
        ShowNotice("WindowParakeet is still running in the tray, next to the clock.");
    }

    public void ShowNotice(string message) => Dispatcher.BeginInvoke(() => _overlay.ShowNotice(message));

    /// <summary>Lists shortcuts that could not be used because two features want the same keys.</summary>
    public IReadOnlyList<string> ShortcutConflicts { get; private set; } = [];

    public void ApplyShortcuts()
    {
        var s = Services.Settings.Current;
        var wanted = new List<(string Id, string Name, string? Keys)> { (HandsFree, "Hands-free dictation", s.HandsFreeKey), (MeetingKey, "Record meeting", s.MeetingKey) };
        wanted.AddRange(Services.Library.Prompts(PromptCategory.Transform).Select(p => (TransformPrefix + p.Id, p.Name, p.Shortcut)));

        var hold = KeyGesture.Parse(s.HoldToTalkKey);
        var chords = new Dictionary<string, KeyGesture>();
        var conflicts = new List<string>();
        foreach (var (id, name, keys) in wanted)
        {
            if (KeyGesture.Parse(keys) is not { } gesture) continue;
            if (gesture == hold || chords.ContainsValue(gesture)) conflicts.Add($"{name} ({gesture})");
            else chords[id] = gesture;
        }
        ShortcutConflicts = conflicts;
        Services.Hook.WithEngine(e => e.Configure(hold, chords));
        UpdateTray();
    }

    private void CreateTray()
    {
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))!.Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream), Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowMain(); };
        _tray.BalloonTipClicked += (_, _) => ShowMain();
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        var s = Services.Settings.Current;
        var recording = Services.Meetings.IsRecording;
        _tray.Text = recording ? "WindowParakeet: recording a meeting" : $"WindowParakeet: hold {KeyGesture.Display(s.HoldToTalkKey)} to talk";
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open WindowParakeet", null, (_, _) => ShowMain());
        menu.Items.Add($"Hands-free dictation\t{KeyGesture.Display(s.HandsFreeKey)}", null, (_, _) => ToggleHandsFree());
        menu.Items.Add($"{(recording ? "Stop and save meeting" : "Record meeting")}\t{KeyGesture.Display(s.MeetingKey)}", null, (_, _) => ToggleMeeting());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    public async void Quit()
    {
        if (Services.Meetings.IsRecording && MessageBox.Show("A meeting is still recording. Stop it, save it and quit?",
                "WindowParakeet", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Meeting?.StopAndSave();
        _tray!.Visible = false;
        foreach (Window window in Windows) window.Hide();
        _api.Dispose();
        await Services.DisposeAsync();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Windows is shutting down: save the meeting now and transcribe it next time.
        Meeting?.StopAndSave();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _tray?.Dispose();
        base.OnExit(e);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect) Services.Hook.Restart();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Services.Hook.Restart();
    }

    /// <summary>Notes errors for troubleshooting. Never includes what the user said.</summary>
    internal static void Log(Exception? error)
    {
        if (error is null) return;
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            File.AppendAllText(Path.Combine(AppPaths.Logs, $"{DateTime.Now:yyyy-MM}.log"), $"{DateTime.Now:s} {error}\n\n");
        }
        catch (IOException) { }
    }
}
