using WindowParakeet.Core.Audio;

namespace WindowParakeet.Core.Speech;

public enum SpeechLane { Dictation, Live, Background }

/// <summary>
/// The only route to the speech engine. Dictation and live meeting text each have their own lane, so a long
/// file in the background never makes the user wait.
/// </summary>
public sealed class SpeechScheduler(Func<ISpeechEngine> engineFactory) : IDisposable
{
    private readonly SemaphoreSlim[] _lanes = Enum.GetValues<SpeechLane>().Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly SemaphoreSlim _loading = new(1, 1);
    private ISpeechEngine? _engine;

    public bool IsReady => _engine is not null;

    public async Task WarmUpAsync(CancellationToken ct = default) => await GetEngineAsync(ct);

    public async Task<SpeechResult> TranscribeAsync(
        float[] samples, SpeechLane lane, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var gate = _lanes[(int)lane];
        await gate.WaitAsync(ct);
        try
        {
            var engine = await GetEngineAsync(ct);
            return await Task.Run(() => TranscribeChunks(engine, samples, progress, ct), ct);
        }
        finally { gate.Release(); }
    }

    private static SpeechResult TranscribeChunks(
        ISpeechEngine engine, float[] samples, IProgress<double>? progress, CancellationToken ct)
    {
        var texts = new List<string>();
        var words = new List<Word>();
        foreach (var (start, length) in SilenceChunker.Split(samples))
        {
            ct.ThrowIfCancellationRequested();
            var part = engine.Transcribe(samples.AsSpan(start, length));
            var offset = start / (double)ParakeetEngine.SampleRate;
            if (part.Text.Length > 0) texts.Add(part.Text);
            words.AddRange(part.Words.Select(w => w with { Start = w.Start + offset, End = w.End + offset }));
            progress?.Report((start + length) / (double)samples.Length);
        }
        return new SpeechResult(string.Join(' ', texts), words, samples.Length / (double)ParakeetEngine.SampleRate);
    }

    private async Task<ISpeechEngine> GetEngineAsync(CancellationToken ct)
    {
        if (_engine is { } ready) return ready;
        await _loading.WaitAsync(ct);
        try { return _engine ??= await Task.Run(engineFactory, ct); }
        finally { _loading.Release(); }
    }

    /// <summary>Drops the loaded model once nothing is using it, so the next request loads the one now chosen.</summary>
    public async Task ReloadAsync()
    {
        foreach (var lane in _lanes) await lane.WaitAsync();
        try { _engine?.Dispose(); _engine = null; }
        finally { foreach (var lane in _lanes) lane.Release(); }
    }

    public void Dispose() => _engine?.Dispose();
}
