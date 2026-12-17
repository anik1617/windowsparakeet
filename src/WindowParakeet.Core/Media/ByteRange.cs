using System.Globalization;

namespace WindowParakeet.Core.Media;

/// <summary>The part of a file to send when a player asks for "bytes=100-200". Long requests get their first 2 MB and the player asks again.</summary>
public sealed record ByteRange(long Start, int Length)
{
    private const int Most = 2 * 1024 * 1024;

    /// <summary>Returns null when the request lies outside the file or cannot be understood.</summary>
    public static ByteRange? Parse(string? header, long fileLength)
    {
        if (fileLength <= 0) return null;
        long start = 0, end = fileLength - 1;
        if (!string.IsNullOrWhiteSpace(header))
        {
            if (!header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return null;
            var parts = header["bytes=".Length..].Split(',')[0].Split('-');
            if (parts.Length != 2) return null;
            var hasStart = TryRead(parts[0], out var first);
            var hasEnd = TryRead(parts[1], out var last);
            if (!hasStart && !hasEnd) return null;
            // "bytes=-500" means the last 500 bytes.
            if (!hasStart) start = Math.Max(0, fileLength - last);
            else { start = first; if (hasEnd) end = Math.Min(last, end); }
        }
        return start > end ? null : new ByteRange(start, (int)Math.Min(end - start + 1, Most));
    }

    private static bool TryRead(string text, out long value) =>
        long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
