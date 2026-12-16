using System.Security.Cryptography;

namespace WindowParakeet.Core.Media;

public static class FileDownloader
{
    public static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WindowParakeet");
        return client;
    }

    /// <summary>Downloads to a temporary name and only moves it into place once complete and, if given, verified.</summary>
    public static async Task DownloadAsync(
        string url, string destination, string? sha256, Action<double?>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var partial = destination + ".part";
        try
        {
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(partial);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[1 << 17];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    hash.AppendData(buffer, 0, read);
                    done += read;
                    progress?.Invoke(total > 0 ? done / (double)total : null);
                }
                if (total is { } expected && done != expected) throw new IOException("The download was cut short. Try again.");
                if (sha256 is not null && !Convert.ToHexString(hash.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded file did not match its published checksum, so it was discarded.");
            }
            File.Move(partial, destination, true);
        }
        finally { File.Delete(partial); }
    }
}
