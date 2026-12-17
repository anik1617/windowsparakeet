using Microsoft.Data.Sqlite;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Tests.Data;

public sealed class StoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;

    private LibraryStore Store() => new(Path.Combine(_dir, "test.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private static DictationEntry Say(string text, DateTimeOffset? at = null) =>
        new(Guid.NewGuid(), at ?? DateTimeOffset.Now, 6000, text, text, "notepad", 10);

    [Fact]
    public void StatsOutliveHistory()
    {
        var store = Store();
        store.AddDictation(Say("kept"), keepHistory: true);
        store.AddDictation(Say("private"), keepHistory: false);
        store.AddDictation(Say("yesterday", DateTimeOffset.Now.AddDays(-1)), keepHistory: true);
        Assert.Equal(["kept", "yesterday"], store.Dictations().Select(d => d.Text));

        store.ClearDictations();
        var stats = store.Stats();
        Assert.Equal((3, 30L), (stats.Count, stats.Words));
        Assert.Equal(100, stats.WordsPerMinute, 3);
        Assert.Equal(2, stats.StreakDays(DateOnly.FromDateTime(DateTime.Now)));
    }

    [Fact]
    public void DictationSearchTreatsWildcardsLiterally()
    {
        var store = Store();
        store.AddDictation(Say("100% done"), true);
        store.AddDictation(Say("nothing"), true);
        Assert.Single(store.Dictations("0%"));
        Assert.Empty(store.Dictations("n_thing"));
    }

    [Fact]
    public void ResultsDoNotOverwriteEditsMadeWhileTranscribing()
    {
        var store = Store();
        var job = new Transcript { Title = "recording.mp3", Kind = TranscriptKind.File };
        store.AddTranscript(job);
        store.SetTitle(job.Id, "My title");
        store.SetFavorite(job.Id, true);

        Assert.True(store.SaveResult(job with
        {
            Status = TranscriptStatus.Completed, Text = "hello there", Words = [new Word("hello", 0, 1) { Speaker = "S1" }],
        }));
        var saved = store.Transcript(job.Id)!;
        Assert.Equal(("My title", true, "hello there", "S1"),
            (saved.Title, saved.IsFavorite, saved.Text, saved.Words[0].Speaker));
    }

    [Fact]
    public void FinishingADeletedTranscriptDoesNotBringItBack()
    {
        var store = Store();
        var job = new Transcript { Title = "x" };
        store.AddTranscript(job);
        store.DeleteTranscript(job.Id);
        Assert.False(store.SaveResult(job));
        Assert.Empty(store.Transcripts());
    }

    [Theory]
    [InlineData("design rev", 1)]
    [InlineData("\"design", 1)]
    [InlineData("design OR cats", 0)]
    [InlineData("-- *", 1)]
    public void SearchIsSafeAndMatchesPrefixes(string query, int expected)
    {
        var store = Store();
        store.AddTranscript(new Transcript { Title = "Standup", Text = "the design review went well" });
        Assert.Equal(expected, store.Transcripts(query).Count);
    }

    [Fact]
    public void SearchFollowsEdits()
    {
        var store = Store();
        var t = new Transcript { Title = "before" };
        store.AddTranscript(t);
        store.SetTitle(t.Id, "after");
        Assert.Empty(store.Transcripts("before"));
        Assert.Single(store.Transcripts("after"));
    }

    [Fact]
    public void DeletingATranscriptRemovesItsChatAndSummaries()
    {
        var store = Store();
        var t = new Transcript { Title = "x" };
        store.AddTranscript(t);
        store.AddResult(new PromptResult(Guid.NewGuid(), t.Id, "Summary", "s", DateTimeOffset.Now));
        store.AddChat(new ChatMessage(Guid.NewGuid(), t.Id, "user", "hi", DateTimeOffset.Now));
        store.DeleteTranscript(t.Id);
        Assert.Empty(store.Results(t.Id));
        Assert.Empty(store.Chat(t.Id));
    }

    [Fact]
    public void BuiltInPromptsAreSeededOnceAndEditsSurviveReopening()
    {
        var store = Store();
        Assert.Equal("Summary", store.Prompts(PromptCategory.Result)[0].Name);
        var polish = store.Prompts(PromptCategory.Transform)[0];
        Assert.Equal(("Polish", "Ctrl+Alt+1"), (polish.Name, polish.Shortcut));

        store.SavePrompt(polish with { Content = "mine" });
        Assert.Equal("mine", Store().Prompts(PromptCategory.Transform)[0].Content);
    }

    [Fact]
    public void LibrariesFromTheFirstVersionAreUpgradedWithoutLosingAnything()
    {
        var t = new Transcript { Title = "old", Text = "hello" };
        Store().AddTranscript(t);
        using (var db = new SqliteConnection($"Data Source={Path.Combine(_dir, "test.db")}"))
        {
            db.Open();
            using var downgrade = db.CreateCommand();
            downgrade.CommandText = "ALTER TABLE transcripts DROP COLUMN speaker_count; PRAGMA user_version=1;";
            downgrade.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools(); // an update always starts the app again, so no connection remembers the old layout
        var upgraded = Store();
        Assert.Equal(("old", "hello", null), (upgraded.Transcript(t.Id)!.Title, upgraded.Transcript(t.Id)!.Text, upgraded.Transcript(t.Id)!.SpeakerCount));
        Assert.Equal(6, upgraded.Prompts(PromptCategory.Result).Count); // built-in prompts are not added twice
    }

    [Fact]
    public void VocabularyRoundTrips()
    {
        var store = Store();
        store.SaveSnippet(new TextSnippet("press return", "", Action: KeyAction.Return));
        store.SaveWord(new CustomWord("kubernetes", "Kubernetes"));
        Assert.Equal(KeyAction.Return, store.Snippets().Single().Action);
        Assert.Equal("Kubernetes", store.Words().Single().Replacement);
    }

    [Fact]
    public void SettingsPersistAndRecoverFromDamage()
    {
        var path = Path.Combine(_dir, "settings.json");
        new SettingsStore(path).Update(s => s with { HoldToTalkKey = "F13" });
        Assert.Equal("F13", new SettingsStore(path).Current.HoldToTalkKey);

        File.WriteAllText(path, "{ nope");
        Assert.Equal("RightCtrl", new SettingsStore(path).Current.HoldToTalkKey);
        Assert.True(File.Exists(path + ".broken"));
    }
}
