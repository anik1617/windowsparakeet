using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WindowParakeet.App;

/// <summary>Makes the Windows title bar match the app, instead of taking the user's accent colour.</summary>
internal static class DarkFrame
{
    private const int DarkMode = 20, BorderColor = 34, CaptionColor = 35, TextColor = 36;

    public static void Apply(Window window) => window.SourceInitialized += (_, _) =>
    {
        var handle = new WindowInteropHelper(window).Handle;
        Set(handle, DarkMode, 1);
        // Windows 10 does not know the colours below and ignores them.
        var background = Reference(((SolidColorBrush)window.Background).Color);
        Set(handle, CaptionColor, background);
        Set(handle, BorderColor, Reference(Color.FromRgb(0x2C, 0x41, 0x3A)));
        Set(handle, TextColor, Reference(Color.FromRgb(0x9D, 0xB0, 0xA6)));
    };

    private static int Reference(Color c) => c.R | c.G << 8 | c.B << 16;
    private static void Set(nint window, int attribute, int value) => _ = DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
