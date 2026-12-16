using System.Buffers.Binary;

namespace WindowParakeet.Core.Meetings;

/// <summary>
/// Writes one side of a meeting to a WAV file that stays playable if the app or PC crashes. Gaps are filled with
/// silence, because Windows sends nothing while the PC is quiet and the two sides must stay in step.
/// </summary>
public sealed class TrackWriter : IDisposable
{
    public const int Rate = 16000;
    private const int HeaderBytes = 44;
    /// <summary>Audio arrives in bursts, so small differences from the clock are normal and left alone.</summary>
    private const long ToleranceSamples = Rate / 4;

    private readonly FileStream _file;
    private long _samples;
    private long _flushedAt;

    public TrackWriter(string path)
    {
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        WriteHeader();
    }

    public double Seconds => _samples / (double)Rate;

    /// <param name="clockSeconds">Recording time when these samples finished arriving.</param>
    public void Write(ReadOnlySpan<float> samples, double clockSeconds)
    {
        var missing = (long)(clockSeconds * Rate) - samples.Length - _samples;
        if (missing > ToleranceSamples) WriteSilence(missing);

        var bytes = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
        _file.Write(bytes);
        _samples += samples.Length;

        if (_samples - _flushedAt > Rate * 5) Flush();
    }

    /// <summary>Pads to the full meeting length, then closes the file.</summary>
    public void Finish(double clockSeconds)
    {
        var missing = (long)(clockSeconds * Rate) - _samples;
        if (missing > 0) WriteSilence(missing);
        Dispose();
    }

    private void WriteSilence(long samples)
    {
        var zeros = new byte[Rate * 2];
        for (var left = samples * 2; left > 0; left -= zeros.Length) _file.Write(zeros, 0, (int)Math.Min(left, zeros.Length));
        _samples += samples;
    }

    private void Flush()
    {
        WriteHeader();
        _file.Flush();
        _flushedAt = _samples;
    }

    private void WriteHeader()
    {
        var header = new byte[HeaderBytes];
        // WAV sizes are 32-bit, which is enough for about 37 hours at this rate.
        var data = (uint)Math.Min(_samples * 2, uint.MaxValue - HeaderBytes);
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), data + HeaderBytes - 8);
        "WAVEfmt "u8.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(20), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), Rate);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28), Rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(34), 16);
        "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), data);
        _file.Position = 0;
        _file.Write(header);
        _file.Position = _file.Length;
    }

    public void Dispose()
    {
        if (!_file.CanWrite) return;
        Flush();
        _file.Dispose();
    }
}
