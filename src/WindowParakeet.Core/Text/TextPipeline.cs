using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Text;

public sealed record TextPipelineOptions(
    InsertionStyle Style = InsertionStyle.Sentence, bool SpokenPunctuation = true, bool RemoveUm = true);

/// <summary>
/// Cleans up dictated text with fixed rules and no AI. The order matters: fillers, custom words,
/// trailing action, snippets, spoken punctuation, then whitespace.
/// </summary>
public static partial class TextPipeline
{
    public static TextProcessingResult Process(
        string text, IReadOnlyList<CustomWord> words, IReadOnlyList<TextSnippet> snippets, TextPipelineOptions? options = null)
    {
        options ??= new TextPipelineOptions();
        if (text.Length == 0) return new TextProcessingResult("", new HashSet<Guid>());

        var used = new HashSet<Guid>();
        text = RemoveFillers(text, options.RemoveUm);
        text = new CustomWordReplacer(words).Apply(text);

        (text, var action) = ExtractTrailingAction(text, snippets);
        if (action is not null) used.Add(action.Id);

        (text, var expanded) = ExpandSnippets(text, snippets);
        used.UnionWith(expanded.Select(s => s.Id));
        if (options.SpokenPunctuation) text = SpokenPunctuation.Apply(text);

        text = CleanWhitespace(text);
        text = options.Style == InsertionStyle.Sentence
            ? CapitalizeFirst(text)
            : MakeInline(text, words.Where(w => w.IsEnabled).Select(w => w.Replacement ?? w.Word)
                .Concat(expanded.Select(s => s.Expansion)));
        return new TextProcessingResult(text, used, action?.Action);
    }

    /// <summary>Raw mode keeps the words untouched but still honours a spoken trailing action.</summary>
    public static TextProcessingResult ProcessRaw(string text, IReadOnlyList<TextSnippet> snippets)
    {
        var (cleaned, action) = ExtractTrailingAction(text, snippets);
        return new TextProcessingResult(cleaned, action is null ? new HashSet<Guid>() : [action.Id], action?.Action);
    }

    internal static string RemoveFillers(string text, bool removeUm = true)
    {
        text = AlwaysFillers().Replace(text, "");
        if (removeUm) text = UmFiller().Replace(text, "");
        // Removing "um" from "I think, um, we" would otherwise leave ", ,".
        text = DoubledComma().Replace(text, ",");
        text = CommaAfterSentence().Replace(text, "$1 ");
        return LeadingPunctuation().Replace(text, "");
    }

    internal static (string Text, TextSnippet? Match) ExtractTrailingAction(string text, IEnumerable<TextSnippet> snippets)
    {
        foreach (var snippet in LongestFirst(snippets.Where(s => s.Action is not null)))
        {
            var match = Regex.Match(text, $@"(?<!\S){LiteralPattern.Phrase(snippet.Trigger)}\p{{P}}*\s*$", LiteralPattern.Options);
            if (match.Success) return (text[..match.Index].Trim(), snippet);
        }
        return (text, null);
    }

    internal static (string Text, List<TextSnippet> Used) ExpandSnippets(string text, IEnumerable<TextSnippet> snippets)
    {
        var used = new List<TextSnippet>();
        foreach (var snippet in LongestFirst(snippets.Where(s => s.Action is null)))
        {
            var pattern = LiteralPattern.WholeToken(snippet.Trigger);
            if (!pattern.IsMatch(text)) continue;
            used.Add(snippet);
            text = pattern.Replace(text, _ => snippet.Expansion);
        }
        return (text, used);
    }

    internal static string CleanWhitespace(string text)
    {
        text = ManySpaces().Replace(text, " ");
        text = SpacesAroundNewlines().Replace(text, "$1");
        return SpaceBeforePunctuation().Replace(text, "$1").Trim();
    }

    internal static string CapitalizeFirst(string text) =>
        text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    private static string MakeInline(string text, IEnumerable<string> protectedTerms)
    {
        while (text.Length > 0 && text[^1] is '.' or '!' or '?') text = text[..^1].Trim();
        if (text.Length == 0 || !char.IsUpper(text[0])) return text;
        if (protectedTerms.Any(t => StartsWithTerm(text, t.Trim()))) return text;

        var token = new string(text.TakeWhile(c => !char.IsWhiteSpace(c)).ToArray());
        var isPronoun = token[0] == 'I' && (token.Length == 1 || !char.IsLower(token[1]));
        return isPronoun || token.Skip(1).Any(char.IsUpper) ? text : char.ToLowerInvariant(text[0]) + text[1..];
    }

    private static bool StartsWithTerm(string text, string term) =>
        term.Length > 0 && text.StartsWith(term, StringComparison.Ordinal)
        && (text.Length == term.Length || !char.IsLetterOrDigit(text[term.Length]));

    private static IEnumerable<TextSnippet> LongestFirst(IEnumerable<TextSnippet> snippets) =>
        snippets.Where(s => s.IsEnabled && s.Trigger.Length > 0).OrderByDescending(s => s.Trigger.Length);

    [GeneratedRegex(@"\b(?:uhh|umm|uh)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlwaysFillers();
    [GeneratedRegex(@"\bum\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UmFiller();
    [GeneratedRegex(@",\s*,+")] private static partial Regex DoubledComma();
    [GeneratedRegex(@"([.!?])[ \t]+,[ \t]*")] private static partial Regex CommaAfterSentence();
    [GeneratedRegex(@"^\s*[,.]\s+", RegexOptions.Multiline)] private static partial Regex LeadingPunctuation();
    [GeneratedRegex(" {2,}")] private static partial Regex ManySpaces();
    [GeneratedRegex(" *(\n+) *")] private static partial Regex SpacesAroundNewlines();
    [GeneratedRegex(" +([.!?,;:])")] private static partial Regex SpaceBeforePunctuation();
}
