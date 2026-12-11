using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Coreloom.FrameProbe;

/// <summary>
/// A small Direct3D 11 "game" for checking the in-game overlay on a build machine (see the project file). Arguments:
/// <c>--seconds N</c>, <c>--vsync</c> (present on the display's beat; otherwise as fast as it can), <c>--pcl reflex|fg</c>
/// (NVIDIA PC Latency markers on every frame, or on every other one as with 2× frame generation), <c>--topmost</c> (a
/// screen-filling window that puts itself back on top every 100 ms, as exclusive-fullscreen games do) and
/// <c>--out file</c> (what it measured, one "name=value" per line).
/// </summary>
internal static unsafe partial class Program
{
    private static readonly IntPtr HwndTopmost = new(-1);

    [STAThread]
    private static int Main(string[] args)
    {
        double seconds = 10;
        bool vsync = false;
        bool topmost = false;
        string pcl = "none";
        string? output = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--seconds": seconds = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--vsync": vsync = true; break;
                case "--topmost": topmost = true; break;
                case "--pcl": pcl = args[++i]; break;
                case "--out": output = args[++i]; break;
            }
        }

        var report = new StringBuilder();
        try
        {
            Run(seconds, vsync, topmost, pcl, report);
        }
        catch (Exception e)
        {
            report.AppendLine("error=" + e.Message.Replace('\n', ' '));
        }

        if (output is not null)
        {
            File.WriteAllText(output, report.ToString());
        }
        else
        {
            Console.Write(report.ToString());
        }

        return 0;
    }

    private static void Run(double seconds, bool vsync, bool topmost, string pcl, StringBuilder report)
    {
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        (int x, int y, int w, int h) = topmost ? (0, 0, screenW, screenH) : (120, 120, 960, 540);
        IntPtr hwnd = CreateWindowEx(topmost ? 0x8u : 0u, "STATIC", "Coreloom frame probe", 0x80000000u | 0x10000000u, x, y, w, h, 0, 0, 0, 0);
        if (hwnd == 0)
        {
            throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()})");
        }

        SetForegroundWindow(hwnd);
        var markers = pcl == "none" ? null : new PcLatencyMarkers();

        // Direct3D 11 on WARP with a flip-model swap chain (DXGI_SWAP_CHAIN_DESC, x64 layout).
        byte* desc = stackalloc byte[72];
        new Span<byte>(desc, 72).Clear();
        *(uint*)(desc + 0) = (uint)w;
        *(uint*)(desc + 4) = (uint)h;
        *(uint*)(desc + 16) = 28; // DXGI_FORMAT_R8G8B8A8_UNORM
        *(uint*)(desc + 28) = 1; // SampleDesc.Count
        *(uint*)(desc + 36) = 0x20; // DXGI_USAGE_RENDER_TARGET_OUTPUT
        *(uint*)(desc + 40) = 2; // BufferCount
        *(IntPtr*)(desc + 48) = hwnd;
        *(int*)(desc + 56) = 1; // Windowed
        *(uint*)(desc + 60) = 4; // DXGI_SWAP_EFFECT_FLIP_DISCARD
        IntPtr swapChain, device, context;
        int hr = D3D11CreateDeviceAndSwapChain(0, 5 /* WARP */, 0, 0, null, 0, 7, desc, &swapChain, &device, null, &context);
        if (hr < 0)
        {
            throw new InvalidOperationException($"D3D11CreateDeviceAndSwapChain failed (0x{hr:X8})");
        }

        var textureId = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        IntPtr buffer, view;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Vtable(swapChain, 9))(swapChain, 0, &textureId, &buffer), "GetBuffer");
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>)Vtable(device, 9))(device, buffer, null, &view), "CreateRenderTargetView");
        var present = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Vtable(swapChain, 8);
        var clear = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Vtable(context, 50);

        var perSecond = new List<int>();
        long start = Stopwatch.GetTimestamp(), secondStart = start, lastTopCheck = start;
        long end = start + (long)(seconds * Stopwatch.Frequency);
        int frames = 0, total = 0, covered = 0, reasserts = 0, notInFront = 0;
        ulong frameId = 1;
        float* color = stackalloc float[4];
        MSG message;
        while (Stopwatch.GetTimestamp() < end)
        {
            while (PeekMessage(&message, 0, 0, 0, 1))
            {
                TranslateMessage(&message);
                DispatchMessage(&message);
            }

            // With frame generation every other present is a generated frame: only the game's own frames carry markers.
            bool own = pcl != "fg" || total % 2 == 0;
            if (markers is not null && own)
            {
                markers.Mark(0, frameId); // simulation start
                markers.Mark(1, frameId);
                markers.Mark(2, frameId); // render submit start
            }

            color[0] = (total % 120) / 120f;
            color[1] = 0.2f;
            color[2] = 0.4f;
            color[3] = 1;
            clear(context, view, color);
            if (markers is not null && own)
            {
                markers.Mark(3, frameId);
                markers.Mark(4, frameId); // present start
            }

            present(swapChain, vsync ? 1u : 0u, 0);
            if (markers is not null && own)
            {
                markers.Mark(5, frameId++); // present end
            }

            frames++;
            total++;
            long now = Stopwatch.GetTimestamp();
            if (now - secondStart >= Stopwatch.Frequency)
            {
                perSecond.Add(frames);
                frames = 0;
                secondStart = now;
            }

            if (now - lastTopCheck >= Stopwatch.Frequency / 10)
            {
                lastTopCheck = now;
                if (GetForegroundWindow() != hwnd)
                {
                    notInFront++;
                }

                if (topmost && IsCovered(hwnd))
                {
                    covered++;
                    SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // put itself back on top, as such games do
                    reasserts++;
                }
            }
        }

        var steady = perSecond.Skip(1).ToList(); // the first second warms up
        report.AppendLine($"fps_mean={(steady.Count > 0 ? steady.Average() : 0).ToString("0.0", CultureInfo.InvariantCulture)}");
        report.AppendLine($"fps_seconds={string.Join(' ', perSecond)}");
        report.AppendLine($"presents={total}");
        report.AppendLine($"covered_checks={covered}");
        report.AppendLine($"reasserts={reasserts}");
        report.AppendLine($"not_in_front_checks={notInFront}");
        report.AppendLine($"pid={Environment.ProcessId}");
        markers?.Dispose();
        DestroyWindow(hwnd);
    }

    /// <summary>Another program's visible topmost window above this one, overlapping it.</summary>
    private static bool IsCovered(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var mine);
        for (IntPtr above = GetWindow(hwnd, 3); above != 0; above = GetWindow(above, 3))
        {
            if (!IsWindowVisible(above) || (GetWindowLongPtr(above, -20) & 0x8) == 0)
            {
                continue;
            }

            GetWindowThreadProcessId(above, out uint pid);
            if (pid == Environment.ProcessId)
            {
                continue;
            }

            GetWindowRect(above, out var other);
            if (other.Left < mine.Right && mine.Left < other.Right && other.Top < mine.Bottom && mine.Top < other.Bottom)
            {
                return true;
            }
        }

        return false;
    }

    private static void* Vtable(IntPtr instance, int slot) => (*(void***)instance)[slot];

    private static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new InvalidOperationException($"{what} failed (0x{hr:X8})");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr WParam, LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driverType, IntPtr software, uint flags, int* featureLevels, uint count,
        uint sdkVersion, byte* swapChainDesc, IntPtr* swapChain, IntPtr* device, int* featureLevel, IntPtr* context);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateWindowEx(uint exStyle, string className, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessage(MSG* message, IntPtr hwnd, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(MSG* message);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial IntPtr DispatchMessage(MSG* message);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hwnd, uint command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(IntPtr hwnd, int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
}

/// <summary>
/// NVIDIA's PC Latency ("PCLStats") markers as a game with Reflex writes them: TraceLogging events "PCLStatsEvent" with a
/// Marker (UInt32) and a FrameID (UInt64) from the provider 0D216F06-82A6-4D49-BC4F-8F38AE56EFAB, written by hand here
/// (the provider's GUID isn't the one .NET's EventSource would derive from its name).
/// </summary>
internal sealed unsafe partial class PcLatencyMarkers : IDisposable
{
    private static readonly Guid Provider = new("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB");
    private readonly long _handle;
    private readonly byte[] _providerMetadata;
    private readonly byte[] _eventMetadata;

    public PcLatencyMarkers()
    {
        var guid = Provider;
        long handle;
        if (EventRegister(&guid, 0, 0, &handle) != 0)
        {
            throw new InvalidOperationException("EventRegister failed");
        }

        _handle = handle;
        _providerMetadata = Sized(Encoding.UTF8.GetBytes("PCLStatsTraceLoggingProvider\0"));
        fixed (byte* traits = _providerMetadata)
        {
            EventSetInformation(_handle, 2 /* EventProviderSetTraits */, traits, (uint)_providerMetadata.Length);
        }

        // Event metadata: size, tags (0), the name, then each field's name and type (TlgInUINT32 = 8, TlgInUINT64 = 10).
        var body = new List<byte> { 0 };
        body.AddRange(Encoding.UTF8.GetBytes("PCLStatsEvent\0"));
        body.AddRange(Encoding.UTF8.GetBytes("Marker\0"));
        body.Add(8);
        body.AddRange(Encoding.UTF8.GetBytes("FrameID\0"));
        body.Add(10);
        _eventMetadata = Sized([.. body]);
    }

    /// <summary>A UInt16 size (counting itself) in front of the bytes.</summary>
    private static byte[] Sized(byte[] bytes)
    {
        var sized = new byte[bytes.Length + 2];
        ushort size = (ushort)sized.Length;
        sized[0] = (byte)size;
        sized[1] = (byte)(size >> 8);
        bytes.CopyTo(sized, 2);
        return sized;
    }

    public void Mark(uint marker, ulong frameId)
    {
        // EVENT_DESCRIPTOR: id 0, version 0, channel 11 (TraceLogging), level 5, opcode 0, task 0, keyword 0.
        byte* descriptor = stackalloc byte[16];
        new Span<byte>(descriptor, 16).Clear();
        descriptor[3] = 11;
        descriptor[4] = 5;
        fixed (byte* provider = _providerMetadata, eventMetadata = _eventMetadata)
        {
            // EVENT_DATA_DESCRIPTOR: Ptr, Size, then the type (2 provider metadata, 1 event metadata, 0 data).
            byte* data = stackalloc byte[16 * 4];
            new Span<byte>(data, 64).Clear();
            *(ulong*)(data + 0) = (ulong)provider;
            *(uint*)(data + 8) = (uint)_providerMetadata.Length;
            data[12] = 2;
            *(ulong*)(data + 16) = (ulong)eventMetadata;
            *(uint*)(data + 24) = (uint)_eventMetadata.Length;
            data[28] = 1;
            *(ulong*)(data + 32) = (ulong)&marker;
            *(uint*)(data + 40) = 4;
            *(ulong*)(data + 48) = (ulong)&frameId;
            *(uint*)(data + 56) = 8;
            EventWriteTransfer(_handle, descriptor, null, null, 4, data);
        }
    }

    public void Dispose() => EventUnregister(_handle);

    [LibraryImport("advapi32.dll")]
    private static partial uint EventRegister(Guid* provider, IntPtr callback, IntPtr context, long* handle);

    [LibraryImport("advapi32.dll")]
    private static partial uint EventSetInformation(long handle, int informationClass, void* information, uint length);

    [LibraryImport("advapi32.dll")]
    private static partial uint EventWriteTransfer(long handle, byte* descriptor, Guid* activity, Guid* related, uint count, byte* data);

    [LibraryImport("advapi32.dll")]
    private static partial uint EventUnregister(long handle);
}
