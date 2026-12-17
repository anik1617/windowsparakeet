using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WindowParakeet.Core;
using WindowParakeet.Core.Ai;
using WindowParakeet.Core.Data;

namespace WindowParakeet.Tests.Ai;

public sealed class AiTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-test").FullName;
    private readonly FakeServer _server = new();
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }

    private static async Task<string> ReadAsync(IChatProvider provider, string text = "hi")
    {
        var answer = new StringBuilder();
        await foreach (var part in provider.StreamAsync(new ChatRequest("sys", [new(true, text)]), default)) answer.Append(part);
        return answer.ToString();
    }

    private OpenAiCompatibleProvider Provider(string? key = "k") => new("http://ai.test/v1/", key, "m1", new HttpClient(_server));

    [Fact]
    public async Task StreamsAnswers()
    {
        _server.Body = """
            : keep-alive

            data: {"choices":[{"delta":{"role":"assistant","content":null}}]}

            data: {"choices":[{"delta":{"content":"Hel"}}]}

            data: {"choices":[{"delta":{"content":"lo"}}]}

            data: {"choices":[],"usage":{}}

            data: [DONE]
            """;
        Assert.Equal("Hello", await ReadAsync(Provider()));
        Assert.Equal(("http://ai.test/v1/chat/completions", "Bearer k"), (_server.Url, _server.Authorization));
        using var sent = JsonDocument.Parse(_server.Sent!);
        Assert.Equal("sys", sent.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}", "rejected the API key")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"no such model"}}""", "no such model")]
    [InlineData(HttpStatusCode.BadGateway, "<html>", "(502)")]
    public async Task ExplainsFailures(HttpStatusCode status, string body, string expected)
    {
        (_server.Status, _server.Body) = (status, body);
        Assert.Contains(expected, (await Assert.ThrowsAsync<AiException>(() => ReadAsync(Provider()))).Message);
    }

    [Fact]
    public async Task ErrorsInsideAStreamAreNotMistakenForAnAnswer()
    {
        _server.Body = "data: {\"error\":{\"message\":\"overloaded\"}}\n\n";
        Assert.Equal("overloaded", (await Assert.ThrowsAsync<AiException>(() => ReadAsync(Provider()))).Message);
    }

    [Fact]
    public async Task ListsModels()
    {
        _server.Body = """{"data":[{"id":"b"},{"id":"A"}]}""";
        Assert.Equal(["A", "b"], await Provider().ListModelsAsync(default));
    }

    [Fact]
    public async Task CommandsReceiveTextOnlyThroughStandardInput()
    {
        // "more" echoes its input. Were the text ever put on the command line, "& echo HACKED" would run.
        var answer = await ReadAsync(new CommandProvider("more"), "a & echo HACKED | x");
        Assert.Contains("User: a & echo HACKED | x", answer);
        var failure = await Assert.ThrowsAsync<AiException>(() => ReadAsync(new CommandProvider("exit 3")));
        Assert.Contains("failed", failure.Message);
    }

    [Theory]
    [InlineData("claude -p", "claude -p --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("\"claude.exe\" -p", "\"claude.exe\" -p --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("claude -p --tools Read", "claude -p --tools Read")]
    [InlineData("codex exec", "codex exec --sandbox read-only")]
    [InlineData("my-llm --fast", "my-llm --fast")]
    [InlineData("\"C:\\Program Files\\Claude Code\\claude.exe\" -p", "\"C:\\Program Files\\Claude Code\\claude.exe\" -p --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("npx --tools claude -p", "npx --tools claude -p --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("npx @openai/codex@latest exec", "npx @openai/codex@latest exec --sandbox read-only")]
    [InlineData("wsl CLAUDE -p", "wsl CLAUDE -p --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("claude -p \"about --tools\"", "claude -p \"about --tools\" --tools \"\" --strict-mcp-config --no-session-persistence")]
    [InlineData("codex exec --sandbox=read-only", "codex exec --sandbox=read-only")]
    public void KnownAgentsLoseTheirTools(string command, string expected) => Assert.Equal(expected, CommandProvider.WithoutTools(command));

    [Theory]
    [InlineData("claude -p | more")]
    [InlineData("cd x & claude -p")]
    [InlineData("claude -p -- hello")]
    [InlineData("codex exec %ARGS%")]
    [InlineData("cmd /c \"claude -p\"")]
    [InlineData("powershell -Command \"codex exec --sandbox read-only\"")]
    [InlineData("my-claude-wrapper.cmd -p")]
    public void AgentsThatCannotBeRestrictedDoNotRun(string command) => Assert.Throws<AiException>(() => CommandProvider.WithoutTools(command));

    [Fact]
    public async Task ServiceSavesSummariesAndOnlyFinishedChats()
    {
        var library = new LibraryStore(Path.Combine(_dir, "t.db"));
        var settings = new SettingsStore(Path.Combine(_dir, "s.json"));
        var service = new AiService(settings, new NoSecrets(), library);
        Assert.False(service.IsConfigured);
        settings.Update(s => s with { AiProvider = AiProviderInfo.Command, AiCommand = "more" });
        Assert.True(service.IsConfigured);

        var t = new Transcript { Title = "x", Text = "we chose blue", Notes = "ask Sam" };
        library.AddTranscript(t);
        await service.RunAutoPromptsAsync(t, default);
        Assert.Empty(library.Results(t.Id)); // never automatic for command-line agents
        await service.RunPromptAsync(t, library.Prompts(PromptCategory.Result)[0], null, default);
        var summary = library.Results(t.Id).Single();
        Assert.Equal("Summary", summary.PromptName);
        Assert.Contains("<transcript>\r\nwe chose blue".ReplaceLineEndings(), summary.Content.ReplaceLineEndings());
        Assert.Contains("ask Sam", summary.Content);
        Assert.Contains("Write in English.", summary.Content); // an English meeting was once summarised in German

        settings.Update(s => s with { AiCommand = "exit 1" });
        await Assert.ThrowsAsync<AiException>(() => service.AskAsync(t, "which colour?", null, default));
        Assert.Empty(library.Chat(t.Id));

        settings.Update(s => s with { AiCommand = "more" });
        await service.AskAsync(t, "which colour?", null, default);
        Assert.Equal(["user", "assistant"], library.Chat(t.Id).Select(m => m.Role));
    }

    [Fact]
    public void HostedProvidersNeedAKey()
    {
        var settings = new SettingsStore(Path.Combine(_dir, "s.json"));
        settings.Update(s => s with { AiProvider = AiProviderInfo.Claude });
        var service = new AiService(settings, new NoSecrets(), new LibraryStore(Path.Combine(_dir, "t.db")));
        Assert.False(service.IsConfigured);
        Assert.Contains("API key", Assert.Throws<AiException>(service.CreateProvider).Message);
    }

    private sealed class NoSecrets : ISecretStore
    {
        public string? Get(string name) => null;
        public void Set(string name, string? value) { }
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Body = "";
        public string? Url, Authorization, Sent;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            (Url, Authorization) = (request.RequestUri!.ToString(), request.Headers.Authorization?.ToString());
            if (request.Content is not null) Sent = await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Status) { Content = new StringContent(Body) };
        }
    }
}
