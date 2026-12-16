using System.Diagnostics;
using NAudio.Wave;
using WindowParakeet.Core;
using WindowParakeet.Core.Speech;

var dir = Path.Combine(AppPaths.Models, "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8");
var threads = args.Length > 1 ? int.Parse(args[1]) : 0;
var sw = Stopwatch.StartNew();
using var engine = new ParakeetEngine(dir, threads: threads);
Console.WriteLine($"load {sw.ElapsedMilliseconds} ms, threads {(threads > 0 ? threads : ParakeetEngine.DefaultThreads)}, runtime {Environment.Version}");
foreach (var wav in Directory.GetFiles(args[0], "*.wav"))
{
    using var reader = new AudioFileReader(wav);
    var s = new float[reader.Length / 4]; var n = reader.Read(s);
    for (var pass = 0; pass < 2; pass++)
    {
        sw.Restart();
        var r = engine.Transcribe(s.AsSpan(0, n));
        Console.WriteLine($"{Path.GetFileName(wav)} pass{pass} {r.AudioSeconds:F1}s audio in {sw.ElapsedMilliseconds} ms ({r.AudioSeconds * 1000 / sw.ElapsedMilliseconds:F0}x)");
        if (pass == 1) { Console.WriteLine("  " + r.Text); Console.WriteLine("  " + string.Join(" | ", r.Words.Take(5).Select(w => $"{w.Text} {w.Start:F2}-{w.End:F2}"))); }
    }
}
Console.WriteLine($"memory {Process.GetCurrentProcess().WorkingSet64 / 1048576} MB");
