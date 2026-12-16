using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Text;

/// <summary>Turns "question mark" into "?". Saying "literal question mark" keeps the words.</summary>
public static class SpokenPunctuation
{
    private const string NotAfterWord = @"(?<![\p{L}\p{N}])";
    private const string NotBeforeWord = @"(?![\p{L}\p{N}])";

    private static readonly (string Phrase, string Mark)[] Commands = new[]
    {
        ("punto de interrogación", "?"), ("ponto de interrogação", "?"), ("signo de interrogación", "?"),
        ("signo de interrogacion", "?"), ("ponto de interrogacao", "?"), ("point d'interrogation", "?"),
        ("point d’interrogation", "?"), ("point d interrogation", "?"), ("exclamation point", "!"),
        ("exclamation mark", "!"), ("punto de exclamación", "!"), ("ponto de exclamação", "!"),
        ("signo de exclamación", "!"), ("signo de exclamacion", "!"), ("ponto de exclamacao", "!"),
        ("point d'exclamation", "!"), ("point d’exclamation", "!"), ("point d exclamation", "!"),
        ("question mark", "?"), ("znak zapytania", "?"), ("ausrufezeichen", "!"), ("fragezeichen", "?"),
        ("wykrzyknik", "!"), ("疑問符", "？"), ("感嘆符", "！"), ("感叹号", "！"), ("问号", "？"),
        ("問號", "？"), ("感嘆號", "！"),
    }.OrderByDescending(c => c.Item1.Length).ToArray();

    private const string LiteralPrefix = "(?:dosłownie|doslownie|wörtlich|wortlich|littéral|litteral|literal)";

    private static readonly Regex Literal = new(
        $@"{NotAfterWord}{LiteralPrefix}\s+({string.Join('|', Commands.Select(c => LiteralPattern.Phrase(c.Phrase)))}){NotBeforeWord}",
        LiteralPattern.Options | RegexOptions.Compiled);

    private static readonly (Regex Pattern, string Mark)[] Rules = Commands.Select(c =>
    {
        var left = c.Phrase.Any(char.IsAscii) ? NotAfterWord : "";
        return (new Regex(
            $@"(?:[ \t]*,)?[ \t]*{left}{LiteralPattern.Phrase(c.Phrase)}{NotBeforeWord}(?:[ \t]*[.,!?。？！]+)?",
            LiteralPattern.Options), c.Mark);
    }).ToArray();

    public static string Apply(string text)
    {
        if (text.Length == 0) return text;

        // Protected phrases are swapped for private-use markers so the rules below cannot touch them.
        var kept = new List<string>();
        text = Literal.Replace(text, m =>
        {
            kept.Add(m.Groups[1].Value);
            return $"{kept.Count - 1}";
        });
        foreach (var (pattern, mark) in Rules) text = pattern.Replace(text, _ => mark);
        for (var i = 0; i < kept.Count; i++) text = text.Replace($"{i}", kept[i]);
        return text;
    }
}
