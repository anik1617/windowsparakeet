using Microsoft.Win32;

namespace WindowParakeet.Platform;

/// <summary>Starts the app when the user signs in, through the same list Windows shows in Settings > Apps > Startup.</summary>
public static class StartupShortcut
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "WindowParakeet";

    public static bool IsEnabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Name) is string; }
    }

    public static void Set(bool enabled, string program)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled) key.SetValue(Name, $"\"{program}\" --background");
        else key.DeleteValue(Name, false);
    }
}
