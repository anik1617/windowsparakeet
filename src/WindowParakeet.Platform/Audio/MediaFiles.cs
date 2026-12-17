using System.IO;
using System.Runtime.InteropServices;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using WindowParakeet.Core.Transcription;

namespace WindowParakeet.Platform.Audio;

/// <summary>Reads and writes audio with the codecs built into Windows, so nothing extra needs installing.</summary>
public sealed class MediaFiles : IAudioDecoder, IMeetingAudio
{
    public static readonly string[] Extensions =
        [".mp3", ".m4a", ".wav", ".flac", ".ogg", ".opus", ".aac", ".wma", ".mp4", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".m4v"];

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public float[] Decode(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("The file has been moved or deleted.", path);
        try
        {
            using var reader = new MediaFoundationReader(path);
            var source = Mono(reader.ToSampleProvider());
            if (source.WaveFormat.SampleRate != 16000) source = new WdlResamplingSampleProvider(source, 16000);

            var samples = new List<float>((int)Math.Min(reader.TotalTime.TotalSeconds * 16000 + 16000, int.MaxValue / 8));
            var buffer = new float[16000 * 10];
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                samples.AddRange(buffer.AsSpan(0, read));
            }
            return samples.ToArray();
        }
        catch (COMException e)
        {
            throw new InvalidDataException($"Windows cannot read the audio in this {Path.GetExtension(path)} file. It may be damaged or have no sound.", e);
        }
    }

    /// <summary>Makes a plain copy that any player understands.</summary>
    public void ConvertToWav(string path, string output, CancellationToken ct)
    {
        var samples = Decode(path, ct);
        var partial = output + ".part";
        using (var writer = new WaveFileWriter(partial, new WaveFormat(16000, 16, 1))) writer.WriteSamples(samples, 0, samples.Length);
        File.Move(partial, output, true);
    }

    public string? CreatePlayback(string folder)
    {
        var output = Path.Combine(folder, MeetingFiles.Playback);
        if (File.Exists(output)) return output;
        var tracks = new[] { MeetingFiles.Microphone, MeetingFiles.System }.Select(f => Path.Combine(folder, f)).Where(File.Exists).ToArray();
        var readers = tracks.Select(t => new AudioFileReader(t)).ToArray();
        var partial = Path.Combine(folder, "partial.m4a");
        try
        {
            // Windows' AAC encoder only accepts 44.1 or 48 kHz.
            var mixed = new WdlResamplingSampleProvider(new MixingSampleProvider(readers), 48000);
            MediaFoundationEncoder.EncodeToAac(new SampleToWaveProvider16(mixed), partial, 96000);
        }
        // Playback is a convenience. The original tracks are kept, so fall back to one of them.
        catch (Exception e) when (e is COMException or InvalidOperationException) { return tracks.FirstOrDefault(); }
        finally { foreach (var reader in readers) reader.Dispose(); }
        File.Move(partial, output, true);
        return output;
    }

    private static ISampleProvider Mono(ISampleProvider source) => source.WaveFormat.Channels switch
    {
        1 => source,
        2 => new StereoToMonoSampleProvider(source),
        _ => new DownmixProvider(source),
    };

    /// <summary>Averages every channel, for surround sound videos.</summary>
    private sealed class DownmixProvider(ISampleProvider source) : ISampleProvider
    {
        private readonly int _channels = source.WaveFormat.Channels;
        private float[] _buffer = [];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);

        public int Read(Span<float> output)
        {
            var needed = output.Length * _channels;
            if (_buffer.Length < needed) _buffer = new float[needed];
            var frames = source.Read(_buffer.AsSpan(0, needed)) / _channels;
            for (var i = 0; i < frames; i++)
            {
                float sum = 0;
                for (var c = 0; c < _channels; c++) sum += _buffer[i * _channels + c];
                output[i] = sum / _channels;
            }
            return frames;
        }
    }
}
