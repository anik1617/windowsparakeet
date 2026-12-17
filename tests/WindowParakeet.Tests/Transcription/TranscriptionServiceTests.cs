using System.Text.Json;
using Microsoft.Data.Sqlite;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Tests.Transcription;

public sealed class TranscriptionServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;
    private readonly LibraryStore _library;
    private readonly FakeAudio _audio = new();
    private readonly FakeDiarizer _diarizer = new();
    private readonly SpeechScheduler _speech = new(() => new LengthEngine());
    private TranscriptionService? _service;

    public TranscriptionServiceTests() => _library = new LibraryStore(Path.Combine(_dir, "t.db"));

    public void Dispose()
    {
        _audio.Gate.Set();
        _service?.Dispose();
        _speech.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private TranscriptionService Service() => _service ??= new TranscriptionService(_library,
        new SettingsStore(Path.Combine(_dir, "s.json")), _speech, _audio, _diarizer, _audio, new MediaDownloader(_dir, _dir));

    private async Task<Transcript> RunAsync(Func<TranscriptionService, Transcript> add)
    {
        var done = new TaskCompletionSource<Transcript>();
        var service = Service();
        service.Finished += done.SetResult;
        add(service);
        return await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task TranscribesAFileWithSpeakersAndCustomWords()
    {
        _library.SaveWord(new CustomWord("second", "SECOND"));
        var done = await RunAsync(s => s.AddFile(@"C:\audio\talk.mp3"));
        Assert.Equal((TranscriptStatus.Completed, "talk", "1 SECOND"), (done.Status, done.Title, done.Text));
        Assert.Equal(["Speaker 1", "Speaker 1"], done.Words.Select(w => w.Speaker));
    }

    [Fact]
    public async Task SpeakerFailureKeepsTheTranscript()
    {
        _diarizer.Fails = true;
        var done = await RunAsync(s => s.AddFile("talk.mp3"));
        Assert.Equal((TranscriptStatus.Completed, "1 second"), (done.Status, done.Text));
    }

    [Fact]
    public async Task UnreadableFileExplainsWhy()
    {
        _audio.Error = "damaged";
        var done = await RunAsync(s => s.AddFile("bad.mp3"));
        Assert.Equal((TranscriptStatus.Failed, "damaged"), (done.Status, done.Error));
    }

    [Fact]
    public async Task MeetingMergesBothTracks()
    {
        File.WriteAllText(Path.Combine(_dir, MeetingFiles.Microphone), "");
        File.WriteAllText(Path.Combine(_dir, MeetingFiles.System), "");
        _audio.Seconds = path => path.EndsWith("system.wav", StringComparison.Ordinal) ? 5 : 2;
        var done = await RunAsync(s => s.Add(new Transcript { Kind = TranscriptKind.Meeting, SourcePath = _dir, Title = "Standup" }));
        Assert.Equal(TranscriptStatus.Completed, done.Status);
        Assert.Equal(["Me", "Speaker 1"], done.Words.Select(w => w.Speaker).Distinct().Order());
        Assert.Equal((5.0, "playback.m4a"), (done.DurationSeconds, done.AudioPath));
    }

    [Fact]
    public async Task SpeakerCountReachesTheDetectorAndIsRemembered()
    {
        var done = await RunAsync(s => s.AddFile("talk.mp3", 3));
        Assert.Equal((3, 3), (_diarizer.Asked, done.SpeakerCount));
    }

    [Fact]
    public async Task OnePersonIsNeverSplit()
    {
        _diarizer.Fails = true; // not even needed
        var done = await RunAsync(s => s.AddFile("talk.mp3", 1));
        Assert.All(done.Words, w => Assert.Equal("Speaker 1", w.Speaker));
    }

    [Fact]
    public async Task CheckingSpeakersAgainKeepsCorrectionsAndTheUsersOwnWords()
    {
        File.WriteAllText(Path.Combine(_dir, MeetingFiles.System), "");
        Word Said(string text, double at, string who) => new(text, at, at + 0.5) { Speaker = who };
        var t = new Transcript
        {
            Kind = TranscriptKind.Meeting, Status = TranscriptStatus.Completed, SourcePath = _dir, Text = "x",
            Words = [Said("corrected", 0, "Speaker 1"), Said("mine", 1, "Me"), Said("reply", 2, "Speaker 1")],
            SpeakerNames = new Dictionary<string, string> { ["Speaker 1"] = "Ana" },
        };
        _library.AddTranscript(t);
        _diarizer.Turns = [new(0, 1.5, 8), new(1.9, 3, 4)];
        await Service().RedetectSpeakersAsync(t.Id, 2, default);

        var saved = _library.Transcript(t.Id)!;
        Assert.Equal(["corrected:Speaker 1", "mine:Me", "reply:Speaker 2"], saved.Words.Select(w => $"{w.Text}:{w.Speaker}"));
        Assert.Equal((2, 0), (saved.SpeakerCount, saved.SpeakerNames.Count));
    }

    [Fact]
    public async Task MissingAudioLeavesTheSpeakersAlone()
    {
        var t = new Transcript { Status = TranscriptStatus.Completed, SourcePath = Path.Combine(_dir, "gone.mp3"), Words = [new Word("a", 0, 1) { Speaker = "Speaker 1" }] };
        _library.AddTranscript(t);
        await Assert.ThrowsAsync<FileNotFoundException>(() => Service().RedetectSpeakersAsync(t.Id, 2, default));
        Assert.Null(_library.Transcript(t.Id)!.SpeakerCount);
    }

    [Fact]
    public async Task CancelStopsAWaitingJob()
    {
        _audio.Gate.Reset();
        var finished = new List<Transcript>();
        var both = new TaskCompletionSource();
        var service = Service();
        service.Finished += t => { finished.Add(t); if (finished.Count == 2) both.SetResult(); };
        service.AddFile("first.mp3");
        var second = service.AddFile("second.mp3");
        service.Cancel(second.Id);
        _audio.Gate.Set();
        await both.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(TranscriptStatus.Completed, finished[0].Status);
        Assert.Equal((TranscriptStatus.Failed, "Cancelled"), (finished[1].Status, finished[1].Error));
    }

    [Fact]
    public async Task InterruptedWorkResumes()
    {
        _library.AddTranscript(new Transcript { Title = "cut short", SourcePath = "x.mp3" });
        var done = await RunAsync(s => { s.ResumeInterrupted(); return null!; });
        Assert.Equal(("cut short", TranscriptStatus.Completed), (done.Title, done.Status));
    }

    [Theory]
    [InlineData("https://podcasts.apple.com/us/podcast/show/id123?i=456", "123", "456")]
    [InlineData("https://podcasts.apple.com/us/podcast/show/id123", "123", null)]
    public void ReadsApplePodcastLinks(string url, string show, string? episode) =>
        Assert.Equal((show, episode), MediaDownloader.ParseApplePodcast(url));

    [Fact]
    public void FindsPodcastEpisodes()
    {
        using var json = JsonDocument.Parse("""
            {"results":[{"trackId":1,"trackName":"The show"},{"trackId":7,"trackName":"Ep 7","episodeUrl":"https://x/7.mp3"},
            {"trackId":6,"trackName":"Ep 6","episodeUrl":"https://x/6.mp3"}]}
            """);
        Assert.Equal(("Ep 6", "https://x/6.mp3"), MediaDownloader.FindEpisode(json.RootElement, "6"));
        Assert.Equal("Ep 7", MediaDownloader.FindEpisode(json.RootElement, null)!.Value.Title);
        Assert.Null(MediaDownloader.FindEpisode(json.RootElement, "99"));
    }

    [Fact]
    public void ReadsYtDlpOutput()
    {
        Assert.Null(MediaDownloader.ParseApplePodcast("https://youtube.com/watch?v=id123"));
        Assert.Equal(0.423, MediaDownloader.ParsePercent("PROGRESS  42.3%")!.Value, 4);
        Assert.Null(MediaDownloader.ParsePercent("PROGRESS N/A"));
        Assert.Equal("Video unavailable", MediaDownloader.Explain("WARNING: x\nERROR: Video unavailable\n"));
        Assert.False(MediaDownloader.IsLink("file:///C:/x.mp3"));
        Assert.False(MediaDownloader.IsLink("--exec calc"));
    }

    /// <summary>Produces one "N second" pair per call, so tests can tell tracks apart by length.</summary>
    private sealed class LengthEngine : ISpeechEngine
    {
        public string Id => "fake";
        public SpeechResult Transcribe(ReadOnlySpan<float> samples)
        {
            var seconds = samples.Length / 16000;
            return new($"{seconds} second", [new($"{seconds}", 0, 0.4), new("second", 0.5, 0.9)], seconds);
        }
        public void Dispose() { }
    }

    private sealed class FakeAudio : IAudioDecoder, IMeetingAudio
    {
        public Func<string, int> Seconds = _ => 1;
        public string? Error;
        public readonly ManualResetEventSlim Gate = new(true);
        public float[] Decode(string path, CancellationToken ct)
        {
            Gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            return Error is null ? new float[16000 * Seconds(path)] : throw new InvalidDataException(Error);
        }
        public string? CreatePlayback(string folder) => "playback.m4a";
    }

    private sealed class FakeDiarizer : IDiarizer
    {
        public bool Fails;
        public bool IsAvailable => true;
        public int? Asked;
        public IReadOnlyList<SpeakerTurn>? Turns;
        public IReadOnlyList<SpeakerTurn> Diarize(float[] samples, int? speakers, CancellationToken ct)
        {
            Asked = speakers;
            return Turns ?? Default();
        }
        private IReadOnlyList<SpeakerTurn> Default() =>
            Fails ? throw new InvalidOperationException("model broke") : [new(0, 100, 3)];
    }
}
