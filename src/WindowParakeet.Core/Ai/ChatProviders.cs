using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WindowParakeet.Core.Media;

namespace WindowParakeet.Core.Ai;

public sealed record ChatTurn(bool IsUser, string Text);

/// <summary>Quick requests favour speed, for text the user is waiting to paste.</summary>
public sealed record ChatRequest(string System, IReadOnlyList<ChatTurn> Turns, bool Quick = false);

public interface IChatProvider
{
    IAsyncEnumerable<string> StreamAsync(ChatRequest request, CancellationToken ct);
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct);
}

public sealed class AiException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record AiProviderInfo(string Id, string Name, string BaseUrl, bool NeedsKey, string DefaultModel = "")
{
    public const string Claude = "anthropic";
    public const string Custom = "custom";
    public const string Command = "command";

    public bool IsLocal => Id is "ollama" or "lmstudio";

    public static readonly AiProviderInfo[] All =
    [
        new(Claude, "Anthropic (Claude)", "", true, "claude-opus-5-5"),
        new("openai", "OpenAI", "https://api.openai.com/v1", true),
        new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", true),
        new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1", true),
        new("moonshot", "Moonshot (Kimi)", "https://api.moonshot.ai/v1", true),
        new("deepseek", "DeepSeek", "https://api.deepseek.com/v1", true),
        new("qwen", "Qwen", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1", true),
        new("zai", "Z.AI", "https://api.z.ai/api/paas/v4", true),
        new("minimax", "MiniMax", "https://api.minimax.io/v1", true),
        new("ollama", "Ollama (on this PC)", "http://localhost:11434/v1", false),
        new("lmstudio", "LM Studio (on this PC)", "http://localhost:1234/v1", false),
        new(Custom, "Other OpenAI-compatible server", "", false),
        new(Command, "Command line (Claude Code, Codex...)", "", false),
    ];

    public static AiProviderInfo? Get(string? id) => All.FirstOrDefault(p => p.Id == id);
}

/// <summary>Any service that speaks the OpenAI chat format, local or hosted.</summary>
public sealed class OpenAiCompatibleProvider(string baseUrl, string? key, string model, HttpClient? http = null) : IChatProvider
{
    private readonly HttpClient _http = http ?? FileDownloader.Http;
    private readonly string _baseUrl = baseUrl.TrimEnd('/');

    public async IAsyncEnumerable<string> StreamAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        var messages = new List<object> { new { role = "system", content = request.System } };
        messages.AddRange(request.Turns.Select(t => (object)new { role = t.IsUser ? "user" : "assistant", content = t.Text }));
        using var message = Request(HttpMethod.Post, "/chat/completions");
        message.Content = JsonContent.Create(new { model, messages, stream = true });

        using var response = await SendAsync(message, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct), Encoding.UTF8);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            if (ReadDelta(data) is { Length: > 0 } text) yield return text;
        }
    }

    internal static string? ReadDelta(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error)) throw new AiException(ErrorText(error) ?? "The AI service stopped early.");
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) return null;
        return choices[0].TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object
            && delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
            ? content.GetString() : null;
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct)
    {
        using var message = Request(HttpMethod.Get, "/models");
        using var response = await SendAsync(message, ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.GetProperty("data").EnumerateArray()
            .Select(m => m.GetProperty("id").GetString()!).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        if (!Uri.TryCreate(_baseUrl + path, UriKind.Absolute, out var uri)) throw new AiException("Enter the server's address in Settings.");
        var message = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrEmpty(key)) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return message;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
    {
        HttpResponseMessage response;
        try { response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException e) { throw new AiException($"Could not reach {message.RequestUri!.Host}. Is it running?", e); }
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new AiException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The AI service rejected the API key.",
                HttpStatusCode.TooManyRequests => "The AI service is busy or out of credit. Try again shortly.",
                _ => ParseError(body) ?? $"The AI service returned an error ({(int)response.StatusCode}).",
            });
        }
    }

    private static string? ParseError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error)
                ? ErrorText(error) : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? ErrorText(JsonElement error) => error.ValueKind switch
    {
        JsonValueKind.String => error.GetString(),
        JsonValueKind.Object when error.TryGetProperty("message", out var message) => message.GetString(),
        _ => null,
    };
}

/// <summary>
/// Sends the prompt to a command the user configured, such as "claude -p". These are often agents that can act on the
/// PC, and transcripts can contain text written by strangers, so known agents run with their tools switched off.
/// </summary>
public sealed partial class CommandProvider(string command) : IChatProvider
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Takes away an agent's tools, unless the user chose its tools or sandbox themselves. The agent is recognised by any
    /// path and behind launchers such as npx or wsl. If its tools cannot be switched off reliably, nothing is run.
    /// </summary>
    internal static string WithoutTools(string command)
    {
        command = command.Trim();
        var words = Token().Matches(command).Select(m => m.Value.Replace("\"", "")).ToList();
        var at = words.FindIndex(w => AgentName().IsMatch(w));
        // Mentioned, but not as a plain program name. For example cmd /c "claude -p", where options would go to cmd.
        var hidden = words.Where((_, i) => i != at).Any(w => w.Contains("claude", StringComparison.OrdinalIgnoreCase) || w.Contains("codex", StringComparison.OrdinalIgnoreCase));
        if (at < 0 && !hidden) return command;

        // Options are added at the end, where a pipe or second command would receive them instead of the agent.
        var options = words.Skip(at + 1).ToList();
        if (hidden || command.IndexOfAny(['|', '&', '<', '>', '^', '%', '\n', '\r']) >= 0 || options.Contains("--"))
            throw new AiException("Use a simple command such as \"claude -p\", so its tools can be switched off safely.");

        bool Has(params string[] names) => options.Any(o => names.Any(n => o == n || o.StartsWith(n + "=", StringComparison.Ordinal)));
        return AgentName().Match(words[at]).Groups[1].Value.Equals("claude", StringComparison.OrdinalIgnoreCase)
            ? Has("--tools") ? command : command + " --tools \"\" --strict-mcp-config --no-session-persistence"
            : Has("--sandbox", "-s") ? command : command + " --sandbox read-only";
    }

    // A word is any run of characters in which spaces only appear inside double quotes.
    [GeneratedRegex("(?:[^\\s\"]|\"[^\"]*\"?)+")] private static partial Regex Token();
    // Matches "claude", "C:\x\claude.exe", "@openai/codex@latest" and "@anthropic-ai/claude-code".
    [GeneratedRegex(@"(?:^|[\\/])(claude|codex)(?:-code)?(?:\.(?:exe|cmd|bat|ps1|js))?(?:@[\w.-]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex AgentName();

    public async IAsyncEnumerable<string> StreamAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command)) throw new AiException("Enter a command in Settings.");
        var prompt = new StringBuilder(request.System).AppendLine().AppendLine();
        foreach (var turn in request.Turns) prompt.Append(turn.IsUser ? "User: " : "Assistant: ").AppendLine(turn.Text).AppendLine();

        // An empty folder, so a coding agent does not go exploring the user's files.
        var folder = Directory.CreateTempSubdirectory("windowparakeet-ai");
        try
        {
            var start = new ProcessStartInfo("cmd.exe")
            {
                // The command is the user's own setting. Transcript text only ever travels through standard input.
                Arguments = $"/d /s /c \"{WithoutTools(command)}\"", WorkingDirectory = folder.FullName, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Limit);
            using var process = Process.Start(start)!;
            await using var kill = timeout.Token.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });

            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.StandardInput.WriteAsync(prompt.ToString());
                process.StandardInput.Close();
            }
            catch (IOException) { /* The command exited without reading everything. Its exit code tells us why. */ }
            await process.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new AiException("The command took longer than five minutes.");
            if (process.ExitCode != 0) throw new AiException($"The command failed: {Shorten((await errors).Trim())}");
            yield return (await output).Trim();
        }
        finally
        {
            try { folder.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static string Shorten(string text) => text.Length == 0 ? "no reason given" : text.Length > 300 ? text[..300] + "..." : text;

    public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
}
