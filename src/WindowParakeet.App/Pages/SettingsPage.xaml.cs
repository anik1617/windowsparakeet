using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WindowParakeet.Core;
using WindowParakeet.Core.Ai;
using WindowParakeet.Core.Speech;
using WindowParakeet.Core.Text;
using WindowParakeet.Platform;
using WindowParakeet.Platform.Audio;

namespace WindowParakeet.App.Pages;

public partial class SettingsPage : UserControl
{
    // Shared, so a download carries on when the user looks at another page.
    private static readonly Dictionary<string, (CancellationTokenSource Stop, double Fraction)> Downloads = [];

    private readonly AppServices _services;
    private AppSettings Current => _services.Settings.Current;

    public SettingsPage(AppServices services)
    {
        _services = services;
        InitializeComponent();

        Bind(HoldKey, Current.HoldToTalkKey, (s, v) => s with { HoldToTalkKey = v });
        Bind(HandsFreeKey, Current.HandsFreeKey, (s, v) => s with { HandsFreeKey = v });
        Bind(MeetingKey, Current.MeetingKey, (s, v) => s with { MeetingKey = v });
        Bind(Inline, Current.InsertionStyle == InsertionStyle.Inline, (s, v) => s with { InsertionStyle = v ? InsertionStyle.Inline : InsertionStyle.Sentence });
        Bind(Punctuation, Current.SpokenPunctuation, (s, v) => s with { SpokenPunctuation = v });
        Bind(RemoveUm, Current.RemoveUm, (s, v) => s with { RemoveUm = v });
        Bind(Sounds, Current.PlaySounds, (s, v) => s with { PlaySounds = v });
        Bind(History, Current.KeepDictationHistory, (s, v) => s with { KeepDictationHistory = v });
        Bind(RecordMic, Current.RecordMicrophone, (s, v) => s with { RecordMicrophone = v });
        Bind(RecordSystem, Current.RecordSystemAudio, (s, v) => s with { RecordSystemAudio = v });
        Bind(Speakers, Current.DetectSpeakers, (s, v) => s with { DetectSpeakers = v });
        Bind(FormatDictation, Current.AiFormatDictation, (s, v) => s with { AiFormatDictation = v });
        Bind(AutoPrompts, Current.AiAutoRunPrompts, (s, v) => s with { AiAutoRunPrompts = v });

        Cleanup.SelectedIndex = (int)Current.Cleanup;
        Cleanup.SelectionChanged += (_, _) => Update(s => s with { Cleanup = (CleanupMode)Cleanup.SelectedIndex });

        List<AudioDevice> microphones = [new("", "Windows default")];
        try { microphones.AddRange(AudioCapture.Microphones()); }
        catch (System.Runtime.InteropServices.COMException) { }
        Microphone.ItemsSource = microphones;
        Microphone.SelectedItem = microphones.FirstOrDefault(m => m.Id == (Current.MicrophoneId ?? "")) ?? microphones[0];
        Microphone.SelectionChanged += (_, _) => Update(s => s with { MicrophoneId = ((AudioDevice)Microphone.SelectedItem).Id is { Length: > 0 } id ? id : null });

        Startup.IsChecked = StartupShortcut.IsEnabled;
        About.Text = $"WindowParakeet {typeof(App).Assembly.GetName().Version?.ToString(3)}. Free software under the GPL-3.0, based on MacParakeet by Daniel Moon.";
        ShowModels();
        ShowConflicts();

        Provider.ItemsSource = new List<AiProviderInfo> { new("", "None", "", false) }.Concat(AiProviderInfo.All).ToList();
        Provider.SelectedItem = Provider.Items.Cast<AiProviderInfo>().First(p => p.Id == (Current.AiProvider ?? ""));
    }

    private void Update(Func<AppSettings, AppSettings> change) => _services.Settings.Update(change);

    private void Bind(CheckBox box, bool value, Func<AppSettings, bool, AppSettings> set)
    {
        box.IsChecked = value;
        box.Click += (_, _) => Update(s => set(s, box.IsChecked == true));
    }

    private void Bind(ShortcutBox box, string keys, Func<AppSettings, string, AppSettings> set)
    {
        box.Keys = keys;
        box.KeysChanged += value =>
        {
            Update(s => set(s, value ?? ""));
            App.Current.ApplyShortcuts();
            ShowConflicts();
        };
    }

    private void ShowConflicts()
    {
        var conflicts = App.Current.ShortcutConflicts;
        Conflicts.Text = conflicts.Count == 0 ? "" : $"Off, because another feature uses the same keys: {string.Join(", ", conflicts)}.";
        Conflicts.Visibility = conflicts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- Models

    private void ShowModels()
    {
        Models.Children.Clear();
        foreach (var model in ModelCatalog.All)
        {
            var installed = _services.Models.IsInstalled(model);
            var isSpeech = model.Id != ModelCatalog.Speakers;
            var inUse = isSpeech && Current.SpeechModel == model.Id;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);

            void Add(string text, Action click)
            {
                var button = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(button, $"{text} {model.Name}");
                button.Click += (_, _) => click();
                buttons.Children.Add(button);
            }

            if (Downloads.TryGetValue(model.Id, out var download))
            {
                buttons.Children.Add(new TextBlock { Text = download.Fraction >= 0.999 ? "Unpacking..." : $"{download.Fraction:P0}", VerticalAlignment = VerticalAlignment.Center });
                Add("Cancel", download.Stop.Cancel);
            }
            else if (!installed) Add($"Download ({model.Bytes / 1e6:F0} MB)", () => Download(model));
            else
            {
                if (inUse) buttons.Children.Add(new TextBlock { Text = "In use", VerticalAlignment = VerticalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("Coral") });
                else
                {
                    if (isSpeech) Add("Use", () => Use(model));
                    Add("Remove", () => { if (Ui.Confirm($"Remove {model.Name}? You can download it again.", "remove it")) { _services.Models.Remove(model); ShowModels(); } });
                }
            }
            row.Children.Add(new StackPanel
            {
                Children = { new TextBlock { Text = model.Name, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = model.Description, Style = (Style)FindResource("Muted") } },
            });
            Models.Children.Add(row);
        }
        if (Downloads.Count > 0) Dispatcher.InvokeAsync(async () => { await Task.Delay(300); if (IsLoaded) ShowModels(); });
    }

    private async void Use(SpeechModel model)
    {
        Update(s => s with { SpeechModel = model.Id });
        ShowModels();
        await _services.Speech.ReloadAsync();
        await App.Current.WarmUpAsync();
    }

    private async void Download(SpeechModel model)
    {
        var stop = new CancellationTokenSource();
        Downloads[model.Id] = (stop, 0);
        ShowModels();
        try { await Task.Run(() => _services.Models.InstallAsync(model, f => Dispatcher.BeginInvoke(() => { if (Downloads.ContainsKey(model.Id)) Downloads[model.Id] = (stop, f); }), stop.Token)); }
        catch (OperationCanceledException) { }
        catch (Exception e) { App.Current.ShowNotice($"{model.Name} could not be downloaded: {e.Message}"); }
        finally { Downloads.Remove(model.Id); }
        ShowModels();
    }

    // ---- AI

    private AiProviderInfo Selected => (AiProviderInfo)Provider.SelectedItem;

    private void OnProvider(object sender, SelectionChangedEventArgs e)
    {
        var p = Selected;
        // A model name or address from one provider means nothing to another.
        if (p.Id != (Current.AiProvider ?? "")) Update(s => s with { AiProvider = p.Id.Length > 0 ? p.Id : null, AiModel = p.DefaultModel, AiBaseUrl = "" });

        static Visibility Show(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        KeyRow.Visibility = Show(p.NeedsKey || p.Id == AiProviderInfo.Custom);
        UrlRow.Visibility = Show(p.Id == AiProviderInfo.Custom || p.IsLocal);
        ModelRow.Visibility = Show(p.Id.Length > 0 && p.Id != AiProviderInfo.Command);
        CommandRow.Visibility = Show(p.Id == AiProviderInfo.Command);
        FormatDictation.Visibility = AutoPrompts.Visibility = Test.Visibility = Show(p.Id.Length > 0);
        AutoPrompts.IsEnabled = p.Id != AiProviderInfo.Command;

        ApiKey.Clear();
        ShowKeyLabel();
        BaseUrl.Text = Current.AiBaseUrl.Length > 0 ? Current.AiBaseUrl : p.BaseUrl;
        AiModel.ItemsSource = null;
        AiModel.Text = Current.AiModel;
        Command.Text = Current.AiCommand;
        TestResult.Text = "";
    }

    private void ShowKeyLabel() =>
        KeyLabel.Text = _services.Secrets.Get(AiService.SecretName(Selected.Id)) is null ? "API key" : "API key (saved, type to replace)";

    private void OnApiKey(object sender, RoutedEventArgs e)
    {
        if (ApiKey.Password.Length == 0) return;
        _services.Secrets.Set(AiService.SecretName(Selected.Id), ApiKey.Password);
        ApiKey.Clear();
        ShowKeyLabel();
    }

    private void OnAiText(object sender, RoutedEventArgs e) => SaveAiText();

    private void SaveAiText() => Update(s => s with
    {
        AiModel = AiModel.Text.Trim(), AiCommand = Command.Text.Trim(), AiBaseUrl = BaseUrl.Text.Trim() == Selected.BaseUrl ? "" : BaseUrl.Text.Trim(),
    });

    private async void OnModelsOpened(object? sender, EventArgs e)
    {
        if (AiModel.ItemsSource is not null) return;
        OnApiKey(this, new RoutedEventArgs());
        SaveAiText();
        var text = AiModel.Text;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            AiModel.ItemsSource = await _services.Ai.CreateProvider().ListModelsAsync(timeout.Token);
            AiModel.Text = text;
        }
        catch (OperationCanceledException) { TestResult.Text = "The provider did not answer in time."; }
        catch (Exception error) { TestResult.Text = error.Message; }
    }

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        OnApiKey(this, e);
        SaveAiText();
        Test.IsEnabled = false;
        TestResult.Text = "Testing...";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await _services.Ai.TestAsync(timeout.Token);
            TestResult.Text = "It works.";
        }
        catch (OperationCanceledException) { TestResult.Text = "The provider did not answer in time."; }
        catch (Exception error) { TestResult.Text = error.Message; }
        finally { Test.IsEnabled = true; }
    }

    // ---- App

    private void OnStartup(object sender, RoutedEventArgs e)
    {
        try { StartupShortcut.Set(Startup.IsChecked == true, Environment.ProcessPath!); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
        {
            App.Current.ShowNotice("Windows did not allow that change.");
            Startup.IsChecked = StartupShortcut.IsEnabled;
        }
    }

    private void OnOpenData(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"\"{AppPaths.Home}\"");
    private void OnQuit(object sender, RoutedEventArgs e) => App.Current.Quit();
}
