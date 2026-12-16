using WindowParakeet.Core.Dictation;

namespace WindowParakeet.Tests.Dictation;

public class HotkeyTests
{
    private const int RightCtrl = 0xA3, LeftCtrl = 0xA2, LeftAlt = 0xA4, Space = 0x20, C = 'C', F13 = 0x7C;
    private readonly HotkeyEngine _engine = new();
    private readonly List<string> _events = [];

    public HotkeyTests()
    {
        _engine.HoldStarted += () => _events.Add("start");
        _engine.HoldEnded += () => _events.Add("end");
        _engine.HoldCancelled += () => _events.Add("cancel");
        _engine.HandsFreeToggled += () => _events.Add("toggle");
        _engine.EscapePressed += () => _events.Add("escape");
        _engine.ChordPressed += id => _events.Add(id);
        Use("RightCtrl");
    }

    private void Use(string hold) => _engine.Configure(KeyGesture.Parse(hold),
        new Dictionary<string, KeyGesture> { ["meeting"] = KeyGesture.Parse("Ctrl+Alt+Space")! });

    private bool Down(int key, long at) => _engine.OnKey(key, true, at);
    private bool Up(int key, long at) => _engine.OnKey(key, false, at);

    [Theory]
    [InlineData("RightCtrl")]
    [InlineData("F13")]
    [InlineData("Ctrl+Alt+Space")]
    [InlineData("Ctrl+Shift+/")]
    public void GesturesRoundTrip(string text) => Assert.Equal(text, KeyGesture.Parse(text)!.ToString());

    [Theory]
    [InlineData("RightCtrl", "Right Ctrl")]
    [InlineData("Ctrl+Alt+M", "Ctrl + Alt + M")]
    [InlineData("F13", "F13")]
    [InlineData("", "None")]
    public void ShortcutsAreShownReadably(string keys, string expected) => Assert.Equal(expected, KeyGesture.Display(keys));

    [Theory]
    [InlineData("")]
    [InlineData("Nope+A")]
    [InlineData("Ctrl+Banana")]
    public void BadGesturesAreRejected(string text) => Assert.Null(KeyGesture.Parse(text));

    [Fact]
    public void HoldingRecordsUntilRelease()
    {
        Assert.False(Down(RightCtrl, 0));
        Down(RightCtrl, 500); // auto-repeat
        Assert.False(Up(RightCtrl, 2000));
        Assert.Equal(["start", "end"], _events);
    }

    [Fact]
    public void DoubleTapGoesHandsFreeAndOneTapStops()
    {
        Down(RightCtrl, 0); Up(RightCtrl, 100);
        Down(RightCtrl, 250); Up(RightCtrl, 350);
        _engine.IsHandsFree = true;
        Down(RightCtrl, 5000); Up(RightCtrl, 5100);
        Assert.Equal(["start", "cancel", "toggle", "toggle"], _events);
    }

    [Fact]
    public void SlowTapsAreNotADoubleTap()
    {
        Down(RightCtrl, 0); Up(RightCtrl, 100);
        Down(RightCtrl, 900); Up(RightCtrl, 1000);
        Assert.Equal(["start", "cancel", "start", "cancel"], _events);
    }

    [Fact]
    public void OrdinaryCtrlShortcutsStillWork()
    {
        Down(RightCtrl, 0);
        Assert.False(Down(C, 200));
        Up(C, 250); Up(RightCtrl, 400);
        Assert.Equal(["start", "cancel"], _events);
    }

    [Fact]
    public void TypingLateInALongTakeDoesNotLoseIt()
    {
        Down(RightCtrl, 0); Down(C, 3000); Up(C, 3050); Up(RightCtrl, 4000);
        Assert.Equal(["start", "end"], _events);
    }

    [Fact]
    public void ChordsFireOnceAndAreHiddenFromOtherApps()
    {
        Down(LeftCtrl, 0); Down(LeftAlt, 10);
        Assert.True(Down(Space, 20));
        Assert.True(Down(Space, 60)); // auto-repeat
        Assert.True(Up(Space, 80));
        Assert.Equal(["meeting"], _events);
        Up(LeftAlt, 90);
        Assert.False(Down(Space, 100)); // Ctrl+Space is not our shortcut
    }

    [Fact]
    public void NonModifierHoldKeyIsHiddenFromOtherApps()
    {
        Use("F13");
        Assert.True(Down(F13, 0));
        Assert.True(Up(F13, 900));
        Assert.Equal(["start", "end"], _events);
    }

    [Fact]
    public void ResetClearsStuckKeysAfterTheLockScreen()
    {
        Down(RightCtrl, 0);
        _engine.Reset();
        Down(RightCtrl, 9000); Up(RightCtrl, 9900);
        Assert.Equal(["start", "cancel", "start", "end"], _events);
    }

    [Fact]
    public void SuspendedEngineIgnoresEverything()
    {
        _engine.IsSuspended = true;
        Down(RightCtrl, 0); Up(RightCtrl, 900);
        Assert.Empty(_events);
    }
}
