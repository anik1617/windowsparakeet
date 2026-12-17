using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Core.Data;

/// <summary>Everything the user creates, kept in one local SQLite file.</summary>
public sealed class LibraryStore
{
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE dictations(
            id TEXT PRIMARY KEY, created_at TEXT NOT NULL, duration_ms INTEGER NOT NULL,
            raw_text TEXT NOT NULL, text TEXT NOT NULL, app TEXT, word_count INTEGER NOT NULL);
        CREATE INDEX dictations_created ON dictations(created_at);
        -- Totals live apart from history so clearing history, or turning it off, keeps the stats.
        CREATE TABLE dictation_days(
            day TEXT PRIMARY KEY, count INTEGER NOT NULL, words INTEGER NOT NULL, duration_ms INTEGER NOT NULL);
        CREATE TABLE transcripts(
            rowid INTEGER PRIMARY KEY, id TEXT NOT NULL UNIQUE, created_at TEXT NOT NULL, kind TEXT NOT NULL,
            status TEXT NOT NULL, title TEXT NOT NULL, source_path TEXT, source_url TEXT, audio_path TEXT,
            duration REAL NOT NULL DEFAULT 0, text TEXT NOT NULL DEFAULT '', words TEXT NOT NULL DEFAULT '[]',
            speaker_names TEXT NOT NULL DEFAULT '{}', notes TEXT NOT NULL DEFAULT '',
            favorite INTEGER NOT NULL DEFAULT 0, error TEXT);
        CREATE INDEX transcripts_created ON transcripts(created_at);
        CREATE VIRTUAL TABLE transcripts_fts USING fts5(title, text, notes, content='transcripts', content_rowid='rowid');
        CREATE TRIGGER transcripts_ai AFTER INSERT ON transcripts BEGIN
            INSERT INTO transcripts_fts(rowid, title, text, notes) VALUES (new.rowid, new.title, new.text, new.notes); END;
        CREATE TRIGGER transcripts_ad AFTER DELETE ON transcripts BEGIN
            INSERT INTO transcripts_fts(transcripts_fts, rowid, title, text, notes)
            VALUES ('delete', old.rowid, old.title, old.text, old.notes); END;
        CREATE TRIGGER transcripts_au AFTER UPDATE ON transcripts BEGIN
            INSERT INTO transcripts_fts(transcripts_fts, rowid, title, text, notes)
            VALUES ('delete', old.rowid, old.title, old.text, old.notes);
            INSERT INTO transcripts_fts(rowid, title, text, notes) VALUES (new.rowid, new.title, new.text, new.notes); END;
        CREATE TABLE custom_words(id TEXT PRIMARY KEY, word TEXT NOT NULL, replacement TEXT, enabled INTEGER NOT NULL);
        CREATE TABLE snippets(
            id TEXT PRIMARY KEY, trigger TEXT NOT NULL, expansion TEXT NOT NULL, action TEXT, enabled INTEGER NOT NULL);
        CREATE TABLE prompts(
            id TEXT PRIMARY KEY, name TEXT NOT NULL, content TEXT NOT NULL, category TEXT NOT NULL,
            built_in INTEGER NOT NULL, auto_run INTEGER NOT NULL, shortcut TEXT, sort_order INTEGER NOT NULL);
        CREATE TABLE prompt_results(
            id TEXT PRIMARY KEY, transcript_id TEXT NOT NULL REFERENCES transcripts(id) ON DELETE CASCADE,
            prompt_name TEXT NOT NULL, content TEXT NOT NULL, created_at TEXT NOT NULL);
        CREATE TABLE chat_messages(
            id TEXT PRIMARY KEY, transcript_id TEXT NOT NULL REFERENCES transcripts(id) ON DELETE CASCADE,
            role TEXT NOT NULL, content TEXT NOT NULL, created_at TEXT NOT NULL);
        """,
        "ALTER TABLE transcripts ADD COLUMN speaker_count INTEGER;",
    ];

    private readonly string _connectionString;

    /// <summary>Raised after any change, possibly from a background thread.</summary>
    public event Action? Changed;

    public LibraryStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, DefaultTimeout = 10,
        }.ToString();
        Migrate();
    }

    private void Migrate()
    {
        using var db = Open();
        Run(db, "PRAGMA journal_mode=WAL");
        using var version = Command(db, "PRAGMA user_version", []);
        var current = Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (current > Migrations.Length)
            throw new InvalidOperationException("This library was created by a newer version of WindowParakeet.");

        for (var i = current; i < Migrations.Length; i++)
        {
            using var tx = db.BeginTransaction();
            Run(db, Migrations[i]);
            if (i == 0) foreach (var prompt in BuiltInPrompts.All) SavePrompt(db, prompt);
            Run(db, $"PRAGMA user_version={i + 1}");
            tx.Commit();
        }
    }

    // ---- Dictations

    public void AddDictation(DictationEntry d, bool keepHistory)
    {
        using (var db = Open())
        {
            using var tx = db.BeginTransaction();
            if (keepHistory)
                Run(db, "INSERT INTO dictations VALUES ($id,$at,$ms,$raw,$text,$app,$words)",
                    ("$id", d.Id), ("$at", d.CreatedAt), ("$ms", d.DurationMs), ("$raw", d.RawText),
                    ("$text", d.Text), ("$app", d.App), ("$words", d.WordCount));
            Run(db, """
                INSERT INTO dictation_days VALUES ($day,1,$words,$ms) ON CONFLICT(day) DO UPDATE SET
                count=count+1, words=words+excluded.words, duration_ms=duration_ms+excluded.duration_ms
                """,
                ("$day", d.CreatedAt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("$words", d.WordCount), ("$ms", d.DurationMs));
            tx.Commit();
        }
        Changed?.Invoke();
    }

    public List<DictationEntry> Dictations(string? search = null, int limit = 200) => Query(
        @"SELECT * FROM dictations WHERE $q IS NULL OR text LIKE $q ESCAPE '\' ORDER BY created_at DESC LIMIT $n",
        r => new DictationEntry(Id(r, 0), At(r, 1), r.GetInt32(2), r.GetString(3), r.GetString(4), Str(r, 5), r.GetInt32(6)),
        ("$q", Like(search)), ("$n", limit));

    public void DeleteDictation(Guid id) => Change("DELETE FROM dictations WHERE id=$id", ("$id", id));
    public void ClearDictations() => Change("DELETE FROM dictations");

    public DictationStats Stats()
    {
        var days = Query("SELECT day, count, words, duration_ms FROM dictation_days", r => (
            Day: DateOnly.ParseExact(r.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Count: r.GetInt32(1), Words: r.GetInt32(2), Ms: r.GetInt64(3)));
        return new DictationStats(days.Sum(d => d.Count), days.Sum(d => (long)d.Words), days.Sum(d => d.Ms),
            days.ToDictionary(d => d.Day, d => d.Words));
    }

    // ---- Transcripts

    public void AddTranscript(Transcript t) => Change("""
        INSERT INTO transcripts(id,created_at,kind,status,title,source_path,source_url,audio_path,duration,text,words,
            speaker_names,notes,favorite,error,speaker_count)
        VALUES ($id,$at,$kind,$status,$title,$path,$url,$audio,$duration,$text,$words,$speakers,$notes,$fav,$error,$people)
        """,
        [.. ResultFields(t), ("$at", t.CreatedAt), ("$kind", t.Kind), ("$title", t.Title), ("$path", t.SourcePath),
            ("$url", t.SourceUrl), ("$speakers", JsonSerializer.Serialize(t.SpeakerNames)), ("$notes", t.Notes), ("$fav", t.IsFavorite), ("$people", t.SpeakerCount)]);

    /// <summary>
    /// Saves recognition output only. The title, notes, speaker names and favourite may have been edited while
    /// the job ran, so they are left alone. Returns false if the user deleted the transcript meanwhile.
    /// </summary>
    public bool SaveResult(Transcript t) => Change("""
        UPDATE transcripts SET status=$status, audio_path=$audio, duration=$duration, text=$text, words=$words, error=$error
        WHERE id=$id
        """, ResultFields(t)) > 0;

    private static (string, object?)[] ResultFields(Transcript t) =>
    [
        ("$id", t.Id), ("$status", t.Status), ("$audio", t.AudioPath), ("$duration", t.DurationSeconds),
        ("$text", t.Text), ("$words", JsonSerializer.Serialize(t.Words)), ("$error", t.Error),
    ];

    public Transcript? Transcript(Guid id) =>
        Query("SELECT * FROM transcripts WHERE id=$id", r => ReadTranscript(r, true), ("$id", id)).FirstOrDefault();

    /// <summary>Lists transcripts newest first. Word timings are left out to keep long lists quick.</summary>
    public List<Transcript> Transcripts(
        string? search = null, TranscriptKind? kind = null, bool favoritesOnly = false, int limit = 500)
    {
        var match = FtsQuery(search);
        var filter = match is null ? "" : "AND rowid IN (SELECT rowid FROM transcripts_fts WHERE transcripts_fts MATCH $q)";
        List<(string, object?)> args = [("$kind", kind), ("$fav", favoritesOnly), ("$n", limit)];
        if (match is not null) args.Add(("$q", match));
        return Query($"""
            SELECT * FROM transcripts WHERE ($kind IS NULL OR kind=$kind) AND ($fav=0 OR favorite=1) {filter}
            ORDER BY created_at DESC LIMIT $n
            """, r => ReadTranscript(r, false), [.. args]);
    }

    public void SetTitle(Guid id, string title) => SetField(id, "title", title);
    public void SetNotes(Guid id, string notes) => SetField(id, "notes", notes);
    public void SetFavorite(Guid id, bool favorite) => SetField(id, "favorite", favorite);
    public void SetSpeakerNames(Guid id, IReadOnlyDictionary<string, string> names) =>
        SetField(id, "speaker_names", JsonSerializer.Serialize(names));
    /// <summary>Saves a new speaker split. Names are cleared, because "Speaker 2" may now be someone else.</summary>
    public void SetSpeakers(Guid id, int? count, IReadOnlyList<Word> words) =>
        Change("UPDATE transcripts SET speaker_count=$c, words=$w, speaker_names='{}' WHERE id=$id",
            ("$id", id), ("$c", count), ("$w", JsonSerializer.Serialize(words)));
    public void SetStatus(Guid id, TranscriptStatus status, string? error = null) =>
        Change("UPDATE transcripts SET status=$v, error=$e WHERE id=$id", ("$id", id), ("$v", status), ("$e", error));
    public void SetEditedText(Guid id, string text, IReadOnlyList<Word> words) =>
        Change("UPDATE transcripts SET text=$t, words=$w WHERE id=$id",
            ("$id", id), ("$t", text), ("$w", JsonSerializer.Serialize(words)));
    public void DeleteTranscript(Guid id) => Change("DELETE FROM transcripts WHERE id=$id", ("$id", id));

    // The column name is always one of the constants above, never user input.
    private void SetField(Guid id, string column, object value) =>
        Change($"UPDATE transcripts SET {column}=$v WHERE id=$id", ("$id", id), ("$v", value));

    private static Transcript ReadTranscript(SqliteDataReader r, bool withWords)
    {
        string S(string column) => r.GetString(r.GetOrdinal(column));
        string? N(string column) => Str(r, r.GetOrdinal(column));
        return new Transcript
        {
            Id = Guid.Parse(S("id")),
            CreatedAt = At(r, r.GetOrdinal("created_at")),
            Kind = Enum.Parse<TranscriptKind>(S("kind")),
            Status = Enum.Parse<TranscriptStatus>(S("status")),
            Title = S("title"),
            SourcePath = N("source_path"),
            SourceUrl = N("source_url"),
            AudioPath = N("audio_path"),
            DurationSeconds = r.GetDouble(r.GetOrdinal("duration")),
            Text = S("text"),
            Words = withWords ? JsonSerializer.Deserialize<List<Word>>(S("words"))! : [],
            SpeakerCount = r.IsDBNull(r.GetOrdinal("speaker_count")) ? null : r.GetInt32(r.GetOrdinal("speaker_count")),
            SpeakerNames = JsonSerializer.Deserialize<Dictionary<string, string>>(S("speaker_names"))!,
            Notes = S("notes"),
            IsFavorite = r.GetInt32(r.GetOrdinal("favorite")) != 0,
            Error = N("error"),
        };
    }

    // ---- Vocabulary

    public List<CustomWord> Words() => Query(
        "SELECT id,word,replacement,enabled FROM custom_words ORDER BY word COLLATE NOCASE",
        r => new CustomWord(r.GetString(1), Str(r, 2), r.GetInt32(3) != 0) { Id = Id(r, 0) });

    public void SaveWord(CustomWord w) => Change("INSERT OR REPLACE INTO custom_words VALUES ($id,$w,$r,$e)",
        ("$id", w.Id), ("$w", w.Word), ("$r", w.Replacement), ("$e", w.IsEnabled));

    public void DeleteWord(Guid id) => Change("DELETE FROM custom_words WHERE id=$id", ("$id", id));

    public List<TextSnippet> Snippets() => Query(
        "SELECT id,trigger,expansion,action,enabled FROM snippets ORDER BY trigger COLLATE NOCASE",
        r => new TextSnippet(r.GetString(1), r.GetString(2), r.GetInt32(4) != 0,
            Str(r, 3) is { } action ? Enum.Parse<KeyAction>(action) : null) { Id = Id(r, 0) });

    public void SaveSnippet(TextSnippet s) => Change("INSERT OR REPLACE INTO snippets VALUES ($id,$t,$x,$a,$e)",
        ("$id", s.Id), ("$t", s.Trigger), ("$x", s.Expansion), ("$a", s.Action), ("$e", s.IsEnabled));

    public void DeleteSnippet(Guid id) => Change("DELETE FROM snippets WHERE id=$id", ("$id", id));

    // ---- Prompts, results and chat

    public List<Prompt> Prompts(PromptCategory category) => Query("""
        SELECT id,name,content,category,built_in,auto_run,shortcut,sort_order FROM prompts
        WHERE category=$c ORDER BY sort_order, name
        """,
        r => new Prompt(Id(r, 0), r.GetString(1), r.GetString(2), Enum.Parse<PromptCategory>(r.GetString(3)),
            r.GetInt32(4) != 0, r.GetInt32(5) != 0, Str(r, 6), r.GetInt32(7)),
        ("$c", category));

    public void SavePrompt(Prompt prompt)
    {
        using (var db = Open()) SavePrompt(db, prompt);
        Changed?.Invoke();
    }

    private static void SavePrompt(SqliteConnection db, Prompt p) => Run(db,
        "INSERT OR REPLACE INTO prompts VALUES ($id,$n,$c,$k,$b,$a,$s,$o)",
        ("$id", p.Id), ("$n", p.Name), ("$c", p.Content), ("$k", p.Category), ("$b", p.IsBuiltIn),
        ("$a", p.AutoRun), ("$s", p.Shortcut), ("$o", p.SortOrder));

    public void DeletePrompt(Guid id) => Change("DELETE FROM prompts WHERE id=$id", ("$id", id));

    public List<PromptResult> Results(Guid transcriptId) => Query(
        "SELECT * FROM prompt_results WHERE transcript_id=$t ORDER BY created_at",
        r => new PromptResult(Id(r, 0), Id(r, 1), r.GetString(2), r.GetString(3), At(r, 4)), ("$t", transcriptId));

    public void AddResult(PromptResult p) => Change("INSERT INTO prompt_results VALUES ($id,$t,$n,$c,$at)",
        ("$id", p.Id), ("$t", p.TranscriptId), ("$n", p.PromptName), ("$c", p.Content), ("$at", p.CreatedAt));

    public void DeleteResult(Guid id) => Change("DELETE FROM prompt_results WHERE id=$id", ("$id", id));

    public List<ChatMessage> Chat(Guid transcriptId) => Query(
        "SELECT * FROM chat_messages WHERE transcript_id=$t ORDER BY created_at",
        r => new ChatMessage(Id(r, 0), Id(r, 1), r.GetString(2), r.GetString(3), At(r, 4)), ("$t", transcriptId));

    public void AddChat(ChatMessage m) => Change("INSERT INTO chat_messages VALUES ($id,$t,$r,$c,$at)",
        ("$id", m.Id), ("$t", m.TranscriptId), ("$r", m.Role), ("$c", m.Content), ("$at", m.CreatedAt));

    public void ClearChat(Guid transcriptId) =>
        Change("DELETE FROM chat_messages WHERE transcript_id=$t", ("$t", transcriptId));

    // ---- Plumbing

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        db.Open();
        return db;
    }

    private int Change(string sql, params (string, object?)[] args)
    {
        int rows;
        using (var db = Open()) rows = Run(db, sql, args);
        Changed?.Invoke();
        return rows;
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string, object?)[] args)
    {
        using var db = Open();
        using var command = Command(db, sql, args);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(read(reader));
        return rows;
    }

    private static int Run(SqliteConnection db, string sql, params (string, object?)[] args)
    {
        using var command = Command(db, sql, args);
        return command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, (string Name, object? Value)[] args)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value switch
            {
                null => DBNull.Value,
                Guid g => g.ToString(),
                Enum e => e.ToString(),
                bool b => b ? 1 : 0,
                // UTC in a fixed-width format, so text order is time order.
                DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture),
                _ => value,
            });
        }
        return command;
    }

    private static Guid Id(SqliteDataReader r, int i) => Guid.Parse(r.GetString(i));
    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static DateTimeOffset At(SqliteDataReader r, int i) =>
        DateTimeOffset.Parse(r.GetString(i), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToLocalTime();

    private static string? Like(string? search) => string.IsNullOrWhiteSpace(search)
        ? null
        : $"%{search.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";

    /// <summary>Quotes every term so search text is never read as FTS syntax. The last term matches as you type.</summary>
    internal static string? FtsQuery(string? search)
    {
        var terms = (search ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Any(char.IsLetterOrDigit))
            .Select(t => $"\"{t.Replace("\"", "\"\"")}\"")
            .ToArray();
        return terms.Length == 0 ? null : string.Join(' ', terms) + "*";
    }
}
