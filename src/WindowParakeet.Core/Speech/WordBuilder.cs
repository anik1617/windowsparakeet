using System.Text;

namespace WindowParakeet.Core.Speech;

/// <summary>Joins model word-pieces into words. A piece starting with a space or U+2581 begins a new word.</summary>
public static class WordBuilder
{
    private const double FallbackPieceSeconds = 0.08;

    public static List<Word> Build(
        IReadOnlyList<string> tokens, IReadOnlyList<float> starts, IReadOnlyList<float>? durations, double offset = 0)
    {
        var words = new List<Word>();
        var text = new StringBuilder();
        double start = 0, end = 0;

        void Flush()
        {
            if (text.Length > 0) words.Add(new Word(text.ToString(), start + offset, end + offset));
            text.Clear();
        }

        for (var i = 0; i < tokens.Count && i < starts.Count; i++)
        {
            var token = tokens[i];
            var startsWord = token.Length > 0 && (token[0] == ' ' || token[0] == '▁');
            if (startsWord) Flush();
            var piece = token.Trim(' ', '▁');
            if (piece.Length == 0) continue;

            if (text.Length == 0) start = starts[i];
            text.Append(piece);
            var duration = durations is not null && i < durations.Count && durations[i] > 0
                ? durations[i] : FallbackPieceSeconds;
            end = Math.Max(starts[i] + duration, start);
        }
        Flush();
        return words;
    }
}
