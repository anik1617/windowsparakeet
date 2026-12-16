using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WindowParakeet.Core.Dictation;
using KeyGesture = WindowParakeet.Core.Dictation.KeyGesture;

namespace WindowParakeet.App.Pages;

/// <summary>A button that shows a shortcut and, once clicked, records the next one pressed.</summary>
public sealed class ShortcutBox : Button
{
    private string? _keys;
    private bool _recording;

    /// <summary>Hold-to-talk needs one key that can be held, such as Right Ctrl or F13.</summary>
    public bool SingleKey { get; set; }
    public event Action<string?>? KeysChanged;

    public string? Keys
    {
        get => _keys;
        set { _keys = string.IsNullOrEmpty(value) ? null : value; Render(); }
    }

    public ShortcutBox()
    {
        MinWidth = 170;
        SetResourceReference(StyleProperty, typeof(Button));
        Render();
    }

    protected override void OnClick()
    {
        base.OnClick();
        SetRecording(!_recording);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        SetRecording(false);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!_recording) { base.OnPreviewKeyDown(e); return; }
        e.Handled = true;
        var key = Code(e);
        if (key == KeyGesture.Escape) SetRecording(false);
        else if (e.Key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None) Accept(null);
        // A lone modifier is only accepted on release, because it may be the start of a combination.
        else if (KeyGesture.ModifierOf(key) == KeyModifiers.None) TryAccept(new KeyGesture(SingleKey ? KeyModifiers.None : Held(), key));
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (!_recording) { base.OnPreviewKeyUp(e); return; }
        e.Handled = true;
        var key = Code(e);
        if (SingleKey && KeyGesture.ModifierOf(key) != KeyModifiers.None) TryAccept(new KeyGesture(KeyModifiers.None, key));
    }

    private static int Code(KeyEventArgs e) => KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);

    private static KeyModifiers Held()
    {
        var held = KeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) held |= KeyModifiers.Ctrl;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) held |= KeyModifiers.Alt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) held |= KeyModifiers.Shift;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) held |= KeyModifiers.Win;
        return held;
    }

    private void TryAccept(KeyGesture gesture)
    {
        var name = KeyGesture.KeyName(gesture.Key);
        var typesText = gesture.Key is >= 0x30 and <= 0x5A or 0x20 or 0x0D or 0x09 or >= 0xBA and <= 0xDE;
        if (name is null) App.Current.ShowNotice("That key cannot be used.");
        // Taking over a letter key would make it impossible to type.
        else if (typesText && (SingleKey || gesture.Modifiers is KeyModifiers.None or KeyModifiers.Shift))
            App.Current.ShowNotice(SingleKey ? "Choose a key you do not type with, such as Right Ctrl or F9." : "Add Ctrl, Alt or Win to that key.");
        else Accept(gesture.ToString());
    }

    private void Accept(string? keys)
    {
        SetRecording(false);
        Keys = keys;
        KeysChanged?.Invoke(keys);
    }

    private void SetRecording(bool recording)
    {
        if (_recording == recording) return;
        _recording = recording;
        App.Current.Services.Hook.WithEngine(e => { e.Reset(); e.IsSuspended = recording; });
        Render();
    }

    private void Render()
    {
        Content = _recording ? "Press the keys..." : KeyGesture.Display(_keys);
        AutomationProperties.SetHelpText(this, "Press to change. Then press the new keys, or Delete for none.");
        ToolTip = "Click, then press the new keys. Delete removes the shortcut, Esc cancels.";
    }
}
