using WindowParakeet.Core;
using WindowParakeet.Core.Audio;
using WindowParakeet.Core.Speech;
using WindowParakeet.Platform.Audio;

var model = ModelCatalog.Get("parakeet-v3"); var catalog = new ModelCatalog(AppPaths.Models);
var one = new MediaFiles().Decode(Path.Combine(catalog.FolderOf(model), "test_wavs", "en.wav"), default);
var all = Enumerable.Repeat(one, 12).SelectMany(s => s).ToArray();
using var engine = new ParakeetEngine(catalog.FolderOf(model));
Console.WriteLine($"one={one.Length / 16000.0:F2}s");
foreach (var (start, length) in SilenceChunker.Split(all))
{
    var r = engine.Transcribe(all.AsSpan(start, length));
    Console.WriteLine($"[{start / 16000.0:F2} +{length / 16000.0:F2}] cut at {(start + length) % one.Length / 16000.0:F2}s into sentence\n  {r.Text}");
}
