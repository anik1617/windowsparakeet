using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Core.Export;

public static class Exporter
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ToText(Transcript t, bool timestamps = false)
    {
        if (t.Words.Count == 0) return t.Text;
        var paragraphs = Segments.Paragraphs(t.Words);
        if (!timestamps && paragraphs.All(p => p.Speaker is null)) return string.Join("\n\n", paragraphs.Select(p => p.Text));
        return string.Join("\n\n", paragraphs.Select(p =>
            (timestamps ? $"[{Clock(p.Start)}] " : "") + (p.Speaker is { } s ? t.SpeakerName(s) + ": " : "") + p.Text));
    }

    public static string ToMarkdown(Transcript t, IReadOnlyList<PromptResult>? results = null)
    {
        var text = new StringBuilder($"# {t.Title}\n\n*{Describe(t)}*\n\n");
        if (t.Notes.Trim().Length > 0) text.Append($"## Notes\n\n{t.Notes.Trim()}\n\n");
        foreach (var result in results ?? []) text.Append($"## {result.PromptName}\n\n{result.Content.Trim()}\n\n");
        text.Append("## Transcript\n\n");
        if (t.Words.Count == 0) return text.Append(t.Text).Append('\n').ToString();
        foreach (var p in Segments.Paragraphs(t.Words))
            text.Append(p.Speaker is { } s ? $"**{t.SpeakerName(s)}** ({Clock(p.Start)})\n\n{p.Text}\n\n" : $"{p.Text}\n\n");
        return text.ToString().TrimEnd() + "\n";
    }

    public static string ToSrt(Transcript t) => string.Join("\n", Segments.Subtitles(t.Words).Select((s, i) =>
        $"{i + 1}\n{Stamp(s.Start, ',')} --> {Stamp(s.End, ',')}\n{Wrap(Label(t, s) + s.Text)}\n"));

    public static string ToVtt(Transcript t) => "WEBVTT\n\n" + string.Join("\n", Segments.Subtitles(t.Words).Select(s =>
        $"{Stamp(s.Start, '.')} --> {Stamp(s.End, '.')}\n{Wrap(Label(t, s) + s.Text)}\n"));

    public static string ToJson(Transcript t, IReadOnlyList<PromptResult>? results = null) => JsonSerializer.Serialize(new
    {
        t.Id, t.Title, Kind = t.Kind.ToString().ToLowerInvariant(), Status = t.Status.ToString().ToLowerInvariant(), t.CreatedAt,
        t.DurationSeconds, t.SourceUrl, t.Text, t.Notes, t.Error,
        Segments = Segments.Paragraphs(t.Words).Select(p => new { Speaker = p.Speaker is { } s ? t.SpeakerName(s) : null, p.Start, p.End, p.Text }),
        Words = t.Words.Select(w => new { w.Text, w.Start, w.End, Speaker = w.Speaker is { } s ? t.SpeakerName(s) : null }),
        Results = (results ?? []).Select(r => new { r.PromptName, r.Content, r.CreatedAt }),
    }, Json);

    /// <summary>A minimal Word document. The format is a zip of XML files, so no Office install is needed.</summary>
    public static byte[] ToDocx(Transcript t, IReadOnlyList<PromptResult>? results = null)
    {
        var body = new StringBuilder();
        void Add(string text, int size = 22, bool bold = false, string? lead = null)
        {
            string Run(string value, bool strong) =>
                $"<w:r><w:rPr>{(strong ? "<w:b/>" : "")}<w:sz w:val=\"{size}\"/></w:rPr><w:t xml:space=\"preserve\">{Escape(value)}</w:t></w:r>";
            body.Append("<w:p><w:pPr><w:spacing w:after=\"120\"/></w:pPr>");
            if (lead is not null) body.Append(Run(lead, true));
            body.Append(Run(text, bold)).Append("</w:p>");
        }
        void AddLines(string text) { foreach (var line in text.Split('\n').Where(l => l.Trim().Length > 0)) Add(line.TrimEnd()); }

        Add(t.Title, 36, true);
        Add(Describe(t), 18);
        if (t.Notes.Trim().Length > 0) { Add("Notes", 28, true); AddLines(t.Notes); }
        foreach (var result in results ?? []) { Add(result.PromptName, 28, true); AddLines(result.Content); }
        Add("Transcript", 28, true);
        if (t.Words.Count == 0) AddLines(t.Text);
        foreach (var p in Segments.Paragraphs(t.Words)) Add(p.Text, lead: p.Speaker is { } s ? $"{t.SpeakerName(s)} ({Clock(p.Start)})  " : null);

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            const string Header = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
            void Write(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(Header + xml);
            }
            Write("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Write("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Write("word/document.xml", $"""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{body}</w:body></w:document>""");
        }
        return stream.ToArray();
    }

    public static string Describe(Transcript t) => t.CreatedAt.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)
        + (t.DurationSeconds > 0 ? $" · {Clock(t.DurationSeconds)}" : "") + (t.SourceUrl is { } url ? $" · {url}" : "");

    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
    }

    /// <summary>Makes a title safe to use as a Windows file name.</summary>
    public static string FileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim(' ', '.');
        if (name.Length > 100) name = name[..100].TrimEnd(' ', '.');
        return name.Length > 0 ? name : "Transcript";
    }

    private static string Label(Transcript t, Segment s) => s.Speaker is { } id ? t.SpeakerName(id) + ": " : "";

    private static string Stamp(double seconds, char separator)
    {
        var time = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}{separator}{time.Milliseconds:000}";
    }

    /// <summary>Breaks a subtitle into two similar lines when it is too long for one.</summary>
    private static string Wrap(string text)
    {
        if (text.Length <= 42) return text;
        var middle = text.Length / 2;
        var left = text.LastIndexOf(' ', middle);
        var right = text.IndexOf(' ', middle);
        var cut = left < 0 ? right : right < 0 || middle - left <= right - middle ? left : right;
        return cut < 0 ? text : $"{text[..cut]}\n{text[(cut + 1)..]}";
    }

    /// <summary>Escapes XML and drops control characters, which would make Word reject the file.</summary>
    private static string Escape(string text) =>
        SecurityElement.Escape(new string(text.Where(c => c >= ' ' || c == '\t').ToArray())) ?? "";
}
