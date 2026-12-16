using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Media;

public sealed record DownloadedMedia(string Path, string Title);

/// <summary>Fetches the audio behind a video or podcast link. Only runs when the user adds a link.</summary>
public sealed partial class MediaDownloader(string mediaFolder, string toolsFolder)
{
    private const string YtDlpReleases = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    private static readonly TimeSpan UpdateAfter = TimeSpan.FromDays(14);

    private string YtDlp => Path.Combine(toolsFolder, "yt-dlp.exe");

    public static bool IsLink(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    public async Task<DownloadedMedia> DownloadAsync(string url, Guid id, Action<double?> progress, CancellationToken ct)
    {
        if (!IsLink(url)) throw new ArgumentException("That is not a web link.");
        Directory.CreateDirectory(mediaFolder);
        return ParseApplePodcast(url) is { } podcast
            ? await DownloadPodcastAsync(podcast.Show, podcast.Episode, id, progress, ct)
            : await DownloadWithYtDlpAsync(url, id, progress, ct);
    }

    // ---- Apple Podcasts, through Apple's public lookup service

    internal static (string Show, string? Episode)? ParseApplePodcast(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "podcasts.apple.com") return null;
        var show = ShowId().Match(uri.AbsolutePath);
        if (!show.Success) return null;
        var episode = EpisodeId().Match(uri.Query);
        return (show.Groups[1].Value, episode.Success ? episode.Groups[1].Value : null);
    }

    private async Task<DownloadedMedia> DownloadPodcastAsync(
        string show, string? episode, Guid id, Action<double?> progress, CancellationToken ct)
    {
        using var lookup = JsonDocument.Parse(await FileDownloader.Http.GetStringAsync(
            $"https://itunes.apple.com/lookup?id={show}&entity=podcastEpisode&limit=200", ct));
        var (title, audio) = FindEpisode(lookup.RootElement, episode)
            ?? throw new InvalidOperationException("Apple Podcasts does not list that episode. Only a show's latest 200 can be found.");

        var extension = Path.GetExtension(new Uri(audio).AbsolutePath);
        if (extension is not (".mp3" or ".m4a" or ".mp4" or ".aac" or ".wav")) extension = ".mp3";
        var path = Path.Combine(mediaFolder, id + extension);
        await FileDownloader.DownloadAsync(audio, path, null, progress, ct);
        return new DownloadedMedia(path, title);
    }

    /// <summary>Finds one episode, or the newest when the link is to the show itself.</summary>
    internal static (string Title, string Url)? FindEpisode(JsonElement lookup, string? episode)
    {
        foreach (var item in lookup.GetProperty("results").EnumerateArray())
        {
            if (!item.TryGetProperty("episodeUrl", out var url) || !item.TryGetProperty("trackId", out var id)) continue;
            if (episode is null || id.GetInt64().ToString(CultureInfo.InvariantCulture) == episode)
                return (item.GetProperty("trackName").GetString() ?? "Podcast", url.GetString()!);
        }
        return null;
    }

    // ---- Everything else, through yt-dlp

    private async Task<DownloadedMedia> DownloadWithYtDlpAsync(string url, Guid id, Action<double?> progress, CancellationToken ct)
    {
        await EnsureYtDlpAsync(progress, ct);
        var start = new ProcessStartInfo(YtDlp)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        string[] arguments =
        [
            "--ignore-config", "--no-playlist", "--no-simulate", "--newline", "--progress", "--encoding", "utf-8",
            "--retries", "3", "--concurrent-fragments", "4",
            // Windows can decode m4a everywhere, without needing ffmpeg.
            "-f", "bestaudio[ext=m4a]/bestaudio[ext=mp3]/bestaudio/best",
            "--progress-template", "download:PROGRESS %(progress._percent_str)s",
            "--print", "before_dl:TITLE %(title)s", "--print", "after_move:FILE %(filepath)s",
            "-o", Path.Combine(mediaFolder, id + ".%(ext)s"),
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        if (FindOnPath("node.exe") is { } node) { start.ArgumentList.Add("--js-runtimes"); start.ArgumentList.Add($"node:{node}"); }
        // Everything after "--" is a link, so a crafted one can never be read as an option.
        start.ArgumentList.Add("--");
        start.ArgumentList.Add(url.Trim());

        using var process = Process.Start(start)!;
        await using var kill = ct.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });
        string? title = null, file = null;
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        while (await process.StandardOutput.ReadLineAsync(CancellationToken.None) is { } line)
        {
            if (line.StartsWith("TITLE ", StringComparison.Ordinal)) title = line[6..];
            else if (line.StartsWith("FILE ", StringComparison.Ordinal)) file = line[5..];
            else if (ParsePercent(line) is { } percent) progress(percent);
        }
        await process.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();

        if (process.ExitCode != 0 || file is null || !File.Exists(file)) throw new InvalidOperationException(Explain(await errors));
        return new DownloadedMedia(file, string.IsNullOrWhiteSpace(title) ? url : title);
    }

    internal static double? ParsePercent(string line)
    {
        var match = Percent().Match(line);
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 100 : null;
    }

    internal static string Explain(string errors)
    {
        var line = errors.Split('\n').LastOrDefault(l => l.StartsWith("ERROR:", StringComparison.Ordinal));
        return line is null ? "The link could not be downloaded." : line["ERROR:".Length..].Trim();
    }

    /// <summary>Sites change often, so an old copy is replaced. Each copy is checked against the published checksum.</summary>
    private async Task EnsureYtDlpAsync(Action<double?> progress, CancellationToken ct)
    {
        var exists = File.Exists(YtDlp);
        if (exists && DateTime.UtcNow - File.GetLastWriteTimeUtc(YtDlp) < UpdateAfter) return;
        try
        {
            var sums = await FileDownloader.Http.GetStringAsync(YtDlpReleases + "SHA2-256SUMS", ct);
            var sha = sums.Split('\n').Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(p => p.Length == 2 && p[1] == "yt-dlp.exe")?[0]
                ?? throw new InvalidDataException("yt-dlp did not publish a checksum.");
            await FileDownloader.DownloadAsync(YtDlpReleases + "yt-dlp.exe", YtDlp, sha, progress, ct);
        }
        catch (Exception e) when (exists && e is HttpRequestException or IOException)
        {
            // The older copy may still work, for example when GitHub is unreachable.
        }
    }

    private static string? FindOnPath(string file) => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder.Trim('"'), file)).FirstOrDefault(File.Exists);

    [GeneratedRegex(@"/id(\d+)")] private static partial Regex ShowId();
    [GeneratedRegex(@"[?&]i=(\d+)")] private static partial Regex EpisodeId();
    [GeneratedRegex(@"^PROGRESS\s+([\d.]+)%")] private static partial Regex Percent();
}
