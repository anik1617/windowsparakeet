using WindowParakeet.Core.Audio;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Core.Meetings;

public enum MeetingSource { Microphone, System }

public sealed record LiveLine(double Start, string Speaker, string Text);

/// <summary>
/// A rough transcript while a meeting runs. It is only a preview: the saved transcript is made from the full
/// recording afterwards, so anything skipped here is not lost.
/// </summary>
public sealed class LiveTranscript(SpeechScheduler speech) : IDisposable
{
    private const int Rate = ParakeetEngine.SampleRate;
    private const int ChunkSamples = Rate * 10;
    private const float SilentPeak = 0.004f;

    private readonly Lock _lock = new();
    private readonly Dictionary<MeetingSource, (List<float> Samples, double Start)> _buffers = [];
    private readonly List<LiveLine> _lines = [];
    private readonly CancellationTokenSource _stop = new();
    private bool _busy;

    /// <summary>Raised on a background thread.</summary>
    public event Action<LiveLine>? LineAdded;

    public IReadOnlyList<LiveLine> Lines { get { lock (_lock) return [.. _lines]; } }

    public string Text => string.Join('\n', Lines.Select(l => $"[{Exporter.Clock(l.Start)}] {l.Speaker}: {l.Text}"));

    public void Add(MeetingSource source, ReadOnlySpan<float> samples, double startSeconds)
    {
        lock (_lock)
        {
            if (!_buffers.TryGetValue(source, out var buffer)) buffer = _buffers[source] = ([], startSeconds);
            buffer.Samples.AddRange(samples);
            if (_busy || _stop.IsCancellationRequested || buffer.Samples.Count < ChunkSamples) return;
            _busy = true;
        }
        _ = Task.Run(TranscribeReadyAsync);
    }

    private async Task TranscribeReadyAsync()
    {
        try
        {
            while (TakeReady() is var (source, samples, start))
            {
                if (samples.Max(Math.Abs) < SilentPeak) continue;
                var result = await speech.TranscribeAsync(samples, SpeechLane.Background, null, _stop.Token);
                if (result.Text.Length == 0) continue;
                var line = new LiveLine(start, source == MeetingSource.Microphone ? MeetingMerger.Me : MeetingMerger.Others, result.Text);
                lock (_lock) _lines.Add(line);
                LineAdded?.Invoke(line);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (_stop.IsCancellationRequested) { }
        finally { lock (_lock) _busy = false; }
    }

    /// <summary>Takes the oldest full chunk, cut at its quietest point. The remainder waits for the next one.</summary>
    private (MeetingSource Source, float[] Samples, double Start)? TakeReady()
    {
        lock (_lock)
        {
            var ready = _buffers.Where(b => b.Value.Samples.Count >= ChunkSamples).OrderBy(b => b.Value.Start).Select(b => (MeetingSource?)b.Key).FirstOrDefault();
            if (ready is not { } source) return null;
            var (samples, start) = _buffers[source];
            var all = samples.ToArray();
            var length = SilenceChunker.Split(all, Rate, 9.9, 4).First().Length;
            samples.RemoveRange(0, length);
            _buffers[source] = (samples, start + length / (double)Rate);
            return (source, all[..length], start);
        }
    }

    public void Dispose() => _stop.Cancel();
}
