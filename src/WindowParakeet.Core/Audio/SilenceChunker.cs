namespace WindowParakeet.Core.Audio;

/// <summary>Splits long audio into model-sized pieces, cutting at the quietest point near each limit.</summary>
public static class SilenceChunker
{
    public static IEnumerable<(int Start, int Length)> Split(
        float[] samples, int sampleRate = 16000, double maxSeconds = 24, double searchSeconds = 8)
    {
        var max = (int)(maxSeconds * sampleRate);
        var search = (int)(searchSeconds * sampleRate);
        var start = 0;
        while (samples.Length - start > max)
        {
            var cut = QuietestPoint(samples, start + max - search, start + max, sampleRate / 10);
            yield return (start, cut - start);
            start = cut;
        }
        if (samples.Length > start) yield return (start, samples.Length - start);
    }

    private static int QuietestPoint(float[] samples, int from, int to, int window)
    {
        var best = to;
        var bestEnergy = double.MaxValue;
        for (var i = from; i + window <= to; i += window / 2)
        {
            double energy = 0;
            for (var j = i; j < i + window; j++) energy += samples[j] * (double)samples[j];
            // "<=" prefers the latest equally quiet point, which keeps chunks long.
            if (energy <= bestEnergy) { bestEnergy = energy; best = i + window / 2; }
        }
        return best;
    }
}
