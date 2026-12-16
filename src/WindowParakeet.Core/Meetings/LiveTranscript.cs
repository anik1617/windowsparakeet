using System.Diagnostics;
using WindowParakeet.Core.Audio;
using WindowParakeet.Core.Export;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Core.Meetings;

public enum MeetingSource { Microphone, System }

/// <summary>One phrase. While the person is still talking it is not final, and its text can change. Empty text removes it.</summary>
public sealed record LiveLine(int Id, double Start, string Speaker, string Text, bool IsFinal);

/// <summary>
/// Shows speech while a meeting runs, by re-reading the phrase in progress about twice a second and settling it at the
/// next pause. It is only a preview: the saved transcript is made from the full recording afterwards.
/// </summary>
public sealed class LiveTranscript : IDisposable
{
    private const int Rate = ParakeetEngine.SampleRate;
    private const int NewAudioNeeded = Rate * 4 / 10;
    private const int NewAudioNeededWhenUnhelpful = Rate * 2;
    private const int PauseSamples = Rate * 55 / 100;
    private const int PauseMs = 550;
    private const double LongestPhraseSeconds = 10;

    private readonly SpeechScheduler _speech;
    private readonly Lock _lock = new();
    private readonly Dictionary<MeetingSource, Track> _tracks = new()
    {
        // Other people first, so that when the microphone overhears them it can be recognised as an echo.
        [MeetingSource.System] = new(), [MeetingSource.Microphone] = new(),
    };
    private readonly SortedDictionary<int, LiveLine> _lines = [];
    private readonly List<Word> _heardFromPc = [];
    private readonly CancellationTokenSource _stop = new();
    private int _nextId;

    private sealed class Track
    {
        public List<float> Samples = [];
        public double Start;
        public int Read;
        public long LastArrival;
        public int? LineId;
        /// <summary>The last read held only an echo or noise, so this source is read less often to leave time for the other.</summary>
        public bool Unhelpful;
    }

    private sealed record Phrase(MeetingSource Source, float[] Samples, double Start, bool IsFinal);

    /// <summary>A line was added, changed or removed. Raised on a background thread.</summary>
    public event Action<LiveLine>? LineChanged;

    public LiveTranscript(SpeechScheduler speech)
    {
        _speech = speech;
        _ = Task.Run(RunAsync);
    }

    public IReadOnlyList<LiveLine> Lines { get { lock (_lock) return [.. _lines.Values]; } }

    public string Text => string.Join('\n', Lines.Select(l => $"[{Exporter.Clock(l.Start)}] {l.Speaker}: {l.Text}"));

    public void Add(MeetingSource source, ReadOnlySpan<float> samples, double startSeconds)
    {
        lock (_lock)
        {
            var track = _tracks[source];
            if (track.Samples.Count == 0) track.Start = startSeconds;
            else
            {
                // The PC's sound simply stops arriving during silence. Filling the gap keeps the times right.
                var gap = (int)((startSeconds - track.Start) * Rate) - track.Samples.Count;
                if (gap > Rate / 4) track.Samples.AddRange(new float[gap]);
            }
            track.Samples.AddRange(samples);
            track.LastArrival = Environment.TickCount64;
        }
    }

    private async Task RunAsync()
    {
        var clock = new Stopwatch();
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                clock.Restart();
                foreach (var source in _tracks.Keys.ToList())
                {
                    if (Next(source, Environment.TickCount64) is not { } phrase) continue;
                    var result = await _speech.TranscribeAsync(phrase.Samples, SpeechLane.Live, null, _stop.Token);
                    if (!_stop.IsCancellationRequested) Show(phrase, result);
                }
                // Resting longer than the work took keeps the load well under half. A slower PC then updates less often instead of falling behind.
                await Task.Delay((int)Math.Clamp(clock.ElapsedMilliseconds * 3 / 2, 100, 3000), _stop.Token);
            }
            catch (OperationCanceledException) { return; }
            // The preview must never disturb the recording, so a failed phrase is skipped.
            catch (Exception) { try { await Task.Delay(2000, _stop.Token); } catch (OperationCanceledException) { return; } }
        }
    }

    /// <summary>Decides whether there is something worth reading now, and whether the phrase has ended.</summary>
    private Phrase? Next(MeetingSource source, long now)
    {
        lock (_lock)
        {
            var track = _tracks[source];
            if (track.Samples.Count == 0) return null;
            var audio = track.Samples.ToArray();
            var stoppedArriving = now - track.LastArrival > PauseMs;

            if (track.LineId is null && !SpeechActivity.HasSound(audio))
            {
                Drop(track, stoppedArriving ? audio.Length : audio.Length - Rate * 3 / 10);
                return null;
            }
            if (stoppedArriving || SpeechActivity.TrailingQuiet(audio) >= PauseSamples) return Take(track, source, audio, audio.Length);
            if (audio.Length > LongestPhraseSeconds * Rate)
                return Take(track, source, audio, SilenceChunker.Split(audio, Rate, LongestPhraseSeconds - 0.1, 4).First().Length);
            if (audio.Length - track.Read < (track.Unhelpful ? NewAudioNeededWhenUnhelpful : NewAudioNeeded)) return null;
            track.Read = audio.Length;
            return new Phrase(source, audio, track.Start, false);
        }
    }

    private static Phrase Take(Track track, MeetingSource source, float[] audio, int length)
    {
        var phrase = new Phrase(source, audio[..length], track.Start, true);
        Drop(track, length);
        return phrase;
    }

    private static void Drop(Track track, int count)
    {
        if (count <= 0) return;
        track.Samples.RemoveRange(0, count);
        track.Start += count / (double)Rate;
        track.Read = 0;
    }

    private void Show(Phrase phrase, SpeechResult result)
    {
        LiveLine? changed = null;
        lock (_lock)
        {
            var track = _tracks[phrase.Source];
            var words = result.Words.Select(w => w with { Start = w.Start + phrase.Start, End = w.End + phrase.Start }).ToList();
            var text = result.Text;
            if (phrase.Source == MeetingSource.System)
            {
                _heardFromPc.RemoveAll(w => w.Start >= phrase.Start || w.End < phrase.Start - 30);
                _heardFromPc.AddRange(words);
            }
            else if (words.Count > 0 && MeetingMerger.IsEcho(new Segment(null, words), _heardFromPc)) text = "";

            if (text.Length > 0 || track.LineId is not null)
            {
                var id = track.LineId ??= _nextId++;
                changed = new LiveLine(id, phrase.Start, phrase.Source == MeetingSource.Microphone ? MeetingMerger.Me : MeetingMerger.Others, text, phrase.IsFinal);
                if (text.Length > 0) _lines[id] = changed;
                else _lines.Remove(id);
            }
            // Steady noise such as a fan never counts as silence, so drop it once it turns out to hold no words.
            else if (!phrase.IsFinal && phrase.Samples.Length > Rate * 3 / 2) Drop(track, phrase.Samples.Length - Rate / 2);

            track.Unhelpful = text.Length == 0;
            if (phrase.IsFinal || text.Length == 0) track.LineId = null;
        }
        if (changed is not null) LineChanged?.Invoke(changed);
    }

    public void Dispose() => _stop.Cancel();
}
