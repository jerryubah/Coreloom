using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Coreloom.FrameProbe;

/// <summary>
/// A small Direct3D 11 "game" for checking the in-game overlay on a build machine (see the project file). Arguments:
/// <c>--seconds N</c>, <c>--vsync</c> (present on the display's beat; otherwise as fast as it can), <c>--d3d12</c> (Direct3D 12
/// on WARP instead of Direct3D 11, since 1.9.6), <c>--pcl reflex|fg</c>
/// (NVIDIA PC Latency markers on every frame, or on every other one as with 2× frame generation), <c>--topmost</c> (a
/// screen-filling window that puts itself back on top every 100 ms, as exclusive-fullscreen games do) and
/// <c>--present-test</c> (since 1.9.8: a DXGI_PRESENT_TEST present before every frame, as some engines make to see whether
/// their window can still be shown), <c>--scene</c> (the graphics objects a game makes, see <see cref="Scene"/>), <c>--objects N</c> (as many textures as a big game keeps, one more
/// made and one released every frame; Direct3D 12) and <c>--out file</c> (what it measured, one "name=value" per line).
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
        bool d3d12 = false;
        bool presentTest = false;
        bool scene = false;
        int objects = 0;
        string pcl = "none";
        string? output = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--seconds": seconds = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--vsync": vsync = true; break;
                case "--topmost": topmost = true; break;
                case "--d3d12": d3d12 = true; break;
                case "--present-test": presentTest = true; break;
                case "--scene": scene = true; break;
                case "--objects": objects = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--pcl": pcl = args[++i]; break;
                case "--out": output = args[++i]; break;
            }
        }

        var report = new StringBuilder();
        try
        {
            Run(seconds, vsync, topmost, d3d12, pcl, presentTest, scene, objects, report);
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

    private static void Run(double seconds, bool vsync, bool topmost, bool d3d12, string pcl, bool presentTest, bool scene, int objects, StringBuilder report)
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

        using IRenderer renderer = d3d12 ? new Direct3D12(hwnd, w, h) : new Direct3D11(hwnd, w, h);
        report.AppendLine($"api={(d3d12 ? 12 : 11)}");
        if (scene)
        {
            try
            {
                if (d3d12)
                {
                    Scene.Direct3D12(renderer.Device, report);
                }
                else
                {
                    Scene.Direct3D11(renderer.Device, report);
                }
            }
            catch (Exception e)
            {
                report.AppendLine("scene_error=" + e.Message.Replace('\n', ' '));
            }
        }

        Scene.Crowd? crowd = null;
        if (objects > 0 && d3d12)
        {
            crowd = new Scene.Crowd(renderer.Device, objects);
            crowd.Fill(report);
        }

        var perSecond = new List<int>();
        long start = Stopwatch.GetTimestamp(), secondStart = start, lastTopCheck = start;
        long end = start + (long)(seconds * Stopwatch.Frequency);
        int frames = 0, total = 0, covered = 0, reasserts = 0, notInFront = 0, tests = 0;
        long lastFrame = 0, longest = 0;
        int over50 = 0;
        ulong frameId = 1;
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

            crowd?.Frame();
            renderer.Draw((total % 120) / 120f, 0.2f, 0.4f);
            if (markers is not null && own)
            {
                markers.Mark(3, frameId);
                markers.Mark(4, frameId); // present start
            }

            if (presentTest)
            {
                renderer.PresentTest();
                tests++;
            }

            renderer.Present(vsync);
            if (markers is not null && own)
            {
                markers.Mark(5, frameId++); // present end
            }

            frames++;
            total++;
            long now = Stopwatch.GetTimestamp();
            if (now - start >= Stopwatch.Frequency) // the first second warms up
            {
                long frame = lastFrame == 0 ? 0 : now - lastFrame;
                longest = Math.Max(longest, frame);
                over50 += frame > Stopwatch.Frequency / 20 ? 1 : 0;
                lastFrame = now;
            }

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
        report.AppendLine($"longest_ms={(longest * 1000.0 / Stopwatch.Frequency).ToString("0.0", CultureInfo.InvariantCulture)}");
        report.AppendLine($"frames_over_50ms={over50}");
        report.AppendLine($"test_presents={tests}");
        report.AppendLine($"fps_seconds={string.Join(' ', perSecond)}");
        report.AppendLine($"presents={total}");
        report.AppendLine($"covered_checks={covered}");
        report.AppendLine($"reasserts={reasserts}");
        report.AppendLine($"not_in_front_checks={notInFront}");
        report.AppendLine($"pid={Environment.ProcessId}");
        markers?.Dispose();
        DestroyWindow(hwnd);
    }

    private interface IRenderer : IDisposable
    {
        IntPtr Device { get; }

        void Draw(float r, float g, float b);

        void Present(bool vsync);

        /// <summary>IDXGISwapChain::Present(0, DXGI_PRESENT_TEST): asks whether the window can be shown; shows nothing.</summary>
        void PresentTest();
    }

    /// <summary>Direct3D 11 on WARP with a flip-model swap chain (DXGI_SWAP_CHAIN_DESC, x64 layout).</summary>
    private sealed class Direct3D11 : IRenderer
    {
        private readonly IntPtr _swapChain, _context, _view;

        public IntPtr Device { get; }

        public Direct3D11(IntPtr hwnd, int w, int h)
        {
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
            (_swapChain, _context, _view) = (swapChain, context, view);
            Device = device;
        }

        public void Draw(float r, float g, float b)
        {
            float* color = stackalloc float[4] { r, g, b, 1 };
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Vtable(_context, 50))(_context, _view, color);
        }

        public void Present(bool vsync) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Vtable(_swapChain, 8))(_swapChain, vsync ? 1u : 0u, 0);

        public void PresentTest() => ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Vtable(_swapChain, 8))(_swapChain, 0, 1);

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Direct3D 12 on WARP: a direct queue, a flip-model swap chain on it, and each frame a command list that clears the
    /// back buffer (with the barriers a game has), then Present, then a wait on a fence for the frame to finish.
    /// </summary>
    private sealed class Direct3D12 : IRenderer
    {
        private const uint StatePresent = 0, StateRenderTarget = 4;
        private readonly IntPtr _queue, _swapChain, _allocator, _list, _fence, _event;
        private readonly IntPtr[] _buffers = new IntPtr[2];
        private readonly nuint[] _targets = new nuint[2];
        private ulong _fenceValue;

        public IntPtr Device { get; }

        public Direct3D12(IntPtr hwnd, int w, int h)
        {
            var factoryId = new Guid("1bc6ea02-ef36-464f-bf0c-21ca39e5168a");   // IDXGIFactory4
            var adapterId = new Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0");   // IDXGIAdapter
            var deviceId = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");    // ID3D12Device
            var queueId = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");     // ID3D12CommandQueue
            var swapChain3Id = new Guid("94d99bdb-f1f8-4ab0-b236-7da0170edab1"); // IDXGISwapChain3
            var heapId = new Guid("8efb471d-616c-4f49-90f7-127bb763fa51");      // ID3D12DescriptorHeap
            var resourceId = new Guid("696442be-a72e-4059-bc79-5b5c98040fad");  // ID3D12Resource
            var allocatorId = new Guid("6102dee4-af59-4b09-b999-b44d73f09b24"); // ID3D12CommandAllocator
            var listId = new Guid("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455");      // ID3D12GraphicsCommandList
            var fenceId = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");     // ID3D12Fence

            IntPtr factory, adapter, device, queue, swapChain1, swapChain, heap, allocator, list, fence;
            Check(CreateDXGIFactory2(0, &factoryId, &factory), "CreateDXGIFactory2");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Vtable(factory, 27))(factory, &adapterId, &adapter), "EnumWarpAdapter");
            Check(D3D12CreateDevice(adapter, 0xb000, &deviceId, &device), "D3D12CreateDevice");

            byte* queueDesc = stackalloc byte[16];
            new Span<byte>(queueDesc, 16).Clear(); // DIRECT, normal priority
            Check(((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int>)Vtable(device, 8))(device, queueDesc, &queueId, &queue), "CreateCommandQueue");

            byte* desc = stackalloc byte[48]; // DXGI_SWAP_CHAIN_DESC1
            new Span<byte>(desc, 48).Clear();
            *(uint*)(desc + 0) = (uint)w;
            *(uint*)(desc + 4) = (uint)h;
            *(uint*)(desc + 8) = 28;   // R8G8B8A8_UNORM
            *(uint*)(desc + 16) = 1;   // SampleDesc.Count
            *(uint*)(desc + 24) = 0x20; // RENDER_TARGET_OUTPUT
            *(uint*)(desc + 28) = 2;   // BufferCount
            *(uint*)(desc + 36) = 4;   // FLIP_DISCARD
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void*, void*, IntPtr, IntPtr*, int>)Vtable(factory, 15))(factory, queue, hwnd, desc, null, 0, &swapChain1), "CreateSwapChainForHwnd");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Vtable(swapChain1, 0))(swapChain1, &swapChain3Id, &swapChain), "QueryInterface IDXGISwapChain3");

            byte* heapDesc = stackalloc byte[16];
            new Span<byte>(heapDesc, 16).Clear();
            *(uint*)(heapDesc + 0) = 2; // RTV
            *(uint*)(heapDesc + 4) = 2; // two descriptors
            Check(((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int>)Vtable(device, 14))(device, heapDesc, &heapId, &heap), "CreateDescriptorHeap");
            uint increment = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint>)Vtable(device, 15))(device, 2);
            nuint start;
            ((delegate* unmanaged[Stdcall]<IntPtr, nuint*, nuint*>)Vtable(heap, 9))(heap, &start); // returned through a pointer (MSVC's ABI for this method)
            for (uint i = 0; i < 2; i++)
            {
                IntPtr buffer;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Vtable(swapChain, 9))(swapChain, i, &resourceId, &buffer), "GetBuffer");
                _buffers[i] = buffer;
                _targets[i] = start + (i * increment);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, nuint, void>)Vtable(device, 20))(device, buffer, null, _targets[i]);
            }

            Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Vtable(device, 9))(device, 0, &allocatorId, &allocator), "CreateCommandAllocator");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr, IntPtr, Guid*, IntPtr*, int>)Vtable(device, 12))(device, 0, 0, allocator, 0, &listId, &list), "CreateCommandList");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vtable(list, 9))(list), "Close");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, Guid*, IntPtr*, int>)Vtable(device, 36))(device, 0, 0, &fenceId, &fence), "CreateFence");
            (_queue, _swapChain, _allocator, _list, _fence) = (queue, swapChain, allocator, list, fence);
            _event = CreateEventW(0, 0, 0, 0);
            Device = device;
        }

        public void Draw(float r, float g, float b)
        {
            uint index = ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Vtable(_swapChain, 36))(_swapChain);
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vtable(_allocator, 8))(_allocator), "Reset allocator");
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)Vtable(_list, 10))(_list, _allocator, 0), "Reset list");
            Barrier(_buffers[index], StatePresent, StateRenderTarget);
            float* color = stackalloc float[4] { r, g, b, 1 };
            ((delegate* unmanaged[Stdcall]<IntPtr, nuint, float*, uint, void*, void>)Vtable(_list, 48))(_list, _targets[index], color, 0, null);
            Barrier(_buffers[index], StateRenderTarget, StatePresent);
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Vtable(_list, 9))(_list), "Close");
            IntPtr list = _list;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, void>)Vtable(_queue, 10))(_queue, 1, &list);
        }

        private void Barrier(IntPtr resource, uint before, uint after)
        {
            byte* barrier = stackalloc byte[32]; // D3D12_RESOURCE_BARRIER, a transition
            new Span<byte>(barrier, 32).Clear();
            *(IntPtr*)(barrier + 8) = resource;
            *(uint*)(barrier + 16) = 0xFFFFFFFF; // all subresources
            *(uint*)(barrier + 20) = before;
            *(uint*)(barrier + 24) = after;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, void*, void>)Vtable(_list, 26))(_list, 1, barrier);
        }

        public void PresentTest() => ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Vtable(_swapChain, 8))(_swapChain, 0, 1);

        public void Present(bool vsync)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Vtable(_swapChain, 8))(_swapChain, vsync ? 1u : 0u, 0);
            ulong value = ++_fenceValue;
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, ulong, int>)Vtable(_queue, 14))(_queue, _fence, value);
            if (((delegate* unmanaged[Stdcall]<IntPtr, ulong>)Vtable(_fence, 8))(_fence) < value)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, int>)Vtable(_fence, 9))(_fence, value, _event);
                WaitForSingleObject(_event, 5000);
            }
        }

        public void Dispose() => CloseHandle(_event);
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

    [LibraryImport("dxgi.dll")]
    private static partial int CreateDXGIFactory2(uint flags, Guid* riid, IntPtr* factory);

    [LibraryImport("d3d12.dll")]
    private static partial int D3D12CreateDevice(IntPtr adapter, int minimumFeatureLevel, Guid* riid, IntPtr* device);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateEventW")]
    private static partial IntPtr CreateEventW(IntPtr attributes, int manualReset, int initialState, IntPtr name);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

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
