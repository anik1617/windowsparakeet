using System.Diagnostics;
using System.Text.Json;
using WindowParakeet.Core;
using WindowParakeet.Core.Ai;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;
using WindowParakeet.Platform;
using WindowParakeet.Platform.Audio;

namespace WindowParakeet.App.Web;

/// <summary>Preferences, speech models, shortcuts and the AI provider.</summary>
internal sealed partial class Api
{
    private void AddSettings()
    {
        On("settings", Preferences);
        Do<SettingArgs>("setting", a => _services.Settings.Update(s => With(s, a.Name, a.Value)));
        On("microphones", () =>
        {
            List<AudioDevice> devices = [new("", "Windows default")];
            try { devices.AddRange(AudioCapture.Microphones()); }
            catch (System.Runtime.InteropServices.COMException) { }
            return devices;
        });

        On("models", () => ModelCatalog.All.Select(DescribeModel).ToList());
        Do<KeyArgs>("model.download", a => Download(ModelCatalog.All.First(m => m.Id == a.Id)));
        Do<KeyArgs>("model.cancel", a => { if (_downloads.TryGetValue(a.Id, out var download)) download.Stop.Cancel(); });
        Do<KeyArgs>("model.remove", a => { _services.Models.Remove(ModelCatalog.All.First(m => m.Id == a.Id)); Broadcast("state"); });
        AskAsync<KeyArgs>("model.use", async (a, _) =>
        {
            _services.Settings.Update(s => s with { SpeechModel = ModelCatalog.All.First(m => m.Id == a.Id).Id });
            await _services.Speech.ReloadAsync();
            await _app.WarmUpAsync();
            return null;
        });

        // While a new shortcut is being chosen, the old ones must not fire.
        Do<FlagArgs>("shortcut.record", a => _services.Hook.WithEngine(e => { e.Reset(); e.IsSuspended = a.On; }));
        Ask<ShortcutArgs>("shortcut.check", CheckShortcut);

        Do<TextArgs>("ai.key", a =>
        {
            _services.Secrets.Set(AiService.SecretName(_services.Settings.Current.AiProvider ?? ""), string.IsNullOrEmpty(a.Text) ? null : a.Text);
            Broadcast("state");
        });
        AskAsync<object>("ai.models", (_, view) => LimitAsync(view, 15, async ct => await _services.Ai.CreateProvider().ListModelsAsync(ct)));
        AskAsync<object>("ai.test", (_, view) => LimitAsync(view, 60, async ct => { await _services.Ai.TestAsync(ct); return null; }));

        Do<FlagArgs>("startup", a =>
        {
            try { StartupShortcut.Set(a.On, Environment.ProcessPath!); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { throw new InvalidOperationException("Windows did not allow that change.", e); }
        });
        On("openData", () => { Process.Start("explorer.exe", $"\"{AppPaths.Home}\""); return null; });
        On("quit", () => { _app.Dispatcher.BeginInvoke(_app.Quit); return null; });
    }

    private object Preferences()
    {
        var s = _services.Settings.Current;
        return new
        {
            s.HoldToTalkKey, s.HandsFreeKey, s.MeetingKey, s.Cleanup, s.InsertionStyle, s.SpokenPunctuation, s.RemoveUm, s.KeepDictationHistory, s.PlaySounds,
            MicrophoneId = s.MicrophoneId ?? "", s.RecordMicrophone, s.RecordSystemAudio, s.DetectSpeakers,
            AiProvider = s.AiProvider ?? "", s.AiModel, s.AiBaseUrl, s.AiCommand, s.AiFormatDictation, s.AiAutoRunPrompts,
            Labels = new { Hold = KeyGesture.Display(s.HoldToTalkKey), HandsFree = KeyGesture.Display(s.HandsFreeKey), Meeting = KeyGesture.Display(s.MeetingKey) },
            Conflicts = _app.ShortcutConflicts,
            // Only whether a key is saved. The key itself is never sent to the page.
            HasKey = _services.Secrets.Get(AiService.SecretName(s.AiProvider ?? "")) is not null,
            Providers = AiProviderInfo.All.Select(p => new
            {
                p.Id, p.Name, p.BaseUrl, ShowsKey = p.NeedsKey || p.Id == AiProviderInfo.Custom,
                ShowsUrl = p.IsLocal || p.Id == AiProviderInfo.Custom, IsCommand = p.Id == AiProviderInfo.Command,
            }),
            StartsWithWindows = StartupShortcut.IsEnabled,
            Version = typeof(App).Assembly.GetName().Version?.ToString(3),
        };
    }

    private static AppSettings With(AppSettings s, string name, JsonElement value)
    {
        bool Flag() => value.GetBoolean();
        string Text() => (value.GetString() ?? "").Trim();
        return name switch
        {
            "holdToTalkKey" => s with { HoldToTalkKey = Text() },
            "handsFreeKey" => s with { HandsFreeKey = Text() },
            "meetingKey" => s with { MeetingKey = Text() },
            "cleanup" => s with { Cleanup = value.Deserialize<CleanupMode>(Json) },
            "insertionStyle" => s with { InsertionStyle = value.Deserialize<InsertionStyle>(Json) },
            "spokenPunctuation" => s with { SpokenPunctuation = Flag() },
            "removeUm" => s with { RemoveUm = Flag() },
            "playSounds" => s with { PlaySounds = Flag() },
            "keepDictationHistory" => s with { KeepDictationHistory = Flag() },
            "microphoneId" => s with { MicrophoneId = Text() is { Length: > 0 } id ? id : null },
            "recordMicrophone" => s with { RecordMicrophone = Flag() },
            "recordSystemAudio" => s with { RecordSystemAudio = Flag() },
            "detectSpeakers" => s with { DetectSpeakers = Flag() },
            "aiFormatDictation" => s with { AiFormatDictation = Flag() },
            "aiAutoRunPrompts" => s with { AiAutoRunPrompts = Flag() },
            // A model name or address from one provider means nothing to another.
            "aiProvider" => s with { AiProvider = AiProviderInfo.Get(Text())?.Id, AiModel = AiProviderInfo.Get(Text())?.DefaultModel ?? "", AiBaseUrl = "" },
            "aiModel" => s with { AiModel = Text() },
            "aiBaseUrl" => s with { AiBaseUrl = Text() == AiProviderInfo.Get(s.AiProvider)?.BaseUrl ? "" : Text() },
            "aiCommand" => s with { AiCommand = Text() },
            _ => throw new InvalidOperationException($"Unknown setting \"{name}\"."),
        };
    }

    private static async Task<object?> LimitAsync(AppView view, int seconds, Func<CancellationToken, Task<object?>> work)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(view.Closed);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        try { return await work(limit.Token); }
        catch (OperationCanceledException) when (!view.Closed.IsCancellationRequested) { throw new TimeoutException("The provider did not answer in time."); }
    }

    private object DescribeModel(SpeechModel model) => new
    {
        model.Id, model.Name, model.Description, Megabytes = Math.Round(model.Bytes / 1e6), Installed = _services.Models.IsInstalled(model),
        IsSpeech = model.Id != ModelCatalog.Speakers, InUse = model.Id == ModelCatalog.Get(_services.Settings.Current.SpeechModel).Id,
        Progress = _downloads.TryGetValue(model.Id, out var download) ? download.Fraction : (double?)null,
    };

    private async void Download(SpeechModel model)
    {
        if (_downloads.ContainsKey(model.Id)) return;
        var stop = new CancellationTokenSource();
        _downloads[model.Id] = (stop, 0);
        Broadcast("state");
        var shown = 0;
        void Report(double fraction)
        {
            var step = (int)(fraction * 200);
            if (step == Interlocked.Exchange(ref shown, step)) return; // the download reports far more often than anyone can see
            OnUi(() => { if (_downloads.ContainsKey(model.Id)) { _downloads[model.Id] = (stop, fraction); Broadcast("state"); } });
        }
        try
        {
            await Task.Run(() => _services.Models.InstallAsync(model, Report, stop.Token));
            if (model.Id == ModelCatalog.Get(_services.Settings.Current.SpeechModel).Id) _ = _app.WarmUpAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _app.ShowNotice($"{model.Name} could not be downloaded: {e.Message}"); }
        finally { _downloads.Remove(model.Id); }
        Broadcast("state");
    }

    private static object CheckShortcut(ShortcutArgs a)
    {
        var modifiers = KeyModifiers.None;
        if (!a.Single)
            modifiers = (a.Ctrl ? KeyModifiers.Ctrl : 0) | (a.Alt ? KeyModifiers.Alt : 0) | (a.Shift ? KeyModifiers.Shift : 0) | (a.Win ? KeyModifiers.Win : 0);
        if (KeyGesture.KeyName(a.Key) is null) return new { Error = "That key cannot be used." };
        var typesText = a.Key is >= 0x30 and <= 0x5A or 0x20 or 0x0D or 0x09 or >= 0xBA and <= 0xDE;
        // Taking over a letter key would make it impossible to type.
        if (typesText && (a.Single || modifiers is KeyModifiers.None or KeyModifiers.Shift))
            return new { Error = a.Single ? "Choose a key you do not type with, such as Right Ctrl or F9." : "Add Ctrl, Alt or Win to that key." };
        var keys = new KeyGesture(modifiers, a.Key).ToString();
        return new { Keys = keys, Label = KeyGesture.Display(keys) };
    }
}
