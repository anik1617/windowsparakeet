using System.Threading.Channels;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Core.Dictation;

public enum DictationState { Idle, Recording, HandsFree, Transcribing }

public interface IMicrophone
{
    /// <summary>Loudness from 0 to 1, several times a second while recording.</summary>
    event Action<float>? Level;
    void Start(string? deviceId);
    /// <summary>Stops and returns everything captured as 16 kHz mono.</summary>
    float[] Stop();
}

public interface ITextInserter
{
    string? ForegroundApp();
    Task InsertAsync(string text, KeyAction? action);
}

/// <summary>Runs a dictation from key press to pasted text. Commands are queued, so callers never wait.</summary>
public sealed class DictationController : IAsyncDisposable
{
    private enum Command { StartHold, StartHandsFree, Finish, Cancel }

    private const float SilentPeak = 0.002f;
    private static readonly TimeSpan FormatterTimeout = TimeSpan.FromSeconds(15);

    private readonly Channel<Command> _commands = Channel.CreateUnbounded<Command>();
    private readonly IMicrophone _microphone;
    private readonly ITextInserter _inserter;
    private readonly SpeechScheduler _speech;
    private readonly LibraryStore _library;
    private readonly SettingsStore _settings;
    private readonly Task _loop;
    private Task _finishing = Task.CompletedTask;
    private int _pending;
    private bool _recording;

    public DictationState State { get; private set; }
    public event Action<DictationState>? StateChanged;
    /// <summary>A short message for the user, such as a missing microphone.</summary>
    public event Action<string>? Notice;

    /// <summary>Optional AI cleanup. Any failure falls back to the rule-based text.</summary>
    public Func<string, CancellationToken, Task<string>>? Formatter { get; set; }

    public DictationController(
        IMicrophone microphone, ITextInserter inserter, SpeechScheduler speech, LibraryStore library, SettingsStore settings)
    {
        (_microphone, _inserter, _speech, _library, _settings) = (microphone, inserter, speech, library, settings);
        _loop = Task.Run(RunAsync);
    }

    public void StartHold() => _commands.Writer.TryWrite(Command.StartHold);
    public void StartHandsFree() => _commands.Writer.TryWrite(Command.StartHandsFree);
    public void Finish() => _commands.Writer.TryWrite(Command.Finish);
    public void Cancel() => _commands.Writer.TryWrite(Command.Cancel);

    private async Task RunAsync()
    {
        await foreach (var command in _commands.Reader.ReadAllAsync())
        {
            try { Handle(command); }
            catch (Exception e)
            {
                _recording = false;
                SetIdleState();
                Notice?.Invoke($"Could not use the microphone: {e.Message}");
            }
        }
    }

    private void Handle(Command command)
    {
        switch (command)
        {
            case Command.StartHold or Command.StartHandsFree when !_recording:
                _microphone.Start(_settings.Current.MicrophoneId);
                _recording = true;
                SetState(command == Command.StartHold ? DictationState.Recording : DictationState.HandsFree);
                break;

            case Command.Cancel when _recording:
                _recording = false;
                _microphone.Stop();
                SetIdleState();
                break;

            case Command.Finish when _recording:
                _recording = false;
                var samples = _microphone.Stop();
                Interlocked.Increment(ref _pending);
                SetState(DictationState.Transcribing);
                // Chained, so two quick dictations are always pasted in the order they were spoken.
                var previous = _finishing;
                _finishing = Task.Run(async () =>
                {
                    await previous;
                    await TranscribeAsync(samples);
                });
                break;
        }
    }

    private async Task TranscribeAsync(float[] samples)
    {
        try
        {
            if (samples.Length < ParakeetEngine.SampleRate / 4) return;
            if (samples.Max(Math.Abs) < SilentPeak)
            {
                Notice?.Invoke("No sound came from the microphone. Check that it is not muted.");
                return;
            }

            var app = _inserter.ForegroundApp();
            var spoken = await _speech.TranscribeAsync(samples, SpeechLane.Dictation);
            if (string.IsNullOrWhiteSpace(spoken.Text)) return;

            var result = Clean(spoken.Text);
            var text = await FormatAsync(result.Text);
            if (text.Length > 0 || result.PostPasteAction is not null)
                await _inserter.InsertAsync(text, result.PostPasteAction);

            _library.AddDictation(new DictationEntry(
                Guid.NewGuid(), DateTimeOffset.Now, (int)(samples.Length * 1000L / ParakeetEngine.SampleRate),
                spoken.Text, text, app, CountWords(text)), _settings.Current.KeepDictationHistory);
        }
        catch (Exception e) { Notice?.Invoke($"Dictation failed: {e.Message}"); }
        finally
        {
            if (Interlocked.Decrement(ref _pending) == 0 && !_recording) SetState(DictationState.Idle);
        }
    }

    private TextProcessingResult Clean(string text)
    {
        var s = _settings.Current;
        return s.Cleanup == CleanupMode.Raw
            ? TextPipeline.ProcessRaw(text, _library.Snippets())
            : TextPipeline.Process(text, _library.Words(), _library.Snippets(),
                new TextPipelineOptions(s.InsertionStyle, s.SpokenPunctuation, s.RemoveUm));
    }

    private async Task<string> FormatAsync(string text)
    {
        if (!_settings.Current.AiFormatDictation || Formatter is null || text.Length == 0) return text;
        try
        {
            using var timeout = new CancellationTokenSource(FormatterTimeout);
            var formatted = (await Formatter(text, timeout.Token)).Trim();
            return formatted.Length > 0 ? formatted : text;
        }
        catch (Exception e)
        {
            Notice?.Invoke($"AI cleanup was skipped: {e.Message}");
            return text;
        }
    }

    public static int CountWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private void SetIdleState() =>
        SetState(Volatile.Read(ref _pending) > 0 ? DictationState.Transcribing : DictationState.Idle);

    private void SetState(DictationState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }

    public async ValueTask DisposeAsync()
    {
        _commands.Writer.TryComplete();
        await _loop;
        if (_recording) _microphone.Stop();
        await _finishing;
    }
}
