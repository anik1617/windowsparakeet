using WindowParakeet.Core.Data;

namespace WindowParakeet.App.Web;

/// <summary>The panel shown while a meeting is recorded.</summary>
internal sealed partial class Api
{
    private MeetingWindow Meeting => _app.Meeting ?? throw new InvalidOperationException("The meeting has ended.");

    private void AddMeeting()
    {
        On("meeting.toggle", () => { _app.ToggleMeeting(); return null; });
        On("meeting", () =>
        {
            var (window, recorder, s) = (Meeting, _services.Meetings, _services.Settings.Current);
            return new
            {
                window.Draft.Title, window.Draft.Notes, window.Draft.People, Paused = recorder.IsPaused, Elapsed = recorder.Elapsed.TotalSeconds,
                HasMicrophone = s.RecordMicrophone, HasSystem = s.RecordSystemAudio, window.Live.Lines,
                Quick = BuiltInPrompts.Quick.Take(6).Select(q => new { q.Label, q.Prompt }),
            };
        });
        Do<DraftArgs>("meeting.draft", a => Meeting.Draft = a);
        On("meeting.pause", () => { _services.Meetings.TogglePause(); Broadcast("state"); return null; });
        On("meeting.stop", () => { _app.Dispatcher.BeginInvoke(Meeting.StopAndSave); return null; });
        On("meeting.discard", () => { _app.Dispatcher.BeginInvoke(Meeting.Discard); return null; });
        AskAsync<AskLiveArgs>("meeting.ask", (a, view) =>
        {
            if (Meeting.Live.Lines.Count == 0) throw new InvalidOperationException("Nothing has been transcribed yet. Try again in a few seconds.");
            return StreamAsync(view, a.Stream, (onText, ct) => _services.Ai.AskLiveAsync(Meeting.Live.Text, Meeting.Draft.Notes, a.Question, onText, ct));
        });
    }
}
