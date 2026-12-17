using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform.Audio;

// Results go to standard output and everything else to standard error, so output can be piped safely.
Console.OutputEncoding = new UTF8Encoding(false);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

try { return await Cli.RunAsync(args, stop.Token); }
catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
catch (UsageException e) { Console.Error.WriteLine($"{e.Message}\nRun \"windowparakeet-cli help\" for usage."); return 2; }
catch (Exception e) { Console.Error.WriteLine($"Error: {e.Message}"); return 1; }

internal sealed class UsageException(string message) : Exception(message);

internal static class Cli
{
    private const string Help = """
        WindowParakeet command line. Speech is recognised on this PC. It shares its library with the app.

        windowparakeet-cli transcribe <file, folder or link>...   Transcribe audio, video or a web link
            --format txt|md|srt|vtt|json   Output format (default txt)
            --output-dir <folder>          Write one file per input instead of printing
            --speakers <1-20>              How many people are speaking, if you know
            --no-history                   Do not add it to the library
        windowparakeet-cli list [--search <text>] [--meetings]    List transcripts in the library
        windowparakeet-cli show <id> [--format ...]               Print one transcript. The start of an id is enough
        windowparakeet-cli dictations [--search <text>]           List dictation history
        windowparakeet-cli clean <text>                           Show how dictated text would be cleaned up
        windowparakeet-cli models                                 List speech models
        windowparakeet-cli models download <id>                   Download a speech model
        windowparakeet-cli health                                 Check that everything is in place

        Add --json to list, dictations, models and health for machine-readable output.
        Exit codes: 0 worked, 1 failed, 2 wrong usage, 130 cancelled.
        """;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        var options = new Options(args);
        return options.Command switch
        {
            "transcribe" => TranscribeAsync(options, ct),
            "list" => Task.FromResult(List(options)),
            "show" => Task.FromResult(Show(options)),
            "dictations" => Task.FromResult(Dictations(options)),
            "clean" => Task.FromResult(Clean(options)),
            "models" => ModelsAsync(options, ct),
            "health" => Task.FromResult(Health(options)),
            "help" or "--help" or "-h" => Task.FromResult(Print(Help)),
            "--version" => Task.FromResult(Print(typeof(Cli).Assembly.GetName().Version!.ToString(3))),
            _ => throw new UsageException($"Unknown command \"{options.Command}\"."),
        };
    }

    private sealed class Options
    {
        private static readonly string[] WithValue = ["--format", "--output-dir", "--search", "--speakers"];
        private static readonly string[] Switches = ["--json", "--no-history", "--meetings"];
        private readonly Dictionary<string, string> _values = [];

        public string Command { get; }
        public List<string> Items { get; } = [];

        public Options(string[] args)
        {
            Command = args.FirstOrDefault() ?? "help";
            for (var i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal)) Items.Add(args[i]);
                else if (Switches.Contains(args[i])) _values[args[i]] = "";
                else if (!WithValue.Contains(args[i])) throw new UsageException($"Unknown option {args[i]}.");
                else if (i + 1 == args.Length) throw new UsageException($"{args[i]} needs a value.");
                else { _values[args[i]] = args[i + 1]; i++; }
            }
        }

        public bool Has(string name) => _values.ContainsKey(name);
        public string? Get(string name) => _values.GetValueOrDefault(name);
        public int? Speakers => Get("--speakers") is not { } text ? null
            : int.TryParse(text, out var count) && count is >= 1 and <= 20 ? count : throw new UsageException("--speakers needs a number from 1 to 20.");
        public string Format => Get("--format") is not { } f ? "txt"
            : f is "txt" or "md" or "srt" or "vtt" or "json" ? f : throw new UsageException($"Unknown format \"{f}\".");
    }

    private static int Print(string text) { Console.WriteLine(text); return 0; }
    private static LibraryStore Library() => new(AppPaths.Database);

    private static string Render(Transcript t, string format) => format switch
    {
        "md" => Exporter.ToMarkdown(t), "srt" => Exporter.ToSrt(t), "vtt" => Exporter.ToVtt(t), "json" => Exporter.ToJson(t), _ => Exporter.ToText(t),
    };

    private static async Task<int> TranscribeAsync(Options options, CancellationToken ct)
    {
        if (options.Items.Count == 0) throw new UsageException("Name a file, folder or link to transcribe.");
        var (format, speakers) = (options.Format, options.Speakers);
        var inputs = options.Items.SelectMany(i => Directory.Exists(i) ? Directory.EnumerateFiles(i).Where(MediaFiles.IsSupported).Order() : (IEnumerable<string>)[i]).ToList();

        var settings = new SettingsStore(AppPaths.Settings);
        var catalog = new ModelCatalog(AppPaths.Models);
        var model = ModelCatalog.Get(settings.Current.SpeechModel);
        if (!catalog.IsInstalled(model)) throw new InvalidOperationException($"Download the speech model first: windowparakeet-cli models download {model.Id}");

        // Without history, the work still needs a library, so it gets a temporary one that is deleted afterwards.
        var temporary = options.Has("--no-history") ? Directory.CreateTempSubdirectory("windowparakeet") : null;
        try
        {
            var library = temporary is null ? Library() : new LibraryStore(Path.Combine(temporary.FullName, "library.db"));
            if (temporary is not null) foreach (var word in Library().Words()) library.SaveWord(word);
            var media = new MediaFiles();
            using var speech = new SpeechScheduler(() => new ParakeetEngine(catalog.FolderOf(model), model.Id));
            using var service = new TranscriptionService(library, settings, speech, media, new SherpaDiarizer(catalog), media,
                new MediaDownloader(temporary is null ? AppPaths.Media : temporary.FullName, AppPaths.Tools));

            var failed = 0;
            foreach (var input in inputs)
            {
                if (!MediaDownloader.IsLink(input) && !File.Exists(input)) { Console.Error.WriteLine($"{input}: file not found"); failed++; continue; }
                var result = await RunOneAsync(service, input, speakers, ct);
                if (result.Status == TranscriptStatus.Failed) { Console.Error.WriteLine($"{input}: {result.Error}"); failed++; continue; }

                if (options.Get("--output-dir") is { } folder)
                {
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, $"{Exporter.FileName(result.Title)}.{format}");
                    for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{Exporter.FileName(result.Title)} ({n}).{format}");
                    await File.WriteAllTextAsync(path, Render(result, format), CancellationToken.None);
                    Console.WriteLine(path);
                }
                else
                {
                    if (inputs.Count > 1 && format != "json") Console.WriteLine($"=== {result.Title}");
                    Console.WriteLine(Render(result, format));
                }
            }
            return failed > 0 ? 1 : 0;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            temporary?.Delete(true);
        }
    }

    private static async Task<Transcript> RunOneAsync(TranscriptionService service, string input, int? speakers, CancellationToken ct)
    {
        var done = new TaskCompletionSource<Transcript>(TaskCreationOptions.RunContinuationsAsynchronously);
        var last = "";
        void OnProgress(JobProgress p)
        {
            var text = $"{p.Stage}{(p.Fraction is { } f ? $" {f:P0}" : "")}";
            if (text == last || Console.IsErrorRedirected) return;
            Console.Error.Write($"\r{text,-40}");
            last = text;
        }
        void OnFinished(Transcript t) => done.TrySetResult(t);
        service.Progress += OnProgress;
        service.Finished += OnFinished;
        try
        {
            var job = MediaDownloader.IsLink(input) ? service.AddUrl(input, speakers) : service.AddFile(input, speakers);
            await using var cancel = ct.Register(() => service.Cancel(job.Id));
            var result = await done.Task;
            ct.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            service.Progress -= OnProgress;
            service.Finished -= OnFinished;
            if (last.Length > 0) Console.Error.Write($"\r{"",-40}\r");
        }
    }

    private static int List(Options options)
    {
        var rows = Library().Transcripts(options.Get("--search"), options.Has("--meetings") ? TranscriptKind.Meeting : null);
        if (options.Has("--json"))
            return Print(JsonSerializer.Serialize(rows.Select(t => new { t.Id, t.Title, Kind = t.Kind.ToString().ToLowerInvariant(), Status = t.Status.ToString().ToLowerInvariant(), t.CreatedAt, t.DurationSeconds }), Json));
        foreach (var t in rows) Console.WriteLine($"{t.Id.ToString()[..8]}  {t.CreatedAt:yyyy-MM-dd HH:mm}  {Exporter.Clock(t.DurationSeconds),8}  {t.Title}");
        return 0;
    }

    private static int Show(Options options)
    {
        if (options.Items is not [{ Length: >= 4 } id]) throw new UsageException("Give one id, at least four characters long.");
        var library = Library();
        return library.Transcripts(limit: int.MaxValue).Where(t => t.Id.ToString().StartsWith(id, StringComparison.OrdinalIgnoreCase)).ToList() switch
        {
            [var match] => Print(Render(library.Transcript(match.Id)!, options.Format)),
            [] => throw new InvalidOperationException($"No transcript has an id starting with {id}."),
            _ => throw new InvalidOperationException($"More than one transcript starts with {id}. Give more of the id."),
        };
    }

    private static int Dictations(Options options)
    {
        var rows = Library().Dictations(options.Get("--search"));
        if (options.Has("--json")) return Print(JsonSerializer.Serialize(rows, Json));
        foreach (var d in rows) Console.WriteLine($"{d.CreatedAt:yyyy-MM-dd HH:mm}  {d.Text.ReplaceLineEndings(" ")}");
        return 0;
    }

    private static int Clean(Options options)
    {
        var (library, s) = (Library(), new SettingsStore(AppPaths.Settings).Current);
        return Print(TextPipeline.Process(string.Join(' ', options.Items), library.Words(), library.Snippets(),
            new TextPipelineOptions(s.InsertionStyle, s.SpokenPunctuation, s.RemoveUm)).Text);
    }

    private static async Task<int> ModelsAsync(Options options, CancellationToken ct)
    {
        var catalog = new ModelCatalog(AppPaths.Models);
        if (options.Items is ["download", var id])
        {
            var model = ModelCatalog.All.FirstOrDefault(m => m.Id == id) ?? throw new UsageException($"Unknown model \"{id}\".");
            var shown = -1;
            await catalog.InstallAsync(model, f =>
            {
                if ((int)(f * 100) == shown || Console.IsErrorRedirected) return;
                Console.Error.Write($"\r{model.Name} {shown = (int)(f * 100)}%  ");
            }, ct);
            Console.Error.WriteLine();
            return Print($"{model.Name} is installed.");
        }
        if (options.Items.Count > 0) throw new UsageException("Use \"models\" or \"models download <id>\".");
        if (options.Has("--json")) return Print(JsonSerializer.Serialize(ModelCatalog.All.Select(m => new { m.Id, m.Name, m.Description, m.Bytes, Installed = catalog.IsInstalled(m) }), Json));
        foreach (var m in ModelCatalog.All) Console.WriteLine($"{m.Id,-12}  {(catalog.IsInstalled(m) ? "installed" : $"{m.Bytes / 1e6:F0} MB"),-10}  {m.Description}");
        return 0;
    }

    private static int Health(Options options)
    {
        var catalog = new ModelCatalog(AppPaths.Models);
        var speech = catalog.IsInstalled(ModelCatalog.Get(new SettingsStore(AppPaths.Settings).Current.SpeechModel));
        var microphones = 0;
        try { microphones = AudioCapture.Microphones().Count; } catch (System.Runtime.InteropServices.COMException) { }
        Library();
        if (options.Has("--json"))
            Print(JsonSerializer.Serialize(new { Ok = speech, SpeechModel = speech, SpeakerModel = catalog.IsInstalled(ModelCatalog.Get(ModelCatalog.Speakers)), Microphones = microphones, AppPaths.Home, AppPaths.Models }, Json));
        else
            Print($"Speech model:   {(speech ? "ready" : "not downloaded")}\nSpeaker labels: {(catalog.IsInstalled(ModelCatalog.Get(ModelCatalog.Speakers)) ? "ready" : "not downloaded (optional)")}\n" +
                $"Microphones:    {microphones}\nData:           {AppPaths.Home}\nModels:         {AppPaths.Models}");
        return speech ? 0 : 1;
    }
}
