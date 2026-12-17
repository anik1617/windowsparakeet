using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using WindowParakeet.App.Web;

namespace WindowParakeet.App;

public partial class MainWindow : Window
{
    private readonly AppView _view;
    private bool _closing;

    internal MainWindow(Api api)
    {
        InitializeComponent();
        DarkFrame.Apply(this);
        _view = new AppView(api, Host, "main");
        // Closing only hides the window, because the shortcuts must keep working. Once nothing needs it any more,
        // it really closes, which frees the memory its browser used.
        var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        idle.Tick += (_, _) => { if (api.IsBusy) return; idle.Stop(); _closing = true; Close(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) idle.Stop(); else idle.Start(); };
        IsVisibleChanged += (_, _) => TellVisible();
        StateChanged += (_, _) => TellVisible();
        Closed += (_, _) => { idle.Stop(); _view.Dispose(); };
    }

    /// <summary>Animations pause while nobody can see them.</summary>
    private void TellVisible() => _view.Send("visible", IsVisible && WindowState != WindowState.Minimized);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closing)
        {
            e.Cancel = true;
            Hide();
            App.Current.NoteStillRunning();
        }
        base.OnClosing(e);
    }
}
