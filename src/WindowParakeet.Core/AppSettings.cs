using System.Text.Json;
using System.Text.Json.Serialization;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Core;

public enum CleanupMode { Raw, Clean }

/// <summary>User preferences. API keys are stored encrypted elsewhere, never in this file.</summary>
public sealed record AppSettings
{
    public string HoldToTalkKey { get; init; } = "RightCtrl";
    public string HandsFreeKey { get; init; } = "Ctrl+Alt+Space";
    public string MeetingKey { get; init; } = "Ctrl+Alt+M";
    public CleanupMode Cleanup { get; init; } = CleanupMode.Clean;
    public InsertionStyle InsertionStyle { get; init; } = InsertionStyle.Sentence;
    public bool SpokenPunctuation { get; init; } = true;
    public bool RemoveUm { get; init; } = true;
    public bool KeepDictationHistory { get; init; } = true;
    public bool PlaySounds { get; init; } = true;
    public string SpeechModel { get; init; } = "parakeet-v3";
    public string? MicrophoneId { get; init; }
    public bool RecordMicrophone { get; init; } = true;
    public bool RecordSystemAudio { get; init; } = true;
    public bool DetectSpeakers { get; init; } = true;
    public bool OnboardingDone { get; init; }

    public string? AiProvider { get; init; }
    public string AiModel { get; init; } = "";
    public string AiBaseUrl { get; init; } = "";
    public string AiCommand { get; init; } = "";
    public bool AiFormatDictation { get; init; }
    public bool AiAutoRunPrompts { get; init; } = true;
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly Lock _lock = new();

    public AppSettings Current { get; private set; }
    public event Action<AppSettings>? Changed;

    public SettingsStore(string path)
    {
        _path = path;
        Current = Load(path);
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_lock)
        {
            var next = change(Current);
            if (next == Current) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            // Write beside the real file, then swap, so a crash cannot leave half a settings file.
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(next, Json));
            File.Move(temp, _path, true);
            Current = next;
        }
        Changed?.Invoke(Current);
    }

    private static AppSettings Load(string path)
    {
        if (!File.Exists(path)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new AppSettings();
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".broken", true);
            return new AppSettings();
        }
    }
}
