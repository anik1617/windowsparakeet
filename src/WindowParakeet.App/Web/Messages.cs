using System.Text.Json;
using WindowParakeet.Core.Data;
using WindowParakeet.Core.Text;

namespace WindowParakeet.App.Web;

/// <summary>What the interface sends with each request. Names match the TypeScript side in host.ts.</summary>
internal sealed record IdArgs(Guid Id);
internal sealed record KeyArgs(string Id);
internal sealed record TextArgs(string? Text);
internal sealed record IdTextArgs(Guid Id, string Text);
internal sealed record FlagArgs(bool On);
internal sealed record SearchArgs(string? Search, string? Show);
internal sealed record PeopleArgs(int? People);
internal sealed record LinkArgs(string Url, int? People);
internal sealed record SpeakerCountArgs(Guid Id, int? People);
internal sealed record SpeakerArgs(Guid Id, string Speaker, string Name);
internal sealed record ReplaceArgs(Guid Id, string Find, string Replace);
internal sealed record ExportArgs(Guid Id, string Format);
internal sealed record RunArgs(Guid Id, Guid Prompt, string Stream);
internal sealed record AskArgs(Guid Id, string Question, string Stream);
internal sealed record AskLiveArgs(string Question, string Stream);
internal sealed record StreamArgs(string Stream);
internal sealed record CategoryArgs(PromptCategory Category);
internal sealed record PromptArgs(Guid? Id, string Name, string Content, PromptCategory Category, bool AutoRun, string? Shortcut);
internal sealed record WordArgs(Guid? Id, string Word, string? Replacement, bool IsEnabled);
internal sealed record SnippetArgs(Guid? Id, string Trigger, string Expansion, bool IsEnabled, KeyAction? Action);
internal sealed record SettingArgs(string Name, JsonElement Value);
internal sealed record ShortcutArgs(int Key, bool Ctrl, bool Alt, bool Shift, bool Win, bool Single);
internal sealed record DraftArgs(string Title, string Notes, int? People);
