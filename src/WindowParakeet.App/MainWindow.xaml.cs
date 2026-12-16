using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WindowParakeet.App.Pages;
using WindowParakeet.Core.Data;

namespace WindowParakeet.App;

public partial class MainWindow : Window
{
    private sealed record Section(string Name, string Glyph, Func<UserControl> Create)
    {
        public override string ToString() => Name; // read aloud by screen readers
    }

    private readonly AppServices _services;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Nav.ItemsSource = new Section[]
        {
            new("Transcribe", "", () => new TranscribePage(services, OpenTranscript)),
            new("Library", "", () => new LibraryPage(services, null, OpenTranscript)),
            new("Meetings", "", () => new LibraryPage(services, TranscriptKind.Meeting, OpenTranscript)),
            new("Dictations", "", () => new DictationsPage(services)),
            new("AI prompts", "", () => new PromptsPage(services)),
            new("Vocabulary", "", () => new VocabularyPage(services)),
            new("Settings", "", () => new SettingsPage(services)),
        };
        Nav.SelectedIndex = 0;
    }

    public void ShowSection(string name) => Nav.SelectedItem = Nav.Items.Cast<Section>().First(s => s.Name == name);

    public void OpenTranscript(Guid id)
    {
        if (_services.Library.Transcript(id) is null) return;
        var from = (Section)Nav.SelectedItem;
        SetPage(new TranscriptPage(_services, id, () => SetPage(from.Create())));
    }

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is Section section) SetPage(section.Create());
    }

    private void SetPage(UserControl page)
    {
        Host.Content = page;
        AutomationProperties.SetName(Host, page.GetType().Name.Replace("Page", ""));
    }

    /// <summary>Closing only hides the window. The app stays in the tray so the shortcuts keep working.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        if (!_services.Settings.Current.OnboardingDone)
        {
            _services.Settings.Update(s => s with { OnboardingDone = true });
            App.Current.ShowNotice("WindowParakeet is still running in the tray, next to the clock.");
        }
        base.OnClosing(e);
    }
}
