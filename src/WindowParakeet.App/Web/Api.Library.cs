using System.Diagnostics;
using Microsoft.Win32;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Text;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform;

namespace WindowParakeet.App.Web;

/// <summary>Transcripts, dictations, prompts and vocabulary.</summary>
internal sealed partial class Api
{
    private const int DaysShown = 56;
    private readonly string _convertedFolder = Path.Combine(Path.GetTempPath(), $"WindowParakeet-{Environment.ProcessId}");
    private LibraryStore Library => _services.Library;

    private void AddLibrary()
    {
        Ask<SearchArgs>("transcripts", a => Library.Transcripts(a.Search, a.Show switch
        {
            "file" => TranscriptKind.File, "url" => TranscriptKind.Url, "meeting" => TranscriptKind.Meeting, _ => null,
        }, a.Show == "favourite").Select(t => new
        {
            t.Id, t.Title, t.Kind, t.Status, t.Error, t.IsFavorite, t.CreatedAt, t.DurationSeconds, Preview = t.Text.Length > 220 ? t.Text[..220] : t.Text,
        }).ToList());
        Ask<IdArgs>("transcript", a => Library.Transcript(a.Id) is { } t ? Describe(t) : null);
        Do<IdTextArgs>("transcript.title", a => { if (a.Text.Trim().Length > 0) Library.SetTitle(a.Id, a.Text.Trim()); });
        Do<IdTextArgs>("transcript.notes", a => Library.SetNotes(a.Id, a.Text));
        Do<IdArgs>("transcript.favorite", a => Library.SetFavorite(a.Id, !Find(a.Id).IsFavorite));
        Do<IdArgs>("transcript.retry", a => _services.Transcription.Retry(a.Id));
        Do<IdArgs>("transcript.showFile", a => ShowFile(Find(a.Id)));
        Do<IdArgs>("transcript.delete", a => Delete(Find(a.Id)));
        Do<SpeakerArgs>("transcript.speaker", a =>
        {
            var names = new Dictionary<string, string>(Find(a.Id).SpeakerNames);
            if (a.Name.Trim().Length == 0) names.Remove(a.Speaker); else names[a.Speaker] = a.Name.Trim();
            Library.SetSpeakerNames(a.Id, names);
        });
        Ask<ReplaceArgs>("transcript.replace", a =>
        {
            if (a.Find.Trim().Length == 0) return 0;
            var (words, count) = TranscriptEditor.Replace(Find(a.Id).Words, a.Find, a.Replace);
            if (count > 0) Library.SetEditedText(a.Id, string.Join(' ', words.Select(w => w.Text)), words);
            return count;
        });
        AskAsync<SpeakerCountArgs>("transcript.people", async (a, view) => { await _services.Transcription.RedetectSpeakersAsync(a.Id, a.People, view.Closed); return null; });
        AskAsync<IdArgs>("transcript.copy", async (a, _) => { await _services.Inserter.CopyAsync(Exporter.ToText(Find(a.Id))); return null; });
        Ask<ExportArgs>("transcript.export", a => Export(Find(a.Id), a.Format));
        AskAsync<RunArgs>("prompt.run", (a, view) =>
        {
            var prompt = Library.Prompts(PromptCategory.Result).First(p => p.Id == a.Prompt);
            return StreamAsync(view, a.Stream, (onText, ct) => _services.Ai.RunPromptAsync(Find(a.Id), prompt, onText, ct));
        });
        AskAsync<AskArgs>("ask", (a, view) => StreamAsync(view, a.Stream, (onText, ct) => _services.Ai.AskAsync(Find(a.Id), a.Question, onText, ct)));
        Do<IdArgs>("chat.clear", a => Library.ClearChat(a.Id));
        Do<IdArgs>("result.delete", a => Library.DeleteResult(a.Id));
        AskAsync<TextArgs>("copy", async (a, _) => { await _services.Inserter.CopyAsync(a.Text ?? ""); return null; });

        Ask<SearchArgs>("dictations", a => Library.Dictations(a.Search).Select(d => new { d.Id, d.Text, d.CreatedAt, d.WordCount, d.App }).ToList());
        On("dictation.stats", () =>
        {
            var stats = Library.Stats();
            var today = DateOnly.FromDateTime(DateTime.Now);
            return new
            {
                stats.Count, stats.Words, stats.WordsPerMinute, Streak = stats.StreakDays(today),
                Days = Enumerable.Range(0, DaysShown).Select(n => today.AddDays(n - DaysShown + 1))
                    .Select(d => new { Date = d, Words = stats.WordsByDay.GetValueOrDefault(d) }).ToList(),
            };
        });
        Do<IdArgs>("dictation.delete", a => Library.DeleteDictation(a.Id));
        On("dictation.clear", () => { Library.ClearDictations(); return null; });

        Ask<CategoryArgs>("prompts", a => Library.Prompts(a.Category).Select(p => new { p.Id, p.Name, p.Content, p.Category, p.IsBuiltIn, p.AutoRun, p.Shortcut, Keys = KeyGesture.Display(p.Shortcut) }).ToList());
        Ask<PromptArgs>("prompt.save", a =>
        {
            if (a.Name.Trim().Length == 0 || a.Content.Trim().Length == 0) throw new InvalidOperationException("Add a name and instructions first.");
            var existing = a.Id is { } id ? Library.Prompts(a.Category).FirstOrDefault(p => p.Id == id) : null;
            return SavePrompt((existing ?? new Prompt(Guid.NewGuid(), "", "", a.Category)) with { Name = a.Name.Trim(), Content = a.Content.Trim(), AutoRun = a.AutoRun, Shortcut = a.Shortcut });
        });
        Ask<IdArgs>("prompt.restore", a => SavePrompt(BuiltInPrompts.All.First(p => p.Id == a.Id)));
        Do<IdArgs>("prompt.delete", a => { Library.DeletePrompt(a.Id); _app.ApplyShortcuts(); });

        On("vocabulary", () => new { Words = Library.Words(), Snippets = Library.Snippets() });
        Do<WordArgs>("word.save", a =>
        {
            if (a.Word.Trim().Length == 0) throw new InvalidOperationException("Type the word first.");
            Library.SaveWord(new CustomWord(a.Word.Trim(), string.IsNullOrWhiteSpace(a.Replacement) ? null : a.Replacement.Trim(), a.IsEnabled) { Id = a.Id ?? Guid.NewGuid() });
        });
        Do<IdArgs>("word.delete", a => Library.DeleteWord(a.Id));
        Do<SnippetArgs>("snippet.save", a =>
        {
            if (a.Trigger.Trim().Length == 0 || (a.Action is null && a.Expansion.Length == 0)) throw new InvalidOperationException("Fill in every box first.");
            Library.SaveSnippet(new TextSnippet(a.Trigger.Trim(), a.Expansion, a.IsEnabled, a.Action) { Id = a.Id ?? Guid.NewGuid() });
        });
        Do<IdArgs>("snippet.delete", a => Library.DeleteSnippet(a.Id));
        Ask<TextArgs>("vocabulary.try", a =>
        {
            var s = _services.Settings.Current;
            var result = TextPipeline.Process(a.Text ?? "", Library.Words(), Library.Snippets(), new TextPipelineOptions(s.InsertionStyle, s.SpokenPunctuation, s.RemoveUm));
            return new { result.Text, PressesEnter = result.PostPasteAction is not null };
        });
    }

    private Transcript Find(Guid id) => Library.Transcript(id) ?? throw new InvalidOperationException("This transcript has been deleted.");

    private object Describe(Transcript t)
    {
        var paragraphs = Segments.Paragraphs(t.Words);
        return new
        {
            t.Id, t.Title, t.Kind, t.Status, t.Error, t.CreatedAt, t.DurationSeconds, t.SourceUrl, t.IsFavorite, t.Notes, t.SpeakerCount,
            Speakers = paragraphs.Where(p => p.Speaker is not null).GroupBy(p => p.Speaker!).Select(g => new
            {
                Id = g.Key, Name = t.SpeakerName(g.Key), Seconds = g.Sum(p => p.End - p.Start), IsMe = g.Key == MeetingMerger.Me,
            }).ToList(),
            Paragraphs = paragraphs.Select(p => new { p.Speaker, p.Start, p.End, Words = p.Words.Select(w => new object[] { w.Text, w.Start, w.End }) }).ToList(),
            HasMedia = File.Exists(t.PlayablePath),
            DeletesRecording = ManagedFiles(t) is not null,
            Results = Enumerable.Reverse(Library.Results(t.Id)).Select(r => new { r.Id, r.PromptName, r.Content }).ToList(),
            Chat = Library.Chat(t.Id).Select(m => new { m.Id, IsUser = m.Role == "user", m.Content }).ToList(),
        };
    }

    private object SavePrompt(Prompt prompt)
    {
        Library.SavePrompt(prompt);
        _app.ApplyShortcuts();
        return new { prompt.Id, Clash = _app.ShortcutConflicts.Any(c => c.StartsWith($"{prompt.Name} (", StringComparison.Ordinal)) };
    }

    /// <summary>Returns the name of the saved file, or null when the user cancelled.</summary>
    private string? Export(Transcript t, string format)
    {
        var dialog = new SaveFileDialog { FileName = Exporter.FileName(t.Title), DefaultExt = format, Filter = $"{format.ToUpperInvariant()} file|*.{format}" };
        if (dialog.ShowDialog(_app.MainWindow) != true) return null;
        var results = Library.Results(t.Id);
        try
        {
            switch (format)
            {
                case "txt": File.WriteAllText(dialog.FileName, Exporter.ToText(t)); break;
                case "md": File.WriteAllText(dialog.FileName, Exporter.ToMarkdown(t, results)); break;
                case "docx": File.WriteAllBytes(dialog.FileName, Exporter.ToDocx(t, results)); break;
                case "pdf": PdfExporter.Save(t, results, dialog.FileName); break;
                case "srt": File.WriteAllText(dialog.FileName, Exporter.ToSrt(t)); break;
                case "vtt": File.WriteAllText(dialog.FileName, Exporter.ToVtt(t)); break;
                case "json": File.WriteAllText(dialog.FileName, Exporter.ToJson(t, results)); break;
                default: throw new InvalidOperationException($"Unknown format \"{format}\".");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Could not save the file. It may be open in another app. ({e.Message})", e);
        }
        return Path.GetFileName(dialog.FileName);
    }

    private static void ShowFile(Transcript t)
    {
        var path = t.PlayablePath;
        if (!File.Exists(path) && !Directory.Exists(path)) throw new InvalidOperationException("The file has been moved or deleted.");
        Process.Start("explorer.exe", $"/select,\"{path}\"");
    }

    private void Delete(Transcript t)
    {
        var managed = ManagedFiles(t);
        Library.DeleteTranscript(t.Id);
        try
        {
            if (Directory.Exists(managed)) Directory.Delete(managed, true);
            else if (File.Exists(managed)) File.Delete(managed);
        }
        catch (IOException) { _app.ShowNotice("The transcript was deleted, but its audio is still in use and was left behind."); }
    }

    /// <summary>The audio this app created, or null when the transcript came from the user's own file.</summary>
    private static string? ManagedFiles(Transcript t) => t.Kind switch
    {
        TranscriptKind.Meeting => t.SourcePath,
        TranscriptKind.Url => t.AudioPath,
        _ => null,
    };

    // ---- Playback

    /// <summary>The page plays most files directly. Formats it does not know, such as .wma, are converted to a temporary .wav first.</summary>
    public async Task<string?> MediaPathAsync(Guid id, bool converted, CancellationToken ct)
    {
        if (Library.Transcript(id)?.PlayablePath is not { } path || !File.Exists(path)) return null;
        if (!converted) return path;
        var copy = Path.Combine(_convertedFolder, $"{id}.wav");
        if (File.Exists(copy)) return copy;
        ForgetConverted(); // one at a time, because they are large
        Directory.CreateDirectory(_convertedFolder);
        await Task.Run(() => _services.Media.ConvertToWav(path, copy, ct), ct);
        return copy;
    }

    private void ForgetConverted()
    {
        try { if (Directory.Exists(_convertedFolder)) Directory.Delete(_convertedFolder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
