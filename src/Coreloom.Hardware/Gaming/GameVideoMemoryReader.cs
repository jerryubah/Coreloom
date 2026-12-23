using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Coreloom.Core.Overlay;

namespace Coreloom.Hardware.Gaming;

/// <summary>
/// A program's graphics memory and the budget Windows gives it, from the graphics kernel
/// (D3DKMTQueryVideoMemoryInfo, documented for asking about another process). It is what the program itself is told by
/// DXGI's QueryVideoMemoryInfo. When Windows won't say (anti-cheat keeps other programs from opening the game), the
/// "GPU Process Memory" counters give what it uses, without a budget.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe partial class GameVideoMemoryReader : IDisposable
{
    private const uint ProcessQueryInformation = 0x0400;

    private readonly List<uint> _adapters = [];
    private GpuProcessMemory? _counters;
    private bool _opened;
    private bool _countersTried;

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterInfo
    {
        public uint Adapter;
        public uint LuidLow;
        public int LuidHigh;
        public uint Sources;
        public int PrecisePresentRegionsPreferred;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumAdapters
    {
        public uint Count;
        public AdapterInfo* Adapters;
    }

    /// <summary>D3DKMT_QUERYVIDEOMEMORYINFO (56 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct VideoMemoryInfo
    {
        public IntPtr Process;
        public uint Adapter;
        public int Segment; // 0 the card's own memory, 1 shared system memory
        public ulong Budget;
        public ulong Usage;
        public ulong Reservation;
        public ulong AvailableForReservation;
        public uint PhysicalAdapter;
    }

    /// <summary>The program's graphics memory on the card it uses most, or null when nothing can be read.</summary>
    public GameVideoMemory? Read(int processId)
    {
        try
        {
            if (FromKernel(processId) is { } memory)
            {
                return memory;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // an old Windows: the counters below
        }

        if (!_countersTried)
        {
            _countersTried = true;
            _counters = GpuProcessMemory.Open(out _);
        }

        return _counters?.Read([processId]) is { Dedicated: > 0 } used ? new GameVideoMemory(used.Dedicated, 0, used.Shared, 0) : null;
    }

    public void Dispose()
    {
        foreach (uint adapter in _adapters)
        {
            uint handle = adapter;
            _ = D3DKMTCloseAdapter(&handle);
        }

        _adapters.Clear();
        _counters?.Dispose();
        _counters = null;
    }

    private GameVideoMemory? FromKernel(int processId)
    {
        Open();
        if (_adapters.Count == 0)
        {
            return null;
        }

        IntPtr process = OpenProcess(ProcessQueryInformation, 0, (uint)processId);
        if (process == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            GameVideoMemory? best = null;
            foreach (uint adapter in _adapters)
            {
                var own = new VideoMemoryInfo { Process = process, Adapter = adapter, Segment = 0 };
                if (D3DKMTQueryVideoMemoryInfo(&own) != 0 || own.Usage == 0 || (long)own.Usage <= (best?.Used ?? 0))
                {
                    continue;
                }

                var shared = new VideoMemoryInfo { Process = process, Adapter = adapter, Segment = 1 };
                bool knowsShared = D3DKMTQueryVideoMemoryInfo(&shared) == 0;
                best = new GameVideoMemory((long)own.Usage, (long)own.Budget, knowsShared ? (long)shared.Usage : 0, knowsShared ? (long)shared.Budget : 0);
            }

            return best;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private void Open()
    {
        if (_opened)
        {
            return;
        }

        _opened = true;
        var query = new EnumAdapters();
        if (D3DKMTEnumAdapters2(&query) != 0 || query.Count == 0)
        {
            return;
        }

        var adapters = new AdapterInfo[query.Count];
        fixed (AdapterInfo* p = adapters)
        {
            query.Adapters = p;
            if (D3DKMTEnumAdapters2(&query) == 0)
            {
                _adapters.AddRange(adapters.Take((int)Math.Min(query.Count, (uint)adapters.Length)).Select(a => a.Adapter).Where(a => a != 0));
            }
        }
    }

    [LibraryImport("gdi32.dll")]
    private static partial int D3DKMTEnumAdapters2(EnumAdapters* query);

    [LibraryImport("gdi32.dll")]
    private static partial int D3DKMTQueryVideoMemoryInfo(VideoMemoryInfo* query);

    [LibraryImport("gdi32.dll")]
    private static partial int D3DKMTCloseAdapter(uint* adapter);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr OpenProcess(uint access, int inherit, uint processId);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
