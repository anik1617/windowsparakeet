using System.Collections.Concurrent;
using WindowParakeet.Core.Audio;
using WindowParakeet.Core.Meetings;
using WindowParakeet.Core.Speech;

namespace WindowParakeet.Tests.Meetings;

public sealed class LiveTranscriptTests : IDisposable
{
    private readonly FakeEngine _engine = new();
    private readonly SpeechScheduler _speech;
    private readonly LiveTranscript _live;
    private readonly ConcurrentQueue<LiveLine> _changes = new();

    public LiveTranscriptTests()
    {
        _speech = new SpeechScheduler(() => _engine);
        _live = new LiveTranscript(_speech);
        _live.LineChanged += _changes.Enqueue;
    }

    public void Dispose() { _live.Dispose(); _speech.Dispose(); }

    private static float[] Sound(double seconds, float volume = 0.3f) =>
        Enumerable.Range(0, (int)(seconds * 16000)).Select(i => volume * MathF.Sin(i * 0.3f)).ToArray();

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    [Fact]
    public async Task TextAppearsBeforeThePhraseEndsAndSettlesAtAPause()
    {
        _live.Add(MeetingSource.Microphone, Sound(0.6), 0);
        await Until(() => _changes.Any(l => !l.IsFinal));
        _live.Add(MeetingSource.Microphone, Sound(0.6), 0.6);
        _live.Add(MeetingSource.Microphone, new float[16000], 1.2);
        await Until(() => _changes.Any(l => l.IsFinal));

        var line = Assert.Single(_live.Lines); // the same line grew, rather than a second one being added
        Assert.Equal(("Me", true, 0.0), (line.Speaker, line.IsFinal, line.Start));
        Assert.Single(_changes.Select(l => l.Id).Distinct());
    }

    [Fact]
    public async Task PhraseSettlesWhenThePcGoesSilentAndSendsNothing()
    {
        _live.Add(MeetingSource.System, Sound(1), 5);
        await Until(() => _live.Lines is [{ IsFinal: true, Speaker: "Others", Start: 5 }]);
    }

    [Fact]
    public async Task SilenceIsNeverSentToTheModel()
    {
        for (var i = 0; i < 5; i++) { _live.Add(MeetingSource.Microphone, new float[16000], i); await Task.Delay(120); }
        Assert.Equal(0, _engine.Calls);
    }

    [Fact]
    public async Task NoiseWithoutWordsDoesNotPileUp()
    {
        _engine.Text = "";
        for (var i = 0; i < 8; i++) { _live.Add(MeetingSource.Microphone, Sound(1), i); await Task.Delay(150); }
        Assert.Empty(_changes);
        Assert.True(_engine.Longest < 16000 * 5, $"longest read was {_engine.Longest / 16000.0:F1}s");
    }

    [Fact]
    public async Task NonStopTalkingIsSplitIntoPhrases()
    {
        for (var i = 0; i < 25; i++) _live.Add(MeetingSource.Microphone, Sound(1), i);
        await Until(() => _live.Lines.Count(l => l.IsFinal) >= 3);
        Assert.True(_engine.Longest <= 16000 * 11);
    }

    [Fact]
    public async Task MicrophoneEchoOfThePcIsHidden()
    {
        _live.Add(MeetingSource.System, Sound(1), 0);
        _live.Add(MeetingSource.Microphone, Sound(1), 0);
        await Until(() => _live.Lines is [{ IsFinal: true }]);
        await Task.Delay(400);
        Assert.Equal("Others", Assert.Single(_live.Lines).Speaker);
    }

    [Fact]
    public async Task AFileInTheBackgroundDoesNotFreezeTheLiveText()
    {
        _engine.BlockLongerThan = 16000 * 15;
        var file = _speech.TranscribeAsync(Sound(20), SpeechLane.Background);
        _live.Add(MeetingSource.Microphone, Sound(1), 0);
        await Until(() => _live.Lines.Count == 1);
        Assert.False(file.IsCompleted);
        _engine.Release.Set();
        await file;
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(0.02f)]
    public void PausesAreFoundForLoudAndQuietVoices(float volume)
    {
        // Background noise at a twentieth of the voice still counts as a pause.
        float[] audio = [.. Sound(2, volume), .. Sound(0.8, volume / 20)];
        Assert.InRange(SpeechActivity.TrailingQuiet(audio), 16000 * 0.7, 16000 * 0.85);
        Assert.Equal(0, SpeechActivity.TrailingQuiet(Sound(2, volume)));
    }

    private sealed class FakeEngine : ISpeechEngine
    {
        public string Text = "we should ship it";
        public int Calls, Longest, BlockLongerThan = int.MaxValue;
        public readonly ManualResetEventSlim Release = new();
        public string Id => "fake";
        public SpeechResult Transcribe(ReadOnlySpan<float> samples)
        {
            Interlocked.Increment(ref Calls);
            Longest = Math.Max(Longest, samples.Length);
            if (samples.Length > BlockLongerThan) Release.Wait(TimeSpan.FromSeconds(10));
            var words = Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((w, i) => new Word(w, i * 0.2, i * 0.2 + 0.1)).ToList();
            return new SpeechResult(Text, words, samples.Length / 16000.0);
        }
        public void Dispose() { }
    }
}
