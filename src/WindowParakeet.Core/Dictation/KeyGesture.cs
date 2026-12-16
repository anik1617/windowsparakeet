using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Dictation;

[Flags]
public enum KeyModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

/// <summary>A shortcut such as "RightCtrl", "F13" or "Ctrl+Alt+Space". Keys are Windows virtual-key codes.</summary>
public sealed record KeyGesture(KeyModifiers Modifiers, int Key)
{
    public const int Escape = 0x1B;

    private static readonly Dictionary<string, int> Names = BuildNames();
    private static readonly Dictionary<int, string> Labels = Names.ToDictionary(p => p.Value, p => p.Key);

    /// <summary>True for a lone Ctrl, Alt, Shift or Win key.</summary>
    public bool IsBareModifier => Modifiers == KeyModifiers.None && ModifierOf(Key) != KeyModifiers.None;

    public static KeyModifiers ModifierOf(int key) => key switch
    {
        0xA2 or 0xA3 or 0x11 => KeyModifiers.Ctrl,
        0xA4 or 0xA5 or 0x12 => KeyModifiers.Alt,
        0xA0 or 0xA1 or 0x10 => KeyModifiers.Shift,
        0x5B or 0x5C => KeyModifiers.Win,
        _ => KeyModifiers.None,
    };

    public static KeyGesture? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!Enum.TryParse<KeyModifiers>(part, true, out var modifier) || modifier == KeyModifiers.None) return null;
            modifiers |= modifier;
        }
        return Names.TryGetValue(parts[^1], out var key) ? new KeyGesture(modifiers, key) : null;
    }

    public static string? KeyName(int key) => Labels.GetValueOrDefault(key);

    /// <summary>The shortcut as shown to people: "Right Ctrl" or "Ctrl + Alt + M".</summary>
    public static string Display(string? keys) => string.IsNullOrEmpty(keys) ? "None"
        : Regex.Replace(keys.Replace("+", " + "), "(?<=[a-z])(?=[A-Z])", " ");

    public override string ToString()
    {
        var parts = Enum.GetValues<KeyModifiers>().Where(m => m != KeyModifiers.None && Modifiers.HasFlag(m)).Select(m => m.ToString());
        return string.Join('+', parts.Append(KeyName(Key) ?? $"Key{Key}"));
    }

    private static Dictionary<string, int> BuildNames()
    {
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["LeftCtrl"] = 0xA2, ["RightCtrl"] = 0xA3, ["LeftAlt"] = 0xA4, ["RightAlt"] = 0xA5,
            ["LeftShift"] = 0xA0, ["RightShift"] = 0xA1, ["LeftWin"] = 0x5B, ["RightWin"] = 0x5C,
            ["Space"] = 0x20, ["Enter"] = 0x0D, ["Tab"] = 0x09, ["Escape"] = Escape, ["Backspace"] = 0x08,
            ["CapsLock"] = 0x14, ["Pause"] = 0x13, ["ScrollLock"] = 0x91, ["NumLock"] = 0x90, ["PrintScreen"] = 0x2C,
            ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22,
            ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Menu"] = 0x5D,
            [";"] = 0xBA, ["="] = 0xBB, [","] = 0xBC, ["-"] = 0xBD, ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0,
            ["["] = 0xDB, ["\\"] = 0xDC, ["]"] = 0xDD, ["'"] = 0xDE,
        };
        for (var i = 1; i <= 24; i++) names[$"F{i}"] = 0x6F + i;
        for (var c = 'A'; c <= 'Z'; c++) names[c.ToString()] = c;
        for (var c = '0'; c <= '9'; c++) names[c.ToString()] = c;
        for (var i = 0; i <= 9; i++) names[$"Num{i}"] = 0x60 + i;
        return names;
    }
}
