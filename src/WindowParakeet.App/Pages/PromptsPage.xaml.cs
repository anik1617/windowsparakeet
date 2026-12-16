using System.Windows;
using System.Windows.Controls;
using WindowParakeet.Core.Data;

namespace WindowParakeet.App.Pages;

public partial class PromptsPage : UserControl
{
    private readonly AppServices _services;
    private PromptCategory Category => Kind.SelectedIndex == 0 ? PromptCategory.Transform : PromptCategory.Result;

    public PromptsPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Reload(null);
    }

    private void Reload(Guid? select)
    {
        var prompts = _services.Library.Prompts(Category);
        List.ItemsSource = prompts;
        List.SelectedItem = prompts.FirstOrDefault(p => p.Id == select) ?? prompts.FirstOrDefault();
        Editor.Visibility = prompts.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        var transforms = Category == PromptCategory.Transform;
        ShortcutRow.Visibility = transforms ? Visibility.Visible : Visibility.Collapsed;
        AutoRun.Visibility = transforms ? Visibility.Collapsed : Visibility.Visible;
        Explain.Text = transforms
            ? "Select text in any app and press the shortcut. The AI rewrites it in place."
            : "Run these on a transcript to get summaries, action items and more.";
        if (!_services.Ai.IsConfigured) Explain.Text += " You need to choose an AI provider in Settings first.";
    }

    private void OnKind(object sender, SelectionChangedEventArgs e) { if (IsInitialized && e.Source == Kind) Reload(null); }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is not Prompt p) return;
        PromptName.Text = p.Name;
        PromptText.Text = p.Content;
        Shortcut.Keys = p.Shortcut;
        AutoRun.IsChecked = p.AutoRun;
        Remove.Content = p.IsBuiltIn ? "Restore original" : "Delete";
        Status.Text = "";
    }

    private void OnNew(object sender, RoutedEventArgs e)
    {
        var prompt = new Prompt(Guid.NewGuid(), "New prompt", "", Category);
        _services.Library.SavePrompt(prompt);
        Reload(prompt.Id);
        PromptName.Focus();
        PromptName.SelectAll();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not Prompt p) return;
        if (PromptName.Text.Trim().Length == 0 || PromptText.Text.Trim().Length == 0) { Status.Text = "Add a name and instructions first."; return; }
        Save(p with { Name = PromptName.Text.Trim(), Content = PromptText.Text.Trim(), Shortcut = Shortcut.Keys, AutoRun = AutoRun.IsChecked == true });
    }

    private void Save(Prompt prompt)
    {
        _services.Library.SavePrompt(prompt);
        App.Current.ApplyShortcuts();
        Reload(prompt.Id);
        var clash = App.Current.ShortcutConflicts.FirstOrDefault(c => c.StartsWith(prompt.Name, StringComparison.Ordinal));
        Status.Text = clash is null ? "Saved." : "Saved, but another feature already uses that shortcut.";
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not Prompt p) return;
        if (p.IsBuiltIn)
        {
            if (Ui.Confirm($"Restore the original \"{p.Name}\"? Your changes to it are lost.", "restore it")) Save(BuiltInPrompts.All.First(b => b.Id == p.Id));
        }
        else if (Ui.Confirm($"Delete \"{p.Name}\"?", "delete"))
        {
            _services.Library.DeletePrompt(p.Id);
            App.Current.ApplyShortcuts();
            Reload(null);
        }
    }
}
