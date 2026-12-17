using WindowParakeet.Core.Speech;

namespace WindowParakeet.Core.Data;

public sealed record DictationEntry(
    Guid Id, DateTimeOffset CreatedAt, int DurationMs, string RawText, string Text, string? App, int WordCount);

public enum TranscriptKind { File, Url, Meeting }

public enum TranscriptStatus { Processing, Completed, Failed }

public sealed record Transcript
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    public TranscriptKind Kind { get; init; }
    public TranscriptStatus Status { get; init; } = TranscriptStatus.Processing;
    public string Title { get; init; } = "";
    public string? SourcePath { get; init; }
    public string? SourceUrl { get; init; }
    /// <summary>Audio the app manages itself. Never a user's original file.</summary>
    public string? AudioPath { get; init; }
    public double DurationSeconds { get; init; }
    public string Text { get; init; } = "";
    public IReadOnlyList<Word> Words { get; init; } = [];
    /// <summary>How many people the user says are speaking, or null to work it out. In a meeting this leaves out the user.</summary>
    public int? SpeakerCount { get; init; }
    public IReadOnlyDictionary<string, string> SpeakerNames { get; init; } = new Dictionary<string, string>();
    public string Notes { get; init; } = "";
    public bool IsFavorite { get; init; }
    public string? Error { get; init; }

    public string? PlayablePath => AudioPath ?? SourcePath;
    public string SpeakerName(string id) => SpeakerNames.TryGetValue(id, out var name) ? name : id;
}

public enum PromptCategory { Result, Transform }

public sealed record Prompt(
    Guid Id, string Name, string Content, PromptCategory Category, bool IsBuiltIn = false,
    bool AutoRun = false, string? Shortcut = null, int SortOrder = 1000);

public sealed record PromptResult(Guid Id, Guid TranscriptId, string PromptName, string Content, DateTimeOffset CreatedAt);

public sealed record ChatMessage(Guid Id, Guid TranscriptId, string Role, string Content, DateTimeOffset CreatedAt);

public sealed record DictationStats(int Count, long Words, long DurationMs, IReadOnlyDictionary<DateOnly, int> WordsByDay)
{
    public double WordsPerMinute => DurationMs > 0 ? Words / (DurationMs / 60000.0) : 0;

    /// <summary>Days in a row with dictation, counting back from today or yesterday.</summary>
    public int StreakDays(DateOnly today)
    {
        var day = WordsByDay.ContainsKey(today) ? today : today.AddDays(-1);
        var streak = 0;
        for (; WordsByDay.ContainsKey(day); day = day.AddDays(-1)) streak++;
        return streak;
    }
}
