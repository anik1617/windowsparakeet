using WindowParakeet.Core;
using WindowParakeet.Core.Ai;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform;
using WindowParakeet.Platform.Audio;

namespace WindowParakeet.App;

/// <summary>Builds and connects everything once. There is exactly one speech engine and one microphone owner per app.</summary>
public sealed class AppServices : IAsyncDisposable
{
    public SettingsStore Settings { get; } = new(AppPaths.Settings);
    public SecretStore Secrets { get; } = new(Path.Combine(AppPaths.Home, "secrets.json"));
    public LibraryStore Library { get; } = new(AppPaths.Database);
    public ModelCatalog Models { get; } = new(AppPaths.Models);
    public MediaFiles Media { get; } = new();
    public HotkeyEngine Hotkeys { get; } = new();
    public DictationMicrophone Microphone { get; } = new();
    public TextInserter Inserter { get; } = new();
    public SpeechScheduler Speech { get; }
    public KeyboardHook Hook { get; }
    public AiService Ai { get; }
    public DictationController Dictation { get; }
    public TranscriptionService Transcription { get; }
    public MeetingRecorder Meetings { get; }

    public AppServices()
    {
        Speech = new SpeechScheduler(() =>
        {
            var model = ModelCatalog.Get(Settings.Current.SpeechModel);
            if (!Models.IsInstalled(model)) throw new InvalidOperationException("Download the speech model first. Open WindowParakeet to start.");
            return new ParakeetEngine(Models.FolderOf(model), model.Id);
        });
        Hook = new KeyboardHook(Hotkeys);
        Ai = new AiService(Settings, Secrets, Library);
        Dictation = new DictationController(Microphone, Inserter, Speech, Library, Settings) { Formatter = Ai.FormatDictationAsync };
        Transcription = new TranscriptionService(Library, Settings, Speech, Media, new SherpaDiarizer(Models), Media,
            new MediaDownloader(AppPaths.Media, AppPaths.Tools));
        Meetings = new MeetingRecorder(AppPaths.Meetings, Speech, Settings);
    }

    public bool SpeechModelInstalled => Models.IsInstalled(ModelCatalog.Get(Settings.Current.SpeechModel));

    public async ValueTask DisposeAsync()
    {
        Hook.Dispose();
        Meetings.Dispose();
        await Dictation.DisposeAsync();
        Transcription.Dispose();
        Inserter.Dispose();
        Speech.Dispose();
    }
}
