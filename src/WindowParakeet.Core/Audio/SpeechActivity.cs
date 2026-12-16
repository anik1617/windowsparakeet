namespace WindowParakeet.Core.Audio;

/// <summary>Quick loudness checks that find pauses without another model.</summary>
public static class SpeechActivity
{
    private const int Frame = 800; // 50 ms at 16 kHz
    private const double Silence = 0.0025;

    public static bool HasSound(ReadOnlySpan<float> samples)
    {
        for (var i = 0; i < samples.Length; i += Frame)
            if (Loudness(samples.Slice(i, Math.Min(Frame, samples.Length - i))) > Silence) return true;
        return false;
    }

    /// <summary>
    /// How many samples at the end are quiet compared with the loud parts. Judging by contrast works for both a
    /// whispering and a shouting speaker, and with background noise.
    /// </summary>
    public static int TrailingQuiet(ReadOnlySpan<float> samples)
    {
        var frames = new double[samples.Length / Frame];
        if (frames.Length == 0) return 0;
        var offset = samples.Length - frames.Length * Frame; // line the frames up with the end
        for (var i = 0; i < frames.Length; i++) frames[i] = Loudness(samples.Slice(offset + i * Frame, Frame));

        var loud = frames.Order().ElementAt(frames.Length * 9 / 10);
        var limit = Math.Max(Silence, loud * 0.12);
        var quiet = 0;
        while (quiet < frames.Length && frames[^(quiet + 1)] < limit) quiet++;
        return quiet * Frame;
    }

    private static double Loudness(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (var s in samples) sum += s * (double)s;
        return Math.Sqrt(sum / Math.Max(1, samples.Length));
    }
}
