using System.Diagnostics;
using WindowParakeet.Core.Media;

namespace WindowParakeet.Core.Speech;

public sealed record ModelFile(string Url, long Bytes, string? Sha256, string Installs);

public sealed record SpeechModel(string Id, string Name, string Description, string Folder, ModelFile[] Files)
{
    public long Bytes => Files.Sum(f => f.Bytes);
}

/// <summary>Models the app can download. All come from the sherpa-onnx project's GitHub releases.</summary>
public sealed class ModelCatalog(string modelsFolder)
{
    public const string DefaultSpeech = "parakeet-v3";
    public const string Speakers = "speakers";
    private const string Releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/";

    public static readonly SpeechModel[] All =
    [
        new(DefaultSpeech, "Parakeet v3", "25 European languages, detected automatically. Recommended.",
            "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8",
            [new(Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2", 488251891,
                "a2bc508667e1016024d4a335627c1f3d866a0b9e70a2279fed299b18e756e3d1", "encoder.int8.onnx")]),
        new("parakeet-v2", "Parakeet v2", "English only, and slightly more accurate for it.",
            "sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8",
            [new(Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8.tar.bz2", 482440461,
                "6fc4426b54aa549a0019b8a75b8dea59164e71790a37ac56a045ad57f915f714", "encoder.int8.onnx")]),
        new(Speakers, "Speaker labels", "Works out who said what in meetings and files.", "speakers",
        [
            new(Releases + "speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2", 6958444,
                "24615ee884c897d9d2ba09bb4d30da6bb1b15e685065962db5b02e76e4996488",
                "sherpa-onnx-pyannote-segmentation-3-0/model.onnx"),
            new(Releases + "speaker-recongition-models/wespeaker_en_voxceleb_resnet34_LM.onnx", 26530589,
                "ce2c5db3fb2c438f1d58de35577c951bc27ea0d41ef74968de4a480a1a59e39b", "wespeaker_en_voxceleb_resnet34_LM.onnx"),
        ]),
    ];

    public static SpeechModel Get(string id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];

    public string FolderOf(SpeechModel model) => Path.Combine(modelsFolder, model.Folder);

    public bool IsInstalled(SpeechModel model) => model.Files.All(f => File.Exists(Path.Combine(FolderOf(model), f.Installs)));

    public async Task InstallAsync(SpeechModel model, Action<double>? progress, CancellationToken ct)
    {
        long finished = 0;
        foreach (var file in model.Files)
        {
            var target = Path.Combine(FolderOf(model), file.Installs);
            if (!File.Exists(target))
            {
                var before = finished;
                void Report(double? f) => progress?.Invoke((before + (f ?? 0) * file.Bytes) / model.Bytes);
                if (file.Url.EndsWith(".tar.bz2", StringComparison.Ordinal)) await InstallArchiveAsync(model, file, Report, ct);
                else await FileDownloader.DownloadAsync(file.Url, target, file.Sha256, Report, ct);
                if (!File.Exists(target)) throw new InvalidDataException($"The download for {model.Name} is missing a file.");
            }
            finished += file.Bytes;
        }
    }

    public void Remove(SpeechModel model)
    {
        if (Directory.Exists(FolderOf(model))) Directory.Delete(FolderOf(model), true);
    }

    private async Task InstallArchiveAsync(SpeechModel model, ModelFile file, Action<double?> progress, CancellationToken ct)
    {
        var staging = Path.Combine(modelsFolder, $".{model.Id}-{Guid.NewGuid():N}");
        var archive = Path.Combine(staging, "download.tar.bz2");
        try
        {
            await FileDownloader.DownloadAsync(file.Url, archive, file.Sha256, progress, ct);
            var contents = Path.Combine(staging, "contents");
            Directory.CreateDirectory(contents);

            // tar.exe ships with Windows 10 and later, and .NET itself cannot read bzip2.
            var tar = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"))
            {
                CreateNoWindow = true, RedirectStandardError = true,
            };
            foreach (var argument in new[] { "-xf", archive, "-C", contents }) tar.ArgumentList.Add(argument);
            using var process = Process.Start(tar)!;
            var errors = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new InvalidDataException($"Could not unpack the model: {errors.Trim()}");

            var unpacked = Directory.GetDirectories(contents).Single();
            var destination = Path.GetFileName(unpacked) == model.Folder
                ? FolderOf(model) : Path.Combine(FolderOf(model), Path.GetFileName(unpacked));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (Directory.Exists(destination)) Directory.Delete(destination, true);
            Directory.Move(unpacked, destination);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
    }
}
