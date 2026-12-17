using SherpaOnnx;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Core.Speech;

/// <summary>Works out who spoke when, using pyannote segmentation and WeSpeaker voice embeddings.</summary>
public sealed class SherpaDiarizer(ModelCatalog catalog) : IDiarizer
{
    private static readonly SpeechModel Model = ModelCatalog.Get(ModelCatalog.Speakers);

    public bool IsAvailable => catalog.IsInstalled(Model);

    public IReadOnlyList<SpeakerTurn> Diarize(float[] samples, int? speakers, CancellationToken ct)
    {
        var folder = catalog.FolderOf(Model);
        var config = new OfflineSpeakerDiarizationConfig();
        config.Segmentation.Pyannote.Model = Path.Combine(folder, Model.Files[0].Installs);
        config.Segmentation.NumThreads = ParakeetEngine.DefaultThreads;
        config.Embedding.Model = Path.Combine(folder, Model.Files[1].Installs);
        config.Embedding.NumThreads = ParakeetEngine.DefaultThreads;
        config.Clustering.NumClusters = speakers ?? -1; // -1 works it out, using the threshold below
        config.Clustering.Threshold = 0.5f;
        config.MinDurationOn = 0.3f;
        config.MinDurationOff = 0.5f;

        using var diarizer = new OfflineSpeakerDiarization(config);
        // A non-zero return is how sherpa-onnx is told to stop early.
        OfflineSpeakerDiarizationProgressCallback callback = (_, _, _) => ct.IsCancellationRequested ? 1 : 0;
        var turns = diarizer.ProcessWithCallback(samples, callback, 0);
        GC.KeepAlive(callback);
        ct.ThrowIfCancellationRequested();
        return turns.Select(t => new SpeakerTurn(t.Start, t.End, t.Speaker)).OrderBy(t => t.Start).ToList();
    }
}
