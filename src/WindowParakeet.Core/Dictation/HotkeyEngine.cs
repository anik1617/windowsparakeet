namespace WindowParakeet.Core.Dictation;

/// <summary>
/// Turns raw key presses into dictation gestures. Hold to talk, double-tap for hands-free, tap to stop.
/// It makes no Windows calls, so every gesture can be tested.
/// </summary>
public sealed class HotkeyEngine
{
    /// <summary>Shorter presses are taps, not dictation.</summary>
    public const int TapMs = 250;
    public const int DoubleTapMs = 400;
    /// <summary>Another key this soon after a held Ctrl means a shortcut like Ctrl+C, not speech.</summary>
    public const int InterruptMs = 1000;

    private readonly HashSet<int> _down = [];
    private readonly HashSet<int> _swallowed = [];
    private KeyGesture? _hold;
    private Dictionary<string, KeyGesture> _chords = [];
    private bool _holding;
    private long _holdStart;
    private long _lastTap = long.MinValue / 2;

    public event Action? HoldStarted;
    public event Action? HoldEnded;
    public event Action? HoldCancelled;
    public event Action? HandsFreeToggled;
    public event Action? EscapePressed;
    public event Action<string>? ChordPressed;

    /// <summary>Set while a hands-free take is running, so the next tap stops it.</summary>
    public bool IsHandsFree { get; set; }

    /// <summary>While true, keys pass through untouched. Used when the user is choosing a new shortcut.</summary>
    public bool IsSuspended { get; set; }

    public void Configure(KeyGesture? hold, IReadOnlyDictionary<string, KeyGesture> chords)
    {
        Reset();
        _hold = hold;
        _chords = new Dictionary<string, KeyGesture>(chords);
    }

    /// <summary>Forgets held keys. Needed after the lock screen, where key releases are never reported.</summary>
    public void Reset()
    {
        _down.Clear();
        _swallowed.Clear();
        if (_holding) { _holding = false; HoldCancelled?.Invoke(); }
    }

    /// <summary>Handles one key event. Returns true if the key must not reach other apps.</summary>
    public bool OnKey(int key, bool isDown, long nowMs)
    {
        if (IsSuspended) return false;
        return isDown ? OnDown(key, nowMs) : OnUp(key, nowMs);
    }

    private bool OnDown(int key, long now)
    {
        if (!_down.Add(key)) return _swallowed.Contains(key); // auto-repeat

        if (_holding && key != _hold!.Key && _hold.IsBareModifier && now - _holdStart < InterruptMs)
        {
            _holding = false;
            HoldCancelled?.Invoke();
        }

        if (key == KeyGesture.Escape) EscapePressed?.Invoke();

        var modifiers = HeldModifiers(except: key);
        foreach (var (id, chord) in _chords)
        {
            if (chord.Key != key || chord.Modifiers != modifiers) continue;
            _swallowed.Add(key);
            ChordPressed?.Invoke(id);
            return true;
        }

        if (_hold is null || key != _hold.Key || modifiers != _hold.Modifiers) return false;
        if (!_hold.IsBareModifier) _swallowed.Add(key);

        if (IsHandsFree || now - _lastTap < DoubleTapMs)
        {
            _lastTap = long.MinValue / 2;
            HandsFreeToggled?.Invoke();
        }
        else
        {
            _holding = true;
            _holdStart = now;
            HoldStarted?.Invoke();
        }
        return _swallowed.Contains(key);
    }

    private bool OnUp(int key, long now)
    {
        _down.Remove(key);
        if (_holding && key == _hold!.Key)
        {
            _holding = false;
            if (now - _holdStart < TapMs)
            {
                _lastTap = now;
                HoldCancelled?.Invoke();
            }
            else HoldEnded?.Invoke();
        }
        return _swallowed.Remove(key);
    }

    private KeyModifiers HeldModifiers(int except)
    {
        var held = KeyModifiers.None;
        foreach (var key in _down) if (key != except) held |= KeyGesture.ModifierOf(key);
        return held;
    }
}
