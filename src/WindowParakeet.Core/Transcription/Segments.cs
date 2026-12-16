using WindowParakeet.Core.Speech;

namespace WindowParakeet.Core.Transcription;

/// <summary>A readable stretch of speech from one person.</summary>
public sealed record Segment(string? Speaker, IReadOnlyList<Word> Words)
{
    public double Start => Words[0].Start;
    public double End => Words[^1].End;
    public string Text => string.Join(' ', Words.Select(w => w.Text));
}

public sealed record SpeakerTurn(double Start, double End, int Speaker);

public static class Segments
{
    /// <summary>Groups words into paragraphs, splitting on a new speaker, a long pause, or a sentence end once long enough.</summary>
    public static List<Segment> Paragraphs(IReadOnlyList<Word> words, double pauseSeconds = 2, int softWordLimit = 60) =>
        Split(words, (current, next) =>
            next.Speaker != current[^1].Speaker
            || next.Start - current[^1].End > pauseSeconds
            || (current.Count >= softWordLimit && EndsSentence(current[^1].Text)));

    /// <summary>Short lines for subtitles: about two lines of 42 characters and at most six seconds.</summary>
    public static List<Segment> Subtitles(IReadOnlyList<Word> words) =>
        Split(words, (current, next) =>
            next.Speaker != current[^1].Speaker
            || next.Start - current[^1].End > 1
            || next.End - current[0].Start > 6
            || current.Sum(w => w.Text.Length + 1) + next.Text.Length > 84
            || (current.Count >= 4 && EndsSentence(current[^1].Text)));

    /// <summary>Phrases between pauses, used to merge two audio sources without shuffling words.</summary>
    public static List<Segment> Phrases(IReadOnlyList<Word> words) =>
        Split(words, (current, next) =>
            next.Speaker != current[^1].Speaker || next.Start - current[^1].End > 0.7 || EndsSentence(current[^1].Text));

    public static bool EndsSentence(string word) => word.TrimEnd('"', '\'', ')', '”', '’') is [.., '.' or '!' or '?' or '。' or '？' or '！'];

    private static List<Segment> Split(IReadOnlyList<Word> words, Func<List<Word>, Word, bool> startsNew)
    {
        var segments = new List<Segment>();
        var current = new List<Word>();
        foreach (var word in words)
        {
            if (current.Count > 0 && startsNew(current, word))
            {
                segments.Add(new Segment(current[0].Speaker, current));
                current = [];
            }
            current.Add(word);
        }
        if (current.Count > 0) segments.Add(new Segment(current[0].Speaker, current));
        return segments;
    }
}

public static class SpeakerAssigner
{
    /// <summary>Gives each word the speaker who was talking at its midpoint, numbered in order of appearance.</summary>
    public static List<Word> Assign(IReadOnlyList<Word> words, IReadOnlyList<SpeakerTurn> turns)
    {
        if (turns.Count == 0) return [.. words];
        var names = new Dictionary<int, string>();
        return words.Select(word =>
        {
            var middle = (word.Start + word.End) / 2;
            var turn = turns.MinBy(t => middle < t.Start ? t.Start - middle : middle > t.End ? middle - t.End : 0)!;
            if (!names.TryGetValue(turn.Speaker, out var name)) names[turn.Speaker] = name = $"Speaker {names.Count + 1}";
            return word with { Speaker = name };
        }).ToList();
    }
}

public static class MeetingMerger
{
    public const string Me = "Me";
    public const string Others = "Others";

    /// <summary>Combines both sides of a meeting in time order, leaving out speech the mic only overheard from the speakers.</summary>
    public static List<Word> Merge(IReadOnlyList<Word> microphone, IReadOnlyList<Word> system)
    {
        var others = system.Select(w => w.Speaker is null ? w with { Speaker = Others } : w).ToList();
        var mine = Segments.Phrases(microphone.Select(w => w with { Speaker = Me }).ToList())
            .Where(phrase => !IsEcho(phrase, others));
        return mine.Concat(Segments.Phrases(others)).OrderBy(p => p.Start).SelectMany(p => p.Words).ToList();
    }

    /// <summary>True when most of a mic phrase was playing on the PC at that moment, in the same order.</summary>
    internal static bool IsEcho(Segment phrase, IReadOnlyList<Word> system)
    {
        var spoken = phrase.Words.Select(w => Normalize(w.Text)).Where(t => t.Length > 0).ToArray();
        if (spoken.Length == 0) return false;
        var played = system.Where(w => w.End > phrase.Start - 1 && w.Start < phrase.End + 1)
            .Select(w => Normalize(w.Text)).Where(t => t.Length > 0).ToArray();
        // A short "yes" is easily said by both people, so short phrases must match completely.
        var needed = spoken.Length < 4 ? spoken.Length : (int)Math.Ceiling(spoken.Length * 0.65);
        return CommonInOrder(spoken, played) >= needed;
    }

    private static int CommonInOrder(string[] a, string[] b)
    {
        var lengths = new int[a.Length + 1, b.Length + 1];
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                lengths[i, j] = a[i - 1] == b[j - 1]
                    ? lengths[i - 1, j - 1] + 1
                    : Math.Max(lengths[i - 1, j], lengths[i, j - 1]);
        return lengths[a.Length, b.Length];
    }

    private static string Normalize(string word) => new(word.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
