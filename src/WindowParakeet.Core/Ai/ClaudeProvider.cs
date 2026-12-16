using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace WindowParakeet.Core.Ai;

/// <summary>Claude, through Anthropic's official SDK.</summary>
public sealed class ClaudeProvider(string key, string model) : IChatProvider
{
    private readonly AnthropicClient _client = new() { ApiKey = key };

    // If one of these declines a request, the API can answer with a model suited to that topic instead.
    private static readonly string[] ModelsWithFallback =
        ["claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5"];

    public async IAsyncEnumerable<string> StreamAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 32000,
            System = request.System,
            Messages = request.Turns.Select(t => t.IsUser
                ? (BetaMessageParam)new BetaUserMessageParam { Content = t.Text }
                : new BetaAssistantMessageParam { Content = t.Text }).ToList(),
        };
        if (ModelsWithFallback.Contains(model))
            parameters = parameters with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };
        // Older models reject the effort setting.
        if (request.Quick && !model.Contains("-4"))
            parameters = parameters with { OutputConfig = new BetaOutputConfig { Effort = Effort.Low } };

        await using var events = _client.Beta.Messages.CreateStreaming(parameters, ct).GetAsyncEnumerator(ct);
        while (await NextAsync(events))
        {
            var current = events.Current;
            if (current.TryPickContentBlockDelta(out var block) && block.Delta.TryPickText(out var text)) yield return text.Text;
            else if (current.TryPickDelta(out var message) && message.Delta.StopReason is { } reason)
            {
                if (reason == BetaStopReason.Refusal) throw new AiException("Claude declined to answer this one.");
                if (reason == BetaStopReason.MaxTokens) throw new AiException("The answer was cut off because it became too long.");
            }
        }
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct)
    {
        try
        {
            var page = await _client.Models.List(cancellationToken: ct);
            return page.Items.Select(m => m.ID).ToList();
        }
        catch (AnthropicException e) { throw Explain(e); }
    }

    private static async Task<bool> NextAsync<T>(IAsyncEnumerator<T> events)
    {
        try { return await events.MoveNextAsync(); }
        catch (AnthropicException e) { throw Explain(e); }
    }

    private static AiException Explain(AnthropicException e) => new(e switch
    {
        AnthropicUnauthorizedException or AnthropicForbiddenException => "Anthropic rejected the API key.",
        AnthropicNotFoundException => "That Claude model is not available to this key. Choose another in Settings.",
        AnthropicRateLimitException => "Claude's rate limit was reached. Try again in a minute.",
        AnthropicOverloadedException or Anthropic5xxException => "Claude is busy right now. Try again shortly.",
        _ => $"Claude could not answer: {e.Message}",
    }, e);
}
