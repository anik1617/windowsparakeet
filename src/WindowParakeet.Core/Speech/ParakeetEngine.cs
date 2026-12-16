using SherpaOnnx;

namespace WindowParakeet.Core.Speech;

/// <summary>NVIDIA Parakeet TDT running locally through sherpa-onnx.</summary>
public sealed class ParakeetEngine : ISpeechEngine
{
    public const int SampleRate = 16000;
    private readonly OfflineRecognizer _recognizer;

    public string Id { get; }

    public ParakeetEngine(string modelDirectory, string id = "parakeet-v3", int threads = 0)
    {
        Id = id;
        var config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = SampleRate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = Require(modelDirectory, "encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = Require(modelDirectory, "decoder.int8.onnx");
        config.ModelConfig.Transducer.Joiner = Require(modelDirectory, "joiner.int8.onnx");
        config.ModelConfig.Tokens = Require(modelDirectory, "tokens.txt");
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.NumThreads = threads > 0 ? threads : DefaultThreads;
        config.DecodingMethod = "greedy_search";
        _recognizer = new OfflineRecognizer(config);
    }

    /// <summary>
    /// Few threads on purpose. Measured on a 20-thread i7, six were only 15% faster than three but used twice the
    /// processor time, because idle ones spin while they wait. Meetings run alongside video calls, so that matters.
    /// </summary>
    public static int DefaultThreads => Math.Clamp(Environment.ProcessorCount / 6, 2, 4);

    public SpeechResult Transcribe(ReadOnlySpan<float> samples)
    {
        if (samples.Length < SampleRate / 10) return SpeechResult.Empty;
        using var stream = _recognizer.CreateStream();
        stream.AcceptWaveform(SampleRate, samples.ToArray());
        _recognizer.Decode(stream);
        var result = stream.Result;
        var words = WordBuilder.Build(result.Tokens ?? [], result.Timestamps ?? [], result.Durations);
        // The model's own text leaves out some spaces, as in "about$10,000". The words have them right.
        var text = words.Count > 0 ? string.Join(' ', words.Select(w => w.Text)) : result.Text.Trim();
        return new SpeechResult(text, words, samples.Length / (double)SampleRate);
    }

    public void Dispose() => _recognizer.Dispose();

    private static string Require(string directory, string file)
    {
        var path = Path.Combine(directory, file);
        return File.Exists(path) ? path : throw new FileNotFoundException($"Speech model file is missing: {path}", path);
    }
}
