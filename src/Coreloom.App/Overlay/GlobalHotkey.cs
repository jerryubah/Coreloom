using System.Runtime.InteropServices;
using Coreloom.Core.Diagnostics;
using Coreloom.Core.Settings;

namespace Coreloom.App.Overlay;

/// <summary>
/// A system-wide hotkey that works while a game has the keyboard, and never swallows the key: the game or app in front
/// still gets it. (RegisterHotKey would take the key away from every other program, which is no good for a single key
/// like End.)
/// <para>
/// Since 1.9.5 it listens with raw input (a message-only window registered with RIDEV_INPUTSINK on its own thread):
/// Windows sends Coreloom a copy of each key press after it has gone to the game, so nothing sits in the keyboard's
/// path. Up to 1.9.4 it used a low-level keyboard hook, which every key press in every program had to pass through
/// Coreloom's thread first (adding a moment to each one, and the kind of hook some anti-cheat software objects to). The
/// hook remains only as a fallback where raw input can't be registered.
/// </para>
/// </summary>
internal sealed unsafe partial class GlobalHotkey : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint WmQuit = 0x0012;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;
    private const uint WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const uint RimTypeKeyboard = 1;
    private const ushort RiKeyBreak = 0x0001;
    private const uint RidevInputSink = 0x00000100;
    private const uint RidevRemove = 0x00000001;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly Action _pressed;
    private readonly Action? _pressedWithShift;
    private readonly Action? _pressedToSwitch;
    private readonly HookProc _proc;
    private Thread? _thread;
    private uint _threadId;
    private volatile int _key;
    private volatile int _modifiers;
    private volatile bool _paused;
    private bool _down;
    private readonly HeldModifiers _held = new(); // only touched on the hotkey's own thread

    /// <summary>How key presses are heard: "raw input", "keyboard hook" or null while not listening (for tests and the log).</summary>
    public string? Method { get; private set; }

    /// <param name="pressed">Called on the hook thread when the hotkey goes down: keep it short (post to the UI).</param>
    /// <param name="pressedWithShift">Called when the hotkey goes down with Shift added (a hotkey that has no Shift of its own).</param>
    /// <param name="pressedToSwitch">Called when it goes down with Ctrl added, or Alt for a hotkey with Ctrl (<see cref="Hotkeys.SwitchModifier"/>).</param>
    public GlobalHotkey(Action pressed, Action? pressedWithShift = null, Action? pressedToSwitch = null)
    {
        _pressed = pressed;
        _pressedWithShift = pressedWithShift;
        _pressedToSwitch = pressedToSwitch;
        _proc = OnKey; // kept in a field: Windows calls it for as long as the hook is installed
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    /// <summary>Ignores the hotkey for a while (e.g. while a new one is being typed in Coreloom).</summary>
    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }

    /// <summary>Watches for this key and modifiers; key 0 removes the hook.</summary>
    public void Set(int key, HotkeyModifiers modifiers)
    {
        _modifiers = (int)modifiers;
        _key = key;
        if (key == 0)
        {
            Stop();
        }
        else if (_thread is null)
        {
            Start();
        }
    }

    public void Dispose() => Stop();

    private void Start()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Coreloom hotkey" };
        _thread.Start();
        ready.Wait(TimeSpan.FromSeconds(2));
    }

    private void Stop()
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }

        _thread = null;
        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }

        thread.Join(TimeSpan.FromSeconds(2));
        _threadId = 0;
    }

    private void Run(ManualResetEventSlim ready)
    {
        IntPtr hook = IntPtr.Zero;
        IntPtr sink = IntPtr.Zero;
        try
        {
            _threadId = GetCurrentThreadId();
            sink = ListenWithRawInput();
            if (sink != IntPtr.Zero)
            {
                Method = "raw input";
            }
            else
            {
                hook = SetWindowsHookEx(WhKeyboardLl, Marshal.GetFunctionPointerForDelegate(_proc), GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero)
                {
                    Log.Warn("Overlay", $"The overlay hotkey couldn't be installed (error {Marshal.GetLastPInvokeError()}).");
                    return;
                }

                Method = "keyboard hook";
            }

            Log.Info("Overlay", $"Overlay hotkey listening ({Method}).");
        }
        finally
        {
            ready.Set();
        }

        try
        {
            Message message;
            while (GetMessage(&message, IntPtr.Zero, 0, 0) > 0)
            {
                if (message.Id == WmInput)
                {
                    OnRawInput(message.LParam);
                }

                // Raw input must reach DefWindowProc (through the window's own procedure) so Windows can free it; the
                // hook needs nothing dispatched.
                DispatchMessage(&message);
            }
        }
        finally
        {
            if (sink != IntPtr.Zero)
            {
                var device = new RawInputDevice { UsagePage = 0x01, Usage = 0x06, Flags = RidevRemove, Target = IntPtr.Zero };
                RegisterRawInputDevices(&device, 1, (uint)sizeof(RawInputDevice));
                DestroyWindow(sink);
            }

            if (hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hook);
            }

            Method = null;
        }
    }

    /// <summary>
    /// A message-only window on this thread that receives the keyboard's raw input whichever program is in front, or zero
    /// when Windows won't register it.
    /// </summary>
    private static IntPtr ListenWithRawInput()
    {
        IntPtr window = CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (window == IntPtr.Zero)
        {
            Log.Warn("Overlay", $"The hotkey's message window couldn't be created (error {Marshal.GetLastPInvokeError()}); using a keyboard hook.");
            return IntPtr.Zero;
        }

        // Generic desktop page, keyboard usage; INPUTSINK: also while another program is in front.
        var device = new RawInputDevice { UsagePage = 0x01, Usage = 0x06, Flags = RidevInputSink, Target = window };
        if (!RegisterRawInputDevices(&device, 1, (uint)sizeof(RawInputDevice)))
        {
            Log.Warn("Overlay", $"Raw keyboard input couldn't be registered (error {Marshal.GetLastPInvokeError()}); using a keyboard hook.");
            DestroyWindow(window);
            return IntPtr.Zero;
        }

        return window;
    }

    private void OnRawInput(IntPtr handle)
    {
        try
        {
            RawKeyboardInput input;
            uint size = (uint)sizeof(RawKeyboardInput);
            uint read = GetRawInputData(handle, RidInput, &input, &size, (uint)sizeof(RawInputHeader));
            if (read == uint.MaxValue || read < (uint)sizeof(RawInputHeader) + 8 || input.Header.Type != RimTypeKeyboard)
            {
                return;
            }

            OnKeyEvent(input.Keyboard.VirtualKey, down: (input.Keyboard.Flags & RiKeyBreak) == 0);
        }
        catch
        {
            // Never let an exception out of the message loop.
        }
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0)
            {
                int message = (int)wParam;
                if (message is WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp)
                {
                    OnKeyEvent(((KeyboardInfo*)lParam)->VirtualKey, down: message is WmKeyDown or WmSysKeyDown);
                }
            }
        }
        catch
        {
            // Never let an exception unwind into Windows' keyboard handling.
        }

        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <summary>A key went down or up (from raw input or the hook): fires the hotkey once per press.</summary>
    private void OnKeyEvent(int virtualKey, bool down)
    {
        TimeSpan now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _held.OnKey(virtualKey, down, now);
        int key = _key;
        if (key == 0 || virtualKey != key)
        {
            return;
        }

        if (!down)
        {
            _down = false;
            return;
        }

        if (_down)
        {
            return; // auto-repeat while held doesn't count again
        }

        _down = true;
        var wanted = (HotkeyModifiers)_modifiers;
        var held = _held.Held(HeldNow(), now);
        if (!_paused && held == wanted)
        {
            _pressed();
        }
        else if (!_paused && _pressedWithShift is not null && !wanted.HasFlag(HotkeyModifiers.Shift)
            && held == (wanted | HotkeyModifiers.Shift))
        {
            _pressedWithShift();
        }
        else if (!_paused && _pressedToSwitch is not null && Hotkeys.SwitchModifier(wanted) is var extra and not HotkeyModifiers.None
            && held == (wanted | extra))
        {
            _pressedToSwitch();
        }
    }

    /// <summary>The modifier keys Windows says are down at this moment.</summary>
    private static HotkeyModifiers HeldNow() =>
        (IsDown(VkControl) ? HotkeyModifiers.Control : 0)
        | (IsDown(VkMenu) ? HotkeyModifiers.Alt : 0)
        | (IsDown(VkShift) ? HotkeyModifiers.Shift : 0)
        | (IsDown(VkLWin) || IsDown(VkRWin) ? HotkeyModifiers.Windows : 0);

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInfo
    {
        public int VirtualKey;
        public int ScanCode;
        public int Flags;
        public int Time;
        public IntPtr ExtraInfo;
    }

    /// <summary>RAWINPUTDEVICE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    /// <summary>RAWINPUTHEADER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    /// <summary>RAWKEYBOARD.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboard
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VirtualKey;
        public uint Message;
        public uint ExtraInformation;
    }

    /// <summary>RAWINPUT for a keyboard, with room for the union's largest member (RAWMOUSE, 24 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public RawKeyboard Keyboard;
        public ulong Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static partial IntPtr SetWindowsHookEx(int hookId, IntPtr proc, IntPtr module, uint threadId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(IntPtr hook);

    [LibraryImport("user32.dll")]
    private static partial IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(Message* message, IntPtr window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial IntPtr DispatchMessage(Message* message);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateWindowEx(uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr window);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterRawInputDevices(RawInputDevice* devices, uint count, uint size);

    [LibraryImport("user32.dll")]
    private static partial uint GetRawInputData(IntPtr rawInput, uint command, void* data, uint* size, uint headerSize);

    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr GetModuleHandle(string? name);
}
