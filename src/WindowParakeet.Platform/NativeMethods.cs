using System.Runtime.InteropServices;

namespace WindowParakeet.Platform;

internal static partial class NativeMethods
{
    public const int WhKeyboardLl = 13;
    public const int WmKeyUp = 0x0101, WmSysKeyUp = 0x0105, WmQuit = 0x0012;
    public const uint InputKeyboard = 1, KeyEventUp = 2;
    public const uint ProcessQueryLimitedInformation = 0x1000, TokenQuery = 8;
    public const int TokenElevation = 20;

    /// <summary>Marks key presses this app sends, so its own hook ignores them.</summary>
    public const nint OwnInput = 0x57504B54;

    public delegate nint HookProc(int code, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardHookData { public int Key; public int ScanCode; public int Flags; public int Time; public nint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardInput { public ushort Key; public ushort Scan; public uint Flags; public uint Time; public nint ExtraInfo; }

    // Explicit layout on x64: the union starts at 8 and is as large as MOUSEINPUT (32 bytes).
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeyboardInput Keyboard; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message { public nint Window; public uint Id; public nint WParam; public nint LParam; public uint Time; public int X; public int Y; }

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowsHookExW")]
    public static extern nint SetWindowsHookEx(int hook, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] public static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    public static extern int GetMessage(out Message message, nint window, uint min, uint max);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    public static extern bool PostThreadMessage(uint thread, uint message, nint wParam, nint lParam);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
    public static extern nint GetModuleHandle(string? name);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);
}
