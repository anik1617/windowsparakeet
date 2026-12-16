using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WindowParakeet.Core.Dictation;
using WindowParakeet.Core.Text;
using static WindowParakeet.Platform.NativeMethods;

namespace WindowParakeet.Platform;

/// <summary>Pastes into whichever app has focus, then puts the user's clipboard back.</summary>
public sealed class TextInserter : ITextInserter, IDisposable
{
    private const ushort VkControl = 0x11, VkReturn = 0x0D, VkC = 0x43, VkV = 0x56;
    private static readonly int[] ModifierKeys = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    // The clipboard needs a single-threaded apartment with a message loop.
    private readonly Dispatcher _dispatcher;

    public TextInserter()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.Result;
    }

    public nint ForegroundWindow => GetForegroundWindow();

    public string? ForegroundApp()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    public Task InsertAsync(string text, KeyAction? action) => OnClipboardThread(async () =>
    {
        if (text.Length > 0)
        {
            if (ForegroundIsProtected())
            {
                SetText(text, temporary: false);
                throw new InvalidOperationException(
                    "this app runs as administrator, so Windows blocks typing into it. The text is on your clipboard: press Ctrl+V.");
            }

            var saved = Save();
            SetText(text, temporary: true);
            var ours = GetClipboardSequenceNumber();
            await ModifiersReleased();
            Press(VkV, VkControl);
            await Task.Delay(400); // slow apps read the clipboard some time after the key press
            if (action is KeyAction.Return) Press(VkReturn);
            // If the number moved, the user or another app copied something new. Leave that alone.
            if (GetClipboardSequenceNumber() == ours) Restore(saved);
        }
        else if (action is KeyAction.Return) Press(VkReturn);
        return true;
    });

    /// <summary>Copies the selected text without disturbing the clipboard. Null when nothing is selected.</summary>
    public Task<string?> CopySelectionAsync() => OnClipboardThread(async () =>
    {
        if (ForegroundIsProtected()) return null;
        var saved = Save();
        var before = GetClipboardSequenceNumber();
        await ModifiersReleased();
        Press(VkC, VkControl);

        for (var i = 0; i < 30 && GetClipboardSequenceNumber() == before; i++) await Task.Delay(20);
        if (GetClipboardSequenceNumber() == before) return null;
        await Task.Delay(30);
        var text = Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);
        Restore(saved);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    });

    public Task CopyAsync(string text) => OnClipboardThread(() =>
    {
        SetText(text, temporary: false);
        return Task.FromResult(true);
    });

    private Task<T> OnClipboardThread<T>(Func<Task<T>> work) => _dispatcher.InvokeAsync(work).Task.Unwrap();

    private static void SetText(string text, bool temporary)
    {
        var data = new DataObject();
        data.SetText(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        if (temporary)
        {
            // Keeps dictated text out of Win+V history, cloud sync and clipboard managers.
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        }
        Retry(() => { Clipboard.SetDataObject(data, true); return true; });
    }

    private static DataObject? Save()
    {
        var current = Retry(Clipboard.GetDataObject);
        if (current is null) return null;
        var copy = new DataObject();
        var any = false;
        foreach (var format in current.GetFormats(false))
        {
            // Some apps advertise formats they cannot deliver. Losing one must not lose the rest.
            try
            {
                if (current.GetData(format, false) is not { } value) continue;
                copy.SetData(format, value);
                any = true;
            }
            catch (Exception e) when (e is COMException or OutOfMemoryException or NotSupportedException or IOException) { }
        }
        return any ? copy : null;
    }

    private static void Restore(DataObject? saved)
    {
        try
        {
            Retry(() =>
            {
                if (saved is null) Clipboard.Clear();
                else Clipboard.SetDataObject(saved, true);
                return true;
            });
        }
        catch (COMException) { /* Another app holds the clipboard. The text was already pasted. */ }
    }

    /// <summary>Only one app can hold the clipboard at a time, so brief failures are normal.</summary>
    private static T Retry<T>(Func<T> work)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return work(); }
            catch (COMException) when (attempt < 8) { Thread.Sleep(25); }
        }
    }

    /// <summary>A still-held Alt would turn Ctrl+V into a different shortcut.</summary>
    private static async Task ModifiersReleased()
    {
        for (var i = 0; i < 75 && ModifierKeys.Any(k => GetAsyncKeyState(k) < 0); i++) await Task.Delay(20);
    }

    private static void Press(ushort key, ushort? modifier = null)
    {
        static Input Key(ushort key, bool up) => new()
        {
            Type = InputKeyboard,
            Keyboard = new KeyboardInput { Key = key, Flags = up ? KeyEventUp : 0, ExtraInfo = OwnInput },
        };
        var inputs = new List<Input> { Key(key, false), Key(key, true) };
        if (modifier is { } m) { inputs.Insert(0, Key(m, false)); inputs.Add(Key(m, true)); }
        if (SendInput((uint)inputs.Count, [.. inputs], Marshal.SizeOf<Input>()) != inputs.Count)
            throw new InvalidOperationException("Windows blocked the paste. The text is in your dictation history.");
    }

    /// <summary>Windows silently drops key presses sent from a normal app to one running as administrator.</summary>
    private static bool ForegroundIsProtected()
    {
        if (Environment.IsPrivilegedProcess) return false;
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        var process = OpenProcess(ProcessQueryLimitedInformation, false, id);
        if (process == 0) return false;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token)) return Marshal.GetLastWin32Error() == 5; // access denied
            try { return GetTokenInformation(token, TokenElevation, out var elevated, 4, out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    public void Dispose() => _dispatcher.InvokeShutdown();
}
