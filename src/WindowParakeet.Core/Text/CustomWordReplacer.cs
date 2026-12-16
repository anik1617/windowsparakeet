using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Text;

/// <summary>Custom-word rules compiled once and reused across a whole transcript.</summary>
public sealed class CustomWordReplacer
{
    private readonly (Regex Pattern, string Replacement)[] _rules;

    public CustomWordReplacer(IEnumerable<CustomWord> words) =>
        _rules = words
            .Where(w => w.IsEnabled && w.Word.Length > 0)
            .Select(w => (LiteralPattern.WholeToken(w.Word),
                string.IsNullOrWhiteSpace(w.Replacement) ? w.Word : w.Replacement.Trim()))
            .ToArray();

    public bool IsEmpty => _rules.Length == 0;

    public string Apply(string text)
    {
        foreach (var (pattern, replacement) in _rules) text = pattern.Replace(text, _ => replacement);
        return text;
    }
}
