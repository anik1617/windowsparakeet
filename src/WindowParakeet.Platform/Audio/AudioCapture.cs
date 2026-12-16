using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using WindowParakeet.Core.Dictation;

namespace WindowParakeet.Platform.Audio;

public sealed record AudioDevice(string Id, string Name);

public delegate void SamplesHandler(ReadOnlySpan<float> samples);

/// <summary>One live audio source, always delivered as 16 kHz mono.</summary>
public sealed class AudioCapture : IDisposable
{
    private static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
    private readonly WasapiRecorder _recorder;
    private readonly ManualResetEventSlim _stopped = new(true);
    private bool _stopRequested;

    public event SamplesHandler? Samples;
    /// <summary>The device vanished or failed while recording.</summary>
    public event Action<Exception?>? Interrupted;

    private AudioCapture(WasapiRecorder recorder)
    {
        _recorder = recorder;
        _recorder.DataAvailable += (buffer, flags, _, _) =>
        {
            var samples = MemoryMarshal.Cast<byte, float>(buffer);
            if (!flags.HasFlag(AudioClientBufferFlags.Silent)) Samples?.Invoke(samples);
            else Samples?.Invoke(new float[samples.Length]);
        };
        _recorder.RecordingStopped += (_, e) =>
        {
            _stopped.Set();
            if (!_stopRequested) Interrupted?.Invoke(e.Exception);
        };
    }

    /// <summary>Opens a microphone. With no device chosen, Windows follows the default one as it changes.</summary>
    public static AudioCapture Microphone(string? deviceId)
    {
        var builder = new WasapiRecorderBuilder().WithFormat(Format).WithBufferLength(50);
        if (deviceId is not null && Find(deviceId) is { } device) return new AudioCapture(builder.WithDevice(device).Build());

        using var devices = new MMDeviceEnumerator();
        if (!devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console))
            throw new InvalidOperationException("No microphone is connected.");
        return new AudioCapture(Task.Run(() => builder.WithDefaultDeviceStreamRouting().BuildAsync()).GetAwaiter().GetResult());
    }

    /// <summary>Captures whatever the PC is playing. Sends nothing at all while the PC is silent.</summary>
    public static AudioCapture SystemAudio() =>
        new(new WasapiRecorderBuilder().WithLoopbackCapture().WithFormat(Format).WithBufferLength(100).Build());

    public static List<AudioDevice> Microphones()
    {
        using var devices = new MMDeviceEnumerator();
        return devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(d => new AudioDevice(d.ID, d.FriendlyName)).ToList();
    }

    private static MMDevice? Find(string id)
    {
        using var devices = new MMDeviceEnumerator();
        return devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).FirstOrDefault(d => d.ID == id);
    }

    public void Start()
    {
        _stopped.Reset();
        _recorder.StartRecording();
    }

    /// <summary>Stops and waits until the last buffer has been delivered.</summary>
    public void Stop()
    {
        _stopRequested = true;
        _recorder.StopRecording();
        _stopped.Wait(1000);
    }

    public void Dispose()
    {
        if (!_stopped.IsSet) Stop();
        _recorder.Dispose();
    }
}

/// <summary>Keeps a dictation in memory. Nothing is written to disk.</summary>
public sealed class DictationMicrophone : IMicrophone
{
    private readonly Lock _lock = new();
    private readonly List<float> _samples = [];
    private AudioCapture? _capture;

    public event Action<float>? Level;

    public void Start(string? deviceId)
    {
        lock (_lock) _samples.Clear();
        var capture = AudioCapture.Microphone(deviceId);
        try
        {
            capture.Samples += OnSamples;
            capture.Start();
        }
        catch { capture.Dispose(); throw; }
        _capture = capture;
    }

    public float[] Stop()
    {
        _capture?.Stop();
        _capture?.Dispose();
        _capture = null;
        lock (_lock)
        {
            var all = _samples.ToArray();
            _samples.Clear();
            return all;
        }
    }

    private void OnSamples(ReadOnlySpan<float> samples)
    {
        lock (_lock) _samples.AddRange(samples);
        Level?.Invoke(AudioLevel.Of(samples));
    }
}

public static class AudioLevel
{
    /// <summary>Loudness from 0 (-60 dB or quieter) to 1 (full scale).</summary>
    public static float Of(ReadOnlySpan<float> samples)
    {
        if (samples.Length == 0) return 0;
        double sum = 0;
        foreach (var s in samples) sum += s * (double)s;
        var db = 10 * Math.Log10(sum / samples.Length + 1e-12);
        return (float)Math.Clamp((db + 60) / 60, 0, 1);
    }
}
