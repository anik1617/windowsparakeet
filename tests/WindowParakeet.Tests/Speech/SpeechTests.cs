using WindowParakeet.Core.Audio;
using WindowParakeet.Core.Speech;

namespace WindowParakeet.Tests.Speech;

public class SpeechTests
{
    [Fact]
    public void JoinsPiecesIntoWords()
    {
        var words = WordBuilder.Build([" Hel", "lo", ",", " world"], [0.1f, 0.2f, 0.3f, 0.5f], [0.1f, 0.1f, 0.1f, 0.2f], offset: 10);
        Assert.Equal(["Hello,", "world"], words.Select(w => w.Text));
        Assert.Equal(10.1, words[0].Start, 3);
        Assert.Equal(10.7, words[1].End, 3);
    }

    [Fact]
    public void ChunksCoverAllAudioAndCutInSilence()
    {
        var audio = Enumerable.Range(0, 16000 * 60).Select(i => MathF.Sin(i * 0.1f)).ToArray();
        Array.Clear(audio, 16000 * 20, 16000); // one quiet second at 0:20
        var chunks = SilenceChunker.Split(audio).ToList();

        Assert.Equal(audio.Length, chunks.Sum(c => c.Length));
        Assert.InRange(chunks[0].Length, 16000 * 20, 16000 * 21);
        Assert.All(chunks, c => Assert.InRange(c.Length, 1, 16000 * 24));
    }

    [Fact]
    public async Task DictationIsNotBlockedByABackgroundFile()
    {
        var engine = new SlowEngine();
        using var scheduler = new SpeechScheduler(() => engine);
        var file = scheduler.TranscribeAsync(new float[16000 * 20], SpeechLane.Background);
        await engine.BackgroundStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var dictation = await scheduler.TranscribeAsync(new float[16000], SpeechLane.Dictation).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("short", dictation.Text);
        Assert.False(file.IsCompleted);

        engine.Release.Set();
        Assert.Equal("long", (await file).Text);
    }

    private sealed class SlowEngine : ISpeechEngine
    {
        public readonly TaskCompletionSource BackgroundStarted = new();
        public readonly ManualResetEventSlim Release = new();
        public string Id => "fake";
        public SpeechResult Transcribe(ReadOnlySpan<float> samples)
        {
            if (samples.Length <= 16000) return new("short", [], 1);
            BackgroundStarted.TrySetResult();
            Release.Wait(TimeSpan.FromSeconds(10));
            return new("long", [], 20);
        }
        public void Dispose() { }
    }
}
