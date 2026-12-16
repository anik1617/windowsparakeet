namespace WindowParakeet.Core.Text;

public sealed record CustomWord(string Word, string? Replacement = null, bool IsEnabled = true)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>A key pressed after pasting, such as Enter to send a chat message.</summary>
public enum KeyAction { Return }

public sealed record TextSnippet(string Trigger, string Expansion, bool IsEnabled = true, KeyAction? Action = null)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>Sentence keeps normal capitals and full stops; Inline fits text into the middle of a sentence.</summary>
public enum InsertionStyle { Sentence, Inline }

public sealed record TextProcessingResult(string Text, IReadOnlySet<Guid> UsedSnippets, KeyAction? PostPasteAction = null);
