using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Platform;

public static class PdfExporter
{
    public static void Save(Transcript t, IReadOnlyList<PromptResult> results, string path)
    {
        var document = new Document { Info = { Title = t.Title } };
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Segoe UI";
        normal.Font.Size = 10.5;
        normal.ParagraphFormat.SpaceAfter = 6;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple;
        normal.ParagraphFormat.LineSpacing = 1.2;

        var section = document.AddSection();
        section.PageSetup = document.DefaultPageSetup.Clone();
        section.PageSetup.PageFormat = PageFormat.A4;
        var page = section.Footers.Primary.AddParagraph();
        page.Format.Alignment = ParagraphAlignment.Center;
        page.AddPageField();

        Add(section, t.Title, 18, true);
        Add(section, Exporter.Describe(t), 9);
        if (t.Notes.Trim().Length > 0) { Add(section, "Notes", 13, true); AddLines(section, t.Notes); }
        foreach (var result in results) { Add(section, result.PromptName, 13, true); AddLines(section, result.Content); }

        Add(section, "Transcript", 13, true);
        if (t.Words.Count == 0) AddLines(section, t.Text);
        foreach (var p in Segments.Paragraphs(t.Words))
        {
            var paragraph = section.AddParagraph();
            if (p.Speaker is { } speaker) paragraph.AddFormattedText($"{t.SpeakerName(speaker)} ({Exporter.Clock(p.Start)})  ", TextFormat.Bold);
            paragraph.AddText(p.Text);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(path);
    }

    private static void Add(Section section, string text, double size, bool heading = false)
    {
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Size = size;
        paragraph.Format.Font.Bold = heading;
        if (!heading) return;
        paragraph.Format.SpaceBefore = 8;
        paragraph.Format.KeepWithNext = true;
    }

    private static void AddLines(Section section, string text)
    {
        foreach (var line in text.Split('\n').Where(l => l.Trim().Length > 0)) section.AddParagraph(line.Trim());
    }
}
