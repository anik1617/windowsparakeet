using System.ComponentModel;
using System.Runtime.InteropServices;
using WindowParakeet.Core.Dictation;
using static WindowParakeet.Platform.NativeMethods;

namespace WindowParakeet.Platform;

/// <summary>
/// Feeds every key press on the PC to a <see cref="HotkeyEngine"/>. It runs on its own thread, because Windows
/// drops hooks that answer slowly. Handlers must only queue work.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    // Windows sends an imaginary Left Ctrl with this scan code whenever AltGr is pressed.
    private const int AltGrFakeCtrlScanCode = 0x21D;

    private readonly Lock _lock = new();
    private readonly HotkeyEngine _engine;
    private readonly HookProc _callback;
    private Thread? _thread;
    private uint _threadId;
    private nint _hook;

    public KeyboardHook(HotkeyEngine engine)
    {
        _engine = engine;
        _callback = OnKey; // held in a field so the garbage collector cannot free it while Windows uses it
    }

    public void Start()
    {
        using var ready = new ManualResetEventSlim();
        var error = 0;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            _hook = SetWindowsHookEx(WhKeyboardLl, _callback, GetModuleHandle(null), 0);
            if (_hook == 0) error = Marshal.GetLastWin32Error();
            ready.Set();
            if (_hook == 0) return;
            while (GetMessage(out _, 0, 0, 0) > 0) { }
            UnhookWindowsHookEx(_hook);
        })
        { IsBackground = true, Name = "Keyboard hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait();
        if (error != 0) throw new Win32Exception(error, "Could not listen for shortcuts");
    }

    /// <summary>Changes the engine safely while keys are arriving.</summary>
    public void WithEngine(Action<HotkeyEngine> change)
    {
        lock (_lock) change(_engine);
    }

    /// <summary>Starts again with no keys held. Call after the PC is unlocked or wakes up.</summary>
    public void Restart()
    {
        Stop();
        WithEngine(e => e.Reset());
        Start();
    }

    private nint OnKey(int code, nint wParam, nint lParam)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<KeyboardHookData>(lParam);
            if (data.ExtraInfo != OwnInput && data.ScanCode != AltGrFakeCtrlScanCode)
            {
                var isDown = wParam is not (WmKeyUp or WmSysKeyUp);
                bool swallow;
                lock (_lock) swallow = _engine.OnKey(data.Key, isDown, Environment.TickCount64);
                if (swallow) return 1;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private void Stop()
    {
        if (_thread is null) return;
        PostThreadMessage(_threadId, WmQuit, 0, 0);
        _thread.Join(1000);
        _thread = null;
    }

    public void Dispose() => Stop();
}
