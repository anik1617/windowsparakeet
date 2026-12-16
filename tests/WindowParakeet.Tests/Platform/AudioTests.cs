using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Meetings;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;
using WindowParakeet.Platform;
using WindowParakeet.Platform.Audio;

namespace WindowParakeet.Tests.Platform;

public sealed class AudioTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;
    private string Track => Path.Combine(_dir, MeetingFiles.Microphone);
    public void Dispose() => Directory.Delete(_dir, true);

    private static float[] Tone(double seconds) =>
        Enumerable.Range(0, (int)(seconds * 16000)).Select(i => 0.5f * MathF.Sin(i * 0.2f)).ToArray();

    [Fact]
    public void GapsInAudioBecomeSilence()
    {
        using (var writer = new TrackWriter(Track))
        {
            writer.Write(Tone(1), 1);
            writer.Write(Tone(1), 5); // nothing arrived between 0:01 and 0:04
            writer.Finish(6);
        }
        var audio = new MediaFiles().Decode(Track, default);
        Assert.Equal(6 * 16000, audio.Length);
        Assert.True(audio[..16000].Max() > 0.4f);
        Assert.Equal(0, audio[(int)(1.1 * 16000)..(int)(3.9 * 16000)].Max());
        Assert.True(audio[(4 * 16000)..(5 * 16000)].Max() > 0.4f);
    }

    [Fact]
    public void SmallTimingJitterAddsNothing()
    {
        using var writer = new TrackWriter(Track);
        for (var i = 1; i <= 50; i++) writer.Write(Tone(0.1), i * 0.1 + (i % 2) * 0.1);
        Assert.Equal(5, writer.Seconds, 3);
    }

    [Fact]
    public void RecordingIsReadableAfterACrash()
    {
        using var writer = new TrackWriter(Track);
        writer.Write(Tone(12), 12);
        // Still open, as if the app had died here. Copied because the writer holds the file.
        var copy = Path.Combine(_dir, "copy.wav");
        File.Copy(Track, copy);
        Assert.True(new MediaFiles().Decode(copy, default).Length >= 10 * 16000);
    }

    [Fact]
    public void PlaybackFileMixesBothTracks()
    {
        foreach (var name in new[] { MeetingFiles.Microphone, MeetingFiles.System })
        {
            using var writer = new TrackWriter(Path.Combine(_dir, name));
            writer.Write(Tone(3), 3);
        }
        var media = new MediaFiles();
        var playback = media.CreatePlayback(_dir)!;
        Assert.EndsWith(MeetingFiles.Playback, playback);
        Assert.InRange(media.Decode(playback, default).Length / 16000.0, 2.8, 3.3);
    }

    [Fact]
    public void DamagedFilesGiveAClearMessage()
    {
        var path = Path.Combine(_dir, "broken.mp3");
        File.WriteAllText(path, "not audio");
        Assert.Contains(".mp3", Assert.Throws<InvalidDataException>(() => new MediaFiles().Decode(path, default)).Message);
    }

    [Fact]
    public void ExportsPdfWithUnusualText()
    {
        var path = Path.Combine(_dir, "t.pdf");
        var transcript = new Transcript { Title = "Zoë & 你好", Text = "x", Notes = "line one\nline two", Words = [new Word("Grüße", 0, 1) { Speaker = "Me" }] };
        PdfExporter.Save(transcript, [new PromptResult(Guid.NewGuid(), transcript.Id, "Summary", "- point", DateTimeOffset.Now)], path);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path)[..4]));
    }

    [Fact]
    public void SecretsAreEncryptedOnDisk()
    {
        var path = Path.Combine(_dir, "secrets.json");
        new SecretStore(path).Set("k", "sk-test-123");
        Assert.DoesNotContain("sk-test", File.ReadAllText(path));
        Assert.Equal("sk-test-123", new SecretStore(path).Get("k"));
        new SecretStore(path).Set("k", "");
        Assert.Null(new SecretStore(path).Get("k"));
    }

    [Fact]
    public void FindsMeetingsLostInACrash()
    {
        var library = new LibraryStore(Path.Combine(_dir, "db", "t.db"));
        var lost = Directory.CreateDirectory(Path.Combine(_dir, "meetings", "2026-01-02 10.00.00")).FullName;
        Directory.CreateDirectory(Path.Combine(_dir, "meetings", "empty"));
        using (var writer = new TrackWriter(Path.Combine(lost, MeetingFiles.System))) writer.Write(Tone(5), 5);

        var found = Assert.Single(MeetingRecorder.FindOrphans(Path.Combine(_dir, "meetings"), library));
        library.AddTranscript(found);
        Assert.Empty(MeetingRecorder.FindOrphans(Path.Combine(_dir, "meetings"), library));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    /// <summary>Runs the real model when it has been downloaded, and does nothing otherwise.</summary>
    [Fact]
    public async Task RealModelTranscribesWhileDictating()
    {
        var model = ModelCatalog.Get(ModelCatalog.DefaultSpeech);
        var catalog = new ModelCatalog(AppPaths.Models);
        if (!catalog.IsInstalled(model)) return;

        var speech = new MediaFiles().Decode(Path.Combine(catalog.FolderOf(model), "test_wavs", "en.wav"), default);
        var long_ = Enumerable.Repeat(speech, 12).SelectMany(s => s).ToArray();
        using var scheduler = new SpeechScheduler(() => new ParakeetEngine(catalog.FolderOf(model)));

        var background = scheduler.TranscribeAsync(long_, SpeechLane.Background);
        var dictation = await scheduler.TranscribeAsync(speech, SpeechLane.Dictation);
        Assert.Contains("what your country can do for you", dictation.Text);
        Assert.False(background.IsCompleted);

        var file = await background;
        // Punctuation may vary at the cuts between chunks, but no words may be lost.
        Assert.Equal(12, file.Text.Split("ask what you can do for your country").Length - 1
            + file.Text.Split("Ask what you can do for your country").Length - 1);
        Assert.Equal(12 * 17, file.Words.Count);
        Assert.InRange(file.Words[^1].End, long_.Length / 16000.0 - 2, long_.Length / 16000.0 + 1);
        Assert.Equal(file.Words.OrderBy(w => w.Start).Select(w => w.Start), file.Words.Select(w => w.Start));
    }
}
