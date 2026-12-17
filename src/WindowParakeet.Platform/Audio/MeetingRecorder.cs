using System.Diagnostics;
using System.IO;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Meetings;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Platform.Audio;

/// <summary>Records the microphone and the PC's sound as two separate tracks, so each side can be transcribed cleanly.</summary>
public sealed class MeetingRecorder(string meetingsFolder, SpeechScheduler speech, SettingsStore settings) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly Stopwatch _clock = new();
    private readonly Dictionary<MeetingSource, Track> _tracks = [];
    private string _folder = "";

    private sealed record Track(AudioCapture Capture, TrackWriter Writer)
    {
        public AudioCapture Capture { get; set; } = Capture;
    }

    public bool IsRecording { get; private set; }
    public bool IsPaused => IsRecording && !_clock.IsRunning;
    public TimeSpan Elapsed => _clock.Elapsed;
    public DateTimeOffset StartedAt { get; private set; }
    public LiveTranscript? Live { get; private set; }

    public event Action<MeetingSource, float>? Level;
    /// <summary>A short message for the user, such as a disconnected microphone.</summary>
    public event Action<string>? Notice;
    public event Action? StateChanged;

    public void Start()
    {
        if (IsRecording) return;
        var s = settings.Current;
        if (!s.RecordMicrophone && !s.RecordSystemAudio) throw new InvalidOperationException("Turn on the microphone or PC sound in Settings first.");

        StartedAt = DateTimeOffset.Now;
        _folder = Path.Combine(meetingsFolder, $"{StartedAt:yyyy-MM-dd HH.mm.ss}");
        Directory.CreateDirectory(_folder);
        Live = new LiveTranscript(speech);
        try
        {
            if (s.RecordMicrophone) Open(MeetingSource.Microphone, MeetingFiles.Microphone);
            if (s.RecordSystemAudio) Open(MeetingSource.System, MeetingFiles.System);
            _clock.Restart();
            foreach (var track in _tracks.Values) track.Capture.Start();
        }
        catch
        {
            CloseTracks(0);
            Directory.Delete(_folder, true);
            throw;
        }
        IsRecording = true;
        StateChanged?.Invoke();
    }

    public void TogglePause()
    {
        if (!IsRecording) return;
        // Audio that arrives while paused is dropped, and the clock the tracks follow stands still.
        lock (_lock) { if (_clock.IsRunning) _clock.Stop(); else _clock.Start(); }
        StateChanged?.Invoke();
    }

    /// <summary>Stops and returns the meeting, ready to be transcribed.</summary>
    public Transcript Stop(string? title, string notes, int? otherPeople = null)
    {
        var seconds = End();
        return new Transcript
        {
            Kind = TranscriptKind.Meeting, CreatedAt = StartedAt, SourcePath = _folder, DurationSeconds = seconds, Notes = notes,
            SpeakerCount = otherPeople,
            Title = string.IsNullOrWhiteSpace(title) ? $"Meeting, {StartedAt:d MMM HH:mm}" : title.Trim(),
        };
    }

    /// <summary>Stops and deletes the recording. The caller must have confirmed this with the user.</summary>
    public void Discard()
    {
        End();
        Directory.Delete(_folder, true);
    }

    /// <summary>Finds recordings that never reached the library because the app or PC stopped suddenly.</summary>
    public static List<Transcript> FindOrphans(string meetingsFolder, LibraryStore library)
    {
        if (!Directory.Exists(meetingsFolder)) return [];
        var known = library.Transcripts(kind: TranscriptKind.Meeting, limit: int.MaxValue)
            .Select(t => t.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.GetDirectories(meetingsFolder)
            .Where(folder => !known.Contains(folder))
            .Where(folder => new[] { MeetingFiles.Microphone, MeetingFiles.System }
                .Any(f => new FileInfo(Path.Combine(folder, f)) is { Exists: true, Length: > TrackWriter.Rate * 2 * 3 }))
            .Select(folder => new Transcript
            {
                Kind = TranscriptKind.Meeting, SourcePath = folder, CreatedAt = Directory.GetCreationTime(folder),
                Title = $"Recovered meeting, {Directory.GetCreationTime(folder):d MMM HH:mm}",
            }).ToList();
    }

    private double End()
    {
        if (!IsRecording) throw new InvalidOperationException("No meeting is being recorded.");
        IsRecording = false;
        double seconds;
        lock (_lock) { seconds = _clock.Elapsed.TotalSeconds; _clock.Stop(); }
        CloseTracks(seconds);
        Live?.Dispose();
        StateChanged?.Invoke();
        return seconds;
    }

    private void Open(MeetingSource source, string file) =>
        _tracks[source] = new Track(Connect(source), new TrackWriter(Path.Combine(_folder, file)));

    private AudioCapture Connect(MeetingSource source)
    {
        var capture = source == MeetingSource.Microphone
            ? AudioCapture.Microphone(settings.Current.MicrophoneId) : AudioCapture.SystemAudio();
        capture.Samples += samples => OnSamples(source, samples);
        capture.Interrupted += _ => Task.Run(() => ReconnectAsync(source));
        return capture;
    }

    private void OnSamples(MeetingSource source, ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            if (!_clock.IsRunning || !_tracks.TryGetValue(source, out var track)) return;
            track.Writer.Write(samples, _clock.Elapsed.TotalSeconds);
            Live?.Add(source, samples, track.Writer.Seconds - samples.Length / (double)TrackWriter.Rate);
        }
        Level?.Invoke(source, AudioLevel.Of(samples));
    }

    /// <summary>Keeps trying after a device is unplugged or switched. Time spent disconnected becomes silence.</summary>
    private async Task ReconnectAsync(MeetingSource source)
    {
        var name = source == MeetingSource.Microphone ? "microphone" : "PC sound";
        Notice?.Invoke($"The {name} disconnected. The meeting is still recording.");
        while (IsRecording)
        {
            await Task.Delay(1000);
            try
            {
                var capture = Connect(source);
                lock (_lock)
                {
                    if (!IsRecording || !_tracks.TryGetValue(source, out var track)) { capture.Dispose(); return; }
                    track.Capture.Dispose();
                    track.Capture = capture;
                }
                capture.Start();
                Notice?.Invoke($"The {name} is connected again.");
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { /* not back yet */ }
        }
    }

    private void CloseTracks(double seconds)
    {
        Track[] tracks;
        lock (_lock) { tracks = [.. _tracks.Values]; _tracks.Clear(); }
        // Closed outside the lock: stopping waits for a last buffer, whose handler needs the lock.
        foreach (var track in tracks)
        {
            track.Capture.Dispose();
            track.Writer.Finish(seconds);
        }
    }

    public void Dispose() { if (IsRecording) End(); }
}
