using Microsoft.Data.Sqlite;
using WindowParakeet.Core;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;

namespace WindowParakeet.Tests.Dictation;

public sealed class DictationControllerTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;
    private readonly FakeMicrophone _mic = new();
    private readonly FakeInserter _inserter = new();
    private readonly FakeEngine _engine = new();
    private readonly LibraryStore _library;
    private readonly SettingsStore _settings;
    private readonly SpeechScheduler _speech;
    private readonly DictationController _controller;
    private readonly List<string> _notices = [];

    public DictationControllerTests()
    {
        _library = new LibraryStore(Path.Combine(_dir, "t.db"));
        _settings = new SettingsStore(Path.Combine(_dir, "s.json"));
        _speech = new SpeechScheduler(() => _engine);
        _controller = new DictationController(_mic, _inserter, _speech, _library, _settings);
        _controller.Notice += _notices.Add;
    }

    public async ValueTask DisposeAsync()
    {
        await _controller.DisposeAsync();
        _speech.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task SpeaksCleansPastesAndSaves()
    {
        _engine.Texts.Enqueue("um hello world press return");
        _library.SaveSnippet(new TextSnippet("press return", "", Action: KeyAction.Return));
        _controller.StartHold();
        _controller.Finish();
        await _controller.DisposeAsync();

        Assert.Equal([("Hello world", KeyAction.Return)], _inserter.Inserted);
        var saved = _library.Dictations().Single();
        Assert.Equal(("um hello world press return", "Hello world", "notepad", 2), (saved.RawText, saved.Text, saved.App, saved.WordCount));
        Assert.Equal(DictationState.Idle, _controller.State);
    }

    [Fact]
    public async Task CancelPastesNothing()
    {
        _controller.StartHold();
        _controller.Cancel();
        _controller.Finish();
        await _controller.DisposeAsync();
        Assert.Empty(_inserter.Inserted);
        Assert.False(_mic.IsRunning);
    }

    [Fact]
    public async Task QuickTakesArePastedInOrder()
    {
        _engine.Texts.Enqueue("first");
        _engine.Texts.Enqueue("second");
        for (var i = 0; i < 2; i++) { _controller.StartHold(); _controller.Finish(); }
        await _controller.DisposeAsync();
        Assert.Equal(["First", "Second"], _inserter.Inserted.Select(i => i.Text));
    }

    [Fact]
    public async Task MutedMicrophoneIsExplained()
    {
        _mic.Amplitude = 0;
        _controller.StartHold();
        _controller.Finish();
        await _controller.DisposeAsync();
        Assert.Contains("muted", Assert.Single(_notices));
        Assert.Empty(_inserter.Inserted);
    }

    [Fact]
    public async Task MissingMicrophoneDoesNotBreakTheNextTake()
    {
        _engine.Texts.Enqueue("works");
        _mic.FailNextStart = true;
        _controller.StartHold();
        _controller.StartHold();
        _controller.Finish();
        await _controller.DisposeAsync();
        Assert.Single(_notices);
        Assert.Equal("Works", _inserter.Inserted.Single().Text);
    }

    [Fact]
    public async Task FailedAiCleanupStillPastesTheText()
    {
        _engine.Texts.Enqueue("hello");
        _settings.Update(s => s with { AiFormatDictation = true });
        _controller.Formatter = (_, _) => throw new HttpRequestException("offline");
        _controller.StartHold();
        _controller.Finish();
        await _controller.DisposeAsync();
        Assert.Equal("Hello", _inserter.Inserted.Single().Text);
        Assert.Contains("offline", Assert.Single(_notices));
    }

    private sealed class FakeMicrophone : IMicrophone
    {
        public float Amplitude = 0.5f;
        public bool FailNextStart;
        public bool IsRunning { get; private set; }
        public event Action<float>? Level { add { } remove { } }
        public void Start(string? deviceId)
        {
            if (FailNextStart) { FailNextStart = false; throw new InvalidOperationException("no device"); }
            IsRunning = true;
        }
        public float[] Stop()
        {
            IsRunning = false;
            return Enumerable.Repeat(Amplitude, 16000).ToArray();
        }
    }

    private sealed class FakeInserter : ITextInserter
    {
        public readonly List<(string Text, KeyAction? Action)> Inserted = [];
        public string? ForegroundApp() => "notepad";
        public Task InsertAsync(string text, KeyAction? action) { Inserted.Add((text, action)); return Task.CompletedTask; }
    }

    private sealed class FakeEngine : ISpeechEngine
    {
        public readonly Queue<string> Texts = new();
        public string Id => "fake";
        public SpeechResult Transcribe(ReadOnlySpan<float> samples) => new(Texts.Dequeue(), [], 1);
        public void Dispose() { }
    }
}
