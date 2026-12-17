using System.Collections.Concurrent;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Media;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Core.Transcription;

public interface IAudioDecoder
{
    /// <summary>Reads any supported audio or video file as 16 kHz mono.</summary>
    float[] Decode(string path, CancellationToken ct);
}

public interface IDiarizer
{
    /// <summary>False until the speaker models have been downloaded.</summary>
    bool IsAvailable { get; }
    /// <param name="speakers">The number of people, or null to work it out.</param>
    IReadOnlyList<SpeakerTurn> Diarize(float[] samples, int? speakers, CancellationToken ct);
}

public interface IMeetingAudio
{
    /// <summary>Combines the raw recordings into one compact file for playback. Returns its path.</summary>
    string? CreatePlayback(string folder);
}

/// <summary>Fraction is null while the amount of work is unknown.</summary>
public sealed record JobProgress(Guid Id, string Stage, double? Fraction);

/// <summary>Works through files, links and meetings one at a time. Meetings go ahead of files.</summary>
public sealed class TranscriptionService : IDisposable
{
    private readonly LibraryStore _library;
    private readonly SettingsStore _settings;
    private readonly SpeechScheduler _speech;
    private readonly IAudioDecoder _decoder;
    private readonly IDiarizer _diarizer;
    private readonly IMeetingAudio _meetingAudio;
    private readonly MediaDownloader _downloader;

    private readonly PriorityQueue<Guid, (int Rank, long Order)> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _jobs = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task _worker;
    private long _order;

    public event Action<JobProgress>? Progress;
    /// <summary>Raised once a job has been saved, whether it worked or failed.</summary>
    public event Action<Transcript>? Finished;

    public TranscriptionService(LibraryStore library, SettingsStore settings, SpeechScheduler speech,
        IAudioDecoder decoder, IDiarizer diarizer, IMeetingAudio meetingAudio, MediaDownloader downloader)
    {
        (_library, _settings, _speech) = (library, settings, speech);
        (_decoder, _diarizer, _meetingAudio, _downloader) = (decoder, diarizer, meetingAudio, downloader);
        _worker = Task.Run(RunAsync);
    }

    public Transcript AddFile(string path, int? speakers = null) => Add(new Transcript
    {
        Kind = TranscriptKind.File, SourcePath = Path.GetFullPath(path), Title = Path.GetFileNameWithoutExtension(path),
        SpeakerCount = speakers,
    });

    public Transcript AddUrl(string url, int? speakers = null) =>
        Add(new Transcript { Kind = TranscriptKind.Url, SourceUrl = url, Title = url, SpeakerCount = speakers });

    public Transcript Add(Transcript transcript)
    {
        _library.AddTranscript(transcript);
        Enqueue(transcript.Id, transcript.Kind);
        return transcript;
    }

    public void Retry(Guid id)
    {
        if (_jobs.ContainsKey(id) || _library.Transcript(id) is not { } transcript) return;
        _library.SetStatus(id, TranscriptStatus.Processing);
        Enqueue(id, transcript.Kind);
    }

    public void Cancel(Guid id)
    {
        if (_jobs.TryGetValue(id, out var job)) job.Cancel();
    }

    /// <summary>Picks up work that was cut short when the app last closed.</summary>
    public void ResumeInterrupted()
    {
        foreach (var t in _library.Transcripts(limit: int.MaxValue).Where(t => t.Status == TranscriptStatus.Processing))
            if (!_jobs.ContainsKey(t.Id)) Enqueue(t.Id, t.Kind);
    }

    private void Enqueue(Guid id, TranscriptKind kind)
    {
        _jobs[id] = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        lock (_queue) _queue.Enqueue(id, (kind == TranscriptKind.Meeting ? 0 : 1, _order++));
        Report(id, "Waiting", null);
        _signal.Release();
    }

    private async Task RunAsync()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            try { await _signal.WaitAsync(_shutdown.Token); }
            catch (OperationCanceledException) { return; }

            Guid id;
            lock (_queue) id = _queue.Dequeue();
            await RunJobAsync(id);
        }
    }

    private async Task RunJobAsync(Guid id)
    {
        var job = _jobs[id];
        try
        {
            if (_library.Transcript(id) is not { } transcript) return;
            Transcript done;
            try { done = await ProcessAsync(transcript, job.Token); }
            // Closing the app leaves the job marked as processing, so it resumes next time.
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { return; }
            catch (OperationCanceledException) { done = transcript with { Status = TranscriptStatus.Failed, Error = "Cancelled" }; }
            catch (Exception e) { done = transcript with { Status = TranscriptStatus.Failed, Error = e.Message }; }

            _jobs.TryRemove(id, out _);
            if (_library.SaveResult(done)) Finished?.Invoke(_library.Transcript(id) ?? done);
        }
        finally
        {
            _jobs.TryRemove(id, out _);
            job.Dispose();
        }
    }

    private async Task<Transcript> ProcessAsync(Transcript t, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (t.Kind == TranscriptKind.Url && !File.Exists(t.AudioPath))
        {
            var media = await _downloader.DownloadAsync(t.SourceUrl!, t.Id, f => Report(t.Id, "Downloading", f), ct);
            t = t with { AudioPath = media.Path };
            if (_library.Transcript(t.Id) is { } current && current.Title == t.SourceUrl) _library.SetTitle(t.Id, media.Title);
        }

        var replacer = new CustomWordReplacer(_library.Words());
        return t.Kind == TranscriptKind.Meeting
            ? await ProcessMeetingAsync(t, replacer, ct)
            : await ProcessSingleAsync(t, replacer, ct);
    }

    private async Task<Transcript> ProcessSingleAsync(Transcript t, CustomWordReplacer replacer, CancellationToken ct)
    {
        Report(t.Id, "Reading audio", null);
        var samples = await Task.Run(() => _decoder.Decode(t.PlayablePath!, ct), ct);
        var result = await RecognizeAsync(t.Id, "Transcribing", samples, 0, 1, ct);
        var words = DetectSpeakers(t, samples, result.Words, ct);
        return t with
        {
            Status = TranscriptStatus.Completed, Error = null, DurationSeconds = result.AudioSeconds,
            Text = replacer.Apply(result.Text), Words = Correct(words, replacer),
        };
    }

    private async Task<Transcript> ProcessMeetingAsync(Transcript t, CustomWordReplacer replacer, CancellationToken ct)
    {
        var folder = t.SourcePath!;
        var microphone = await ReadTrackAsync(Path.Combine(folder, MeetingFiles.Microphone), ct);
        var system = await ReadTrackAsync(Path.Combine(folder, MeetingFiles.System), ct);
        if (microphone.Length == 0 && system.Length == 0) throw new InvalidOperationException("The recording is empty.");

        var split = microphone.Length / (double)(microphone.Length + system.Length);
        var mine = await RecognizeAsync(t.Id, "Transcribing", microphone, 0, split, ct);
        var theirs = await RecognizeAsync(t.Id, "Transcribing", system, split, 1, ct);
        var words = MeetingMerger.Merge(mine.Words, DetectSpeakers(t, system, theirs.Words, ct));

        Report(t.Id, "Saving audio", null);
        var playback = await Task.Run(() => _meetingAudio.CreatePlayback(folder), ct);
        var corrected = Correct(words, replacer);
        return t with
        {
            Status = TranscriptStatus.Completed, Error = null, AudioPath = playback,
            DurationSeconds = Math.Max(mine.AudioSeconds, theirs.AudioSeconds),
            Text = replacer.Apply(string.Join(' ', words.Select(w => w.Text))), Words = corrected,
        };
    }

    private Task<float[]> ReadTrackAsync(string path, CancellationToken ct) =>
        File.Exists(path) ? Task.Run(() => _decoder.Decode(path, ct), ct) : Task.FromResult<float[]>([]);

    private Task<SpeechResult> RecognizeAsync(
        Guid id, string stage, float[] samples, double from, double to, CancellationToken ct) =>
        samples.Length == 0
            ? Task.FromResult(SpeechResult.Empty)
            : _speech.TranscribeAsync(samples, SpeechLane.Background,
                new Reporter(f => Report(id, stage, from + (to - from) * f)), ct);

    private IReadOnlyList<Word> DetectSpeakers(Transcript t, float[] samples, IReadOnlyList<Word> words, CancellationToken ct)
    {
        // Saying how many people there are asks for labels, even if detection is normally off.
        if (words.Count == 0 || (t.SpeakerCount is null && !_settings.Current.DetectSpeakers)) return words;
        if (t.SpeakerCount != 1 && !_diarizer.IsAvailable) return words;
        Report(t.Id, "Finding speakers", null);
        // Speaker labels are a bonus. Losing them must not lose the transcript.
        try { return SpeakerAssigner.Assign(words, FindTurns(samples, t.SpeakerCount, ct)); }
        catch (Exception e) when (e is not OperationCanceledException) { return words; }
    }

    private IReadOnlyList<SpeakerTurn> FindTurns(float[] samples, int? speakers, CancellationToken ct) =>
        speakers == 1 ? [new SpeakerTurn(0, double.MaxValue, 0)] : _diarizer.Diarize(samples, speakers, ct);

    /// <summary>
    /// Splits a finished transcript between speakers again, without transcribing it again, so corrections are kept.
    /// In a meeting the user's own words stay theirs.
    /// </summary>
    public async Task RedetectSpeakersAsync(Guid id, int? speakers, CancellationToken ct)
    {
        if (speakers != 1 && !_diarizer.IsAvailable) throw new InvalidOperationException("Download \"Speaker labels\" in Settings first.");
        var transcript = _library.Transcript(id) ?? throw new InvalidOperationException("This transcript has been deleted.");
        var isMeeting = transcript.Kind == TranscriptKind.Meeting;
        var path = isMeeting ? Path.Combine(transcript.SourcePath!, MeetingFiles.System) : transcript.PlayablePath;

        IReadOnlyList<SpeakerTurn> turns = [];
        if (speakers == 1) turns = FindTurns([], 1, ct);
        else if (File.Exists(path)) turns = await Task.Run(() => FindTurns(_decoder.Decode(path, ct), speakers, ct), ct);
        else if (!isMeeting) throw new FileNotFoundException("The audio has been moved or deleted, so the speakers cannot be checked again.");
        if (turns.Count == 0) throw new InvalidOperationException(isMeeting ? "Nobody else was heard in this recording." : "No speech was found.");

        // Read again, because the user may have corrected words while this was running.
        if (_library.Transcript(id) is not { } latest) return;
        bool IsOther(Word w) => !isMeeting || w.Speaker != MeetingMerger.Me;
        var relabelled = new Queue<Word>(SpeakerAssigner.Assign(latest.Words.Where(IsOther).ToList(), turns));
        _library.SetSpeakers(id, speakers, latest.Words.Select(w => IsOther(w) ? relabelled.Dequeue() : w).ToList());
    }

    private static List<Word> Correct(IReadOnlyList<Word> words, CustomWordReplacer replacer) =>
        replacer.IsEmpty ? [.. words] : words.Select(w => w with { Text = replacer.Apply(w.Text) }).ToList();

    private void Report(Guid id, string stage, double? fraction) => Progress?.Invoke(new JobProgress(id, stage, fraction));

    /// <summary>Unlike Progress&lt;T&gt;, reports in order on the calling thread.</summary>
    private sealed class Reporter(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        _worker.Wait(TimeSpan.FromSeconds(5));
    }
}

public static class MeetingFiles
{
    public const string Microphone = "microphone.wav";
    public const string System = "system.wav";
    public const string Playback = "meeting.m4a";
}
