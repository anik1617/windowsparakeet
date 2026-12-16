namespace WindowParakeet.Core.Speech;

/// <summary>One recognised word with its position in seconds.</summary>
public sealed record Word(string Text, double Start, double End)
{
    public string? Speaker { get; init; }
}

public sealed record SpeechResult(string Text, IReadOnlyList<Word> Words, double AudioSeconds)
{
    public static readonly SpeechResult Empty = new("", [], 0);
}

public interface ISpeechEngine : IDisposable
{
    string Id { get; }

    /// <summary>Transcribes one short stretch of 16 kHz mono audio. Must allow concurrent calls.</summary>
    SpeechResult Transcribe(ReadOnlySpan<float> samples);
}
