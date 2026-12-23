using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Coreloom.Core.Overlay;
using Coreloom.Hardware.Native;

namespace Coreloom.Hardware.Gaming;

/// <summary>
/// One program's processor and memory use, for the overlay: its share of the processor, its busiest thread and its
/// memory. From Windows' process list (one NtQuerySystemInformation call): no handle to the program is opened, so it
/// works, and stays out of the way, with games that anti-cheat protects.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class GameProcessSampler
{
    /// <summary>SYSTEM_PROCESS_INFORMATION is 256 bytes on 64-bit Windows; its threads (80 bytes each) follow it.</summary>
    private const int ProcessSize = 256;

    private const int ThreadSize = 80;

    private readonly Dictionary<long, long> _threads = []; // thread id → its processor time (100 ns)
    private byte[] _buffer = new byte[1024 * 1024];
    private int _processId;
    private long _cpu;
    private long _at;

    /// <summary>The program's use since the last call, or null the first time and when it isn't running.</summary>
    public GameProcessUsage? Sample(int processId)
    {
        if (!Query(out int length))
        {
            return null;
        }

        long now = Environment.TickCount64;
        fixed (byte* start = _buffer)
        {
            int offset = 0;
            while (offset + ProcessSize <= length)
            {
                var info = (SystemProcessInformation*)(start + offset);
                if (info->UniqueProcessId == processId)
                {
                    return Measure(start + offset, info, processId, now, Math.Min(length - offset, info->NextEntryOffset == 0 ? int.MaxValue : (int)info->NextEntryOffset));
                }

                if (info->NextEntryOffset == 0)
                {
                    break;
                }

                offset += (int)info->NextEntryOffset;
            }
        }

        _processId = 0;
        return null;
    }

    private GameProcessUsage? Measure(byte* entry, SystemProcessInformation* info, int processId, long now, int size)
    {
        long cpu = info->UserTime + info->KernelTime;
        bool known = processId == _processId && now > _at;
        double elapsed = Math.Max(1, now - _at) * 10_000.0; // in 100 ns
        double busiest = 0;
        if (!known)
        {
            _threads.Clear();
        }

        var seen = new HashSet<long>();
        int count = (int)Math.Min(info->NumberOfThreads, (uint)Math.Max(0, (size - ProcessSize) / ThreadSize));
        for (int i = 0; i < count; i++)
        {
            byte* thread = entry + ProcessSize + (i * ThreadSize);
            long time = *(long*)thread + *(long*)(thread + 8); // kernel and user time
            long id = *(long*)(thread + 48);
            seen.Add(id);
            if (known)
            {
                // A thread that wasn't there before (or a new one with an old one's number) ran all its time since.
                long before = _threads.GetValueOrDefault(id);
                busiest = Math.Max(busiest, (time >= before ? time - before : time) * 100 / elapsed);
            }

            _threads[id] = time;
        }

        foreach (long gone in _threads.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            _threads.Remove(gone);
        }

        long previous = _cpu;
        (_processId, _cpu, _at) = (processId, cpu, now);
        if (!known)
        {
            return null;
        }

        long memory = info->WorkingSetPrivateSize > 0 ? info->WorkingSetPrivateSize : (long)info->WorkingSetSize;
        return new GameProcessUsage(
            Math.Clamp((cpu - previous) * 100 / elapsed / Environment.ProcessorCount, 0, 100),
            Math.Clamp(busiest, 0, 100),
            memory);
    }

    private bool Query(out int length)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            fixed (byte* p = _buffer)
            {
                int status = Win32.NtQuerySystemInformation(Win32.SystemProcessInformationClass, p, (uint)_buffer.Length, out uint needed);
                if (status == 0)
                {
                    length = (int)Math.Min(needed == 0 ? (uint)_buffer.Length : needed, (uint)_buffer.Length);
                    return true;
                }

                long next = Math.Max(needed + (128L * 1024), _buffer.Length * 2L);
                if (status != Win32.StatusInfoLengthMismatch || next > 64 * 1024 * 1024)
                {
                    break;
                }

                _buffer = new byte[next];
            }
        }

        length = 0;
        return false;
    }
}
