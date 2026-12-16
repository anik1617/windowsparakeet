using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Tests.Text;

public class TranscriptEditorTests
{
    private static List<Word> Words(string text) =>
        text.Split(' ').Select((w, i) => new Word(w, i, i + 1) { Speaker = "Me" }).ToList();

    [Theory]
    [InlineData("I met Jon, then jon left.", "jon", "John", "I met John, then John left.", 2)]
    [InlineData("we use cube control.", "cube control", "kubectl", "we use kubectl.", 1)]
    [InlineData("open the (repo) now", "repo", "main repository", "open the (main repository) now", 1)]
    [InlineData("that is basically, fine", "basically", "", "that is, fine", 1)]
    [InlineData("cats and concatenate", "cat", "dog", "cats and concatenate", 0)]
    [InlineData("nothing here", " ", "x", "nothing here", 0)]
    public void ReplacesWholeWordsAndKeepsPunctuation(string text, string find, string replace, string expected, int count)
    {
        var (words, replaced) = TranscriptEditor.Replace(Words(text), find, replace);
        Assert.Equal((expected, count), (string.Join(' ', words.Select(w => w.Text)), replaced));
    }

    [Fact]
    public void ReplacementKeepsTimingAndSpeaker()
    {
        var (words, _) = TranscriptEditor.Replace(Words("a b c d"), "b c", "x y z");
        Assert.Equal((1.0, 3.0), (words[1].Start, words[3].End));
        Assert.All(words, w => Assert.Equal("Me", w.Speaker));
    }
}
