using System.ComponentModel;
using System.Windows;
using WindowParakeet.App.Web;
using WindowParakeet.Core.Meetings;

namespace WindowParakeet.App;

/// <summary>The panel that stays on top while a meeting is recorded.</summary>
public partial class MeetingWindow : Window
{
    private readonly AppServices _services;
    private readonly AppView _view;
    private bool _finished;

    internal LiveTranscript Live { get; }
    /// <summary>Title, notes and people as last typed. Kept here so that nothing is lost if the page stops.</summary>
    internal DraftArgs Draft { get; set; }

    internal MeetingWindow(AppServices services, Api api)
    {
        _services = services;
        Live = services.Meetings.Live!;
        Draft = new DraftArgs($"Meeting, {services.Meetings.StartedAt:d MMM HH:mm}", "", null);
        InitializeComponent();
        DarkFrame.Apply(this);
        Left = SystemParameters.WorkArea.Right - Width - 24;
        Top = SystemParameters.WorkArea.Top + 24;

        void OnLine(LiveLine line) => api.Broadcast("line", line);
        Live.LineChanged += OnLine;
        _view = new AppView(api, Host, "meeting");
        StateChanged += (_, _) => _view.Send("visible", WindowState != WindowState.Minimized);
        Closed += (_, _) => { Live.LineChanged -= OnLine; _view.Dispose(); };
    }

    public void StopAndSave()
    {
        if (_finished) return;
        _finished = true;
        _services.Transcription.Add(_services.Meetings.Stop(Draft.Title, Draft.Notes, Draft.People));
        App.Current.ShowNotice("Meeting saved. The transcript is on its way.");
        Close();
    }

    public void Discard()
    {
        if (_finished) return;
        _finished = true;
        _services.Meetings.Discard();
        Close();
    }

    /// <summary>Closing the window must never lose a meeting, so the page offers to stop and save.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            e.Cancel = true;
            if (_view.IsReady) _view.Send("confirmStop", null);
            else Dispatcher.BeginInvoke(StopAndSave);
        }
        base.OnClosing(e);
    }
}
