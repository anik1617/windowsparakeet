using System.Text.Json;

namespace WindowParakeet.Core.Data;

public sealed record QuickPrompt(string Label, string Prompt, string Group);

/// <summary>Prompts shipped with the app, taken from MacParakeet.</summary>
public static class BuiltInPrompts
{
    private sealed record Entry(Guid Id, string Name, string Content, bool AutoRun, string? Shortcut);
    private sealed record Catalog(Entry[] Results, Entry[] Transforms, QuickPrompt[] Quick);

    private static readonly Lazy<Catalog> Loaded = new(() =>
    {
        using var stream = typeof(BuiltInPrompts).Assembly.GetManifestResourceStream("prompts.json")!;
        return JsonSerializer.Deserialize<Catalog>(stream, JsonSerializerOptions.Web)!;
    });

    public static IReadOnlyList<QuickPrompt> Quick => Loaded.Value.Quick;

    public static IEnumerable<Prompt> All =>
        Loaded.Value.Results.Select((e, i) => ToPrompt(e, PromptCategory.Result, i))
            .Concat(Loaded.Value.Transforms.Select((e, i) => ToPrompt(e, PromptCategory.Transform, 100 + i)));

    private static Prompt ToPrompt(Entry e, PromptCategory category, int order) =>
        new(e.Id, e.Name, e.Content, category, true, e.AutoRun, e.Shortcut, order);
}
