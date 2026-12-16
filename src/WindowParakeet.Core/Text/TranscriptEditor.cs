using WindowParakeet.Core.Speech;

namespace WindowParakeet.Core.Text;

public static class TranscriptEditor
{
    private static readonly char[] Punctuation = ['.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '“', '”'];

    /// <summary>
    /// Replaces whole words or phrases, ignoring case and surrounding punctuation. The new text keeps the timing and
    /// speaker of the words it replaces. An empty replacement deletes them.
    /// </summary>
    public static (List<Word> Words, int Count) Replace(IReadOnlyList<Word> words, string find, string replace)
    {
        var target = Tokens(find);
        var replacement = Tokens(replace);
        var result = new List<Word>(words.Count);
        var count = 0;
        for (var i = 0; i < words.Count;)
        {
            if (target.Length == 0 || !Matches(words, i, target)) { result.Add(words[i++]); continue; }

            var (first, last) = (words[i], words[i + target.Length - 1]);
            // Keep punctuation around the match, such as the full stop that ended the sentence.
            var leading = first.Text[..^first.Text.TrimStart(Punctuation).Length];
            var trailing = last.Text[last.Text.TrimEnd(Punctuation).Length..];
            var step = (last.End - first.Start) / Math.Max(1, replacement.Length);
            for (var r = 0; r < replacement.Length; r++)
            {
                var text = (r == 0 ? leading : "") + replacement[r] + (r == replacement.Length - 1 ? trailing : "");
                result.Add(first with { Text = text, Start = first.Start + r * step, End = first.Start + (r + 1) * step });
            }
            if (replacement.Length == 0 && trailing.Length > 0 && result.Count > 0 && result[^1].Text.TrimEnd(Punctuation) == result[^1].Text)
                result[^1] = result[^1] with { Text = result[^1].Text + trailing };
            i += target.Length;
            count++;
        }
        return (result, count);
    }

    private static string[] Tokens(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static bool Matches(IReadOnlyList<Word> words, int at, string[] target)
    {
        if (at + target.Length > words.Count) return false;
        for (var i = 0; i < target.Length; i++)
        {
            var word = words[at + i].Text;
            if (!word.Equals(target[i], StringComparison.CurrentCultureIgnoreCase)
                && !word.Trim(Punctuation).Equals(target[i], StringComparison.CurrentCultureIgnoreCase)) return false;
        }
        return true;
    }
}
