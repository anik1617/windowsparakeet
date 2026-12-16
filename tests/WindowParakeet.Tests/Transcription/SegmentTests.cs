using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Tests.Transcription;

public class SegmentTests
{
    /// <summary>Spaces words evenly, half a second each.</summary>
    private static List<Word> Say(string text, double start = 0, string? speaker = null) =>
        text.Split(' ').Select((w, i) => new Word(w, start + i * 0.5, start + i * 0.5 + 0.4) { Speaker = speaker }).ToList();

    [Fact]
    public void ParagraphsSplitOnSpeakersAndPauses()
    {
        List<Word> words = [.. Say("hello there", 0, "A"), .. Say("hi", 1, "B"), .. Say("so", 10, "B")];
        Assert.Equal(["hello there", "hi", "so"], Segments.Paragraphs(words).Select(p => p.Text));
    }

    [Fact]
    public void SpeakersAreNumberedInOrderOfAppearance()
    {
        var words = SpeakerAssigner.Assign(Say("one two three four"), [new(0, 0.9, 7), new(1, 5, 2)]);
        Assert.Equal(["Speaker 1", "Speaker 1", "Speaker 2", "Speaker 2"], words.Select(w => w.Speaker));
    }

    [Fact]
    public void WordsOutsideEveryTurnGoToTheNearestSpeaker()
    {
        var words = SpeakerAssigner.Assign([new Word("late", 9, 9.2)], [new(0, 1, 0), new(5, 8, 1)]);
        Assert.Equal("Speaker 1", words[0].Speaker);
        Assert.Null(SpeakerAssigner.Assign(Say("x"), [])[0].Speaker);
    }

    [Fact]
    public void MeetingDropsSpeechTheMicOverheard()
    {
        var system = Say("the budget is ready for review.", 0);
        // Same words through the speakers: slightly late, with one misheard.
        List<Word> mic = [.. Say("the budget is steady for review.", 0.3), .. Say("great, I will check it.", 6)];
        var merged = MeetingMerger.Merge(mic, system);
        Assert.Equal(["Others: the budget is ready for review.", "Me: great, I will check it."],
            Segments.Paragraphs(merged).Select(p => $"{p.Speaker}: {p.Text}"));
    }

    [Fact]
    public void RepeatingSomethingLaterIsNotAnEcho()
    {
        var merged = MeetingMerger.Merge(Say("ship it on Friday", 20), Say("ship it on Friday", 0));
        Assert.Equal(8, merged.Count);
    }

    [Fact]
    public void PeopleTalkingOverEachOtherDoNotGetShuffled()
    {
        var merged = MeetingMerger.Merge(Say("yes that works", 0.2), Say("can we move Monday", 0));
        Assert.Equal("can we move Monday yes that works", string.Join(' ', merged.Select(w => w.Text)));
    }

    private static Transcript Sample => new()
    {
        Title = "Q4: plan", Status = TranscriptStatus.Completed, DurationSeconds = 3725, Notes = "call Sam",
        Text = "Hello <world> & all.", Words = [.. Say("Hello <world> & all.", 61.5, "Speaker 1")],
        SpeakerNames = new Dictionary<string, string> { ["Speaker 1"] = "Ana" },
    };

    [Fact]
    public void ExportsSubtitles()
    {
        Assert.StartsWith("1\n00:01:01,500 --> 00:01:03,400\nAna: Hello <world> & all.\n", Exporter.ToSrt(Sample));
        Assert.StartsWith("WEBVTT\n\n00:01:01.500 --> 00:01:03.400\n", Exporter.ToVtt(Sample));
    }

    [Fact]
    public void SubtitlesStayShort()
    {
        var long_ = Sample with { Words = Say(string.Join(' ', Enumerable.Repeat("wonderful", 200))) };
        Assert.All(Segments.Subtitles(long_.Words), s => Assert.True(s.Text.Length <= 84 && s.End - s.Start <= 6));
    }

    [Fact]
    public void ExportsTextMarkdownAndJson()
    {
        Assert.Equal("Ana: Hello <world> & all.", Exporter.ToText(Sample));
        Assert.Contains("**Ana** (1:01)", Exporter.ToMarkdown(Sample));
        using var json = JsonDocument.Parse(Exporter.ToJson(Sample));
        Assert.Equal("Ana", json.RootElement.GetProperty("segments")[0].GetProperty("speaker").GetString());
    }

    [Fact]
    public void WordDocumentIsValidXml()
    {
        using var zip = new ZipArchive(new MemoryStream(Exporter.ToDocx(Sample with { Notes = "bad \u0001 char" })));
        using var stream = zip.GetEntry("word/document.xml")!.Open();
        var text = string.Concat(XDocument.Load(stream).Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));
        Assert.Contains("Hello <world> & all.", text);
        Assert.Contains("bad  char", text);
    }

    [Theory]
    [InlineData("Q4: plan/review?", "Q4- plan-review-")]
    [InlineData("...", "Transcript")]
    public void FileNamesAreSafe(string title, string expected) => Assert.Equal(expected, Exporter.FileName(title));
}
