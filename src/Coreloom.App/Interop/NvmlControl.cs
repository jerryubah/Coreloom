using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Coreloom.App.Interop;

/// <summary>
/// NVIDIA's NVML, for changing the graphics card's clocks, power limit and fans (1.9.6–1.9.8, and 2.0.0's
/// Overclocking &amp; Undervolting): the documented calls nvidia-smi and NVIDIA's own tools use. Offsets go through
/// nvmlDeviceSetClockOffsets (drivers from 555) or the older
/// SetGpcClkVfOffset/SetMemClkVfOffset; the cap through SetGpuLockedClocks; the power limit stays inside the range the
/// card's firmware reports. NVML takes administrator rights for these, which Coreloom has. Loaded from the driver's own
/// nvml.dll (System32), never from anywhere else.
/// </summary>
internal sealed unsafe class NvmlControl
{
    public const int Success = 0;
    public const int NotSupported = 3;
    public const int NoPermission = 4;
    private const int ClockGraphics = 0;
    private const int ClockMemory = 2;
    private const uint OffsetVersion = 24 | (1u << 24); // nvmlClockOffset_v1: its size, version 1

    private readonly IntPtr _device;
    private readonly delegate* unmanaged<IntPtr, ClockOffset*, int> _getClockOffsets;
    private readonly delegate* unmanaged<IntPtr, ClockOffset*, int> _setClockOffsets;
    private readonly delegate* unmanaged<IntPtr, int*, int*, int> _gpcRange;
    private readonly delegate* unmanaged<IntPtr, int*, int*, int> _memRange;
    private readonly delegate* unmanaged<IntPtr, int*, int> _getGpc;
    private readonly delegate* unmanaged<IntPtr, int*, int> _getMem;
    private readonly delegate* unmanaged<IntPtr, int, int> _setGpc;
    private readonly delegate* unmanaged<IntPtr, int, int> _setMem;
    private readonly delegate* unmanaged<IntPtr, uint*, uint*, int> _powerConstraints;
    private readonly delegate* unmanaged<IntPtr, uint*, int> _powerDefault;
    private readonly delegate* unmanaged<IntPtr, uint*, int> _powerLimit;
    private readonly delegate* unmanaged<IntPtr, uint, int> _setPowerLimit;
    private readonly delegate* unmanaged<IntPtr, uint*, int> _powerUsage;
    private readonly delegate* unmanaged<IntPtr, uint, uint, int> _lockClocks;
    private readonly delegate* unmanaged<IntPtr, int> _resetClocks;
    private readonly delegate* unmanaged<IntPtr, uint*, int> _fans;
    private readonly delegate* unmanaged<IntPtr, uint*, uint*, int> _fanRange;
    private readonly delegate* unmanaged<IntPtr, uint, uint, int> _setFan;
    private readonly delegate* unmanaged<IntPtr, uint, int> _defaultFan;
    private readonly delegate* unmanaged<IntPtr, uint, uint*, int> _getFan;
    private readonly delegate* unmanaged<IntPtr, int, uint*, int> _temperature;
    private readonly delegate* unmanaged<IntPtr, int, uint*, int> _clock;

    [StructLayout(LayoutKind.Sequential)]
    private struct ClockOffset
    {
        public uint Version;
        public int Type;
        public int Pstate;
        public int OffsetMHz;
        public int MinMHz;
        public int MaxMHz;
    }

    private NvmlControl(IntPtr library, IntPtr device, string name)
    {
        _device = device;
        Name = name;
        IntPtr F(string export) => NativeLibrary.TryGetExport(library, export, out IntPtr p) ? p : IntPtr.Zero;
        _getClockOffsets = (delegate* unmanaged<IntPtr, ClockOffset*, int>)F("nvmlDeviceGetClockOffsets");
        _setClockOffsets = (delegate* unmanaged<IntPtr, ClockOffset*, int>)F("nvmlDeviceSetClockOffsets");
        _gpcRange = (delegate* unmanaged<IntPtr, int*, int*, int>)F("nvmlDeviceGetGpcClkMinMaxVfOffset");
        _memRange = (delegate* unmanaged<IntPtr, int*, int*, int>)F("nvmlDeviceGetMemClkMinMaxVfOffset");
        _getGpc = (delegate* unmanaged<IntPtr, int*, int>)F("nvmlDeviceGetGpcClkVfOffset");
        _getMem = (delegate* unmanaged<IntPtr, int*, int>)F("nvmlDeviceGetMemClkVfOffset");
        _setGpc = (delegate* unmanaged<IntPtr, int, int>)F("nvmlDeviceSetGpcClkVfOffset");
        _setMem = (delegate* unmanaged<IntPtr, int, int>)F("nvmlDeviceSetMemClkVfOffset");
        _powerConstraints = (delegate* unmanaged<IntPtr, uint*, uint*, int>)F("nvmlDeviceGetPowerManagementLimitConstraints");
        _powerDefault = (delegate* unmanaged<IntPtr, uint*, int>)F("nvmlDeviceGetPowerManagementDefaultLimit");
        _powerLimit = (delegate* unmanaged<IntPtr, uint*, int>)F("nvmlDeviceGetPowerManagementLimit");
        _setPowerLimit = (delegate* unmanaged<IntPtr, uint, int>)F("nvmlDeviceSetPowerManagementLimit");
        _powerUsage = (delegate* unmanaged<IntPtr, uint*, int>)F("nvmlDeviceGetPowerUsage");
        _lockClocks = (delegate* unmanaged<IntPtr, uint, uint, int>)F("nvmlDeviceSetGpuLockedClocks");
        _resetClocks = (delegate* unmanaged<IntPtr, int>)F("nvmlDeviceResetGpuLockedClocks");
        _fans = (delegate* unmanaged<IntPtr, uint*, int>)F("nvmlDeviceGetNumFans");
        _fanRange = (delegate* unmanaged<IntPtr, uint*, uint*, int>)F("nvmlDeviceGetMinMaxFanSpeed");
        _setFan = (delegate* unmanaged<IntPtr, uint, uint, int>)F("nvmlDeviceSetFanSpeed_v2");
        _defaultFan = (delegate* unmanaged<IntPtr, uint, int>)F("nvmlDeviceSetDefaultFanSpeed_v2");
        _getFan = (delegate* unmanaged<IntPtr, uint, uint*, int>)F("nvmlDeviceGetFanSpeed_v2");
        _temperature = (delegate* unmanaged<IntPtr, int, uint*, int>)F("nvmlDeviceGetTemperature");
        _clock = (delegate* unmanaged<IntPtr, int, uint*, int>)F("nvmlDeviceGetClockInfo");
    }

    /// <summary>"NVIDIA GeForce RTX 5090".</summary>
    public string Name { get; }

    /// <summary>The first NVIDIA graphics card, or null (no driver, no card) with the reason.</summary>
    public static NvmlControl? Open(out string? problem)
    {
        problem = null;
        string path = Path.Combine(Environment.SystemDirectory, "nvml.dll");
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out IntPtr library))
        {
            problem = "No NVIDIA graphics driver was found. Overclocking and undervolting need an NVIDIA graphics card (AMD and Intel cards aren't supported).";
            return null;
        }

        try
        {
            var init = (delegate* unmanaged<int>)NativeLibrary.GetExport(library, "nvmlInit_v2");
            var count = (delegate* unmanaged<uint*, int>)NativeLibrary.GetExport(library, "nvmlDeviceGetCount_v2");
            var handle = (delegate* unmanaged<uint, IntPtr*, int>)NativeLibrary.GetExport(library, "nvmlDeviceGetHandleByIndex_v2");
            var name = (delegate* unmanaged<IntPtr, byte*, uint, int>)NativeLibrary.GetExport(library, "nvmlDeviceGetName");
            uint devices = 0;
            IntPtr device;
            if (init() != Success || count(&devices) != Success || devices == 0 || handle(0, &device) != Success)
            {
                problem = "The NVIDIA driver didn't report a graphics card.";
                return null;
            }

            byte* buffer = stackalloc byte[96];
            string cardName = name(device, buffer, 96) == Success ? Encoding.UTF8.GetString(buffer, new ReadOnlySpan<byte>(buffer, 96).IndexOf((byte)0) is int n and >= 0 ? n : 96) : "NVIDIA graphics card";
            return new NvmlControl(library, device, cardName);
        }
        catch (EntryPointNotFoundException)
        {
            problem = "This NVIDIA driver is too old for overclocking from Coreloom. Update it on the Drivers page.";
            return null;
        }
    }

    // ---- Offsets ---------------------------------------------------------------------------------------------------

    /// <summary>The core offset now and its range (MHz), or null when the driver doesn't say.</summary>
    public (int Offset, int Min, int Max)? CoreOffset() => Offset(ClockGraphics, _getGpc, _gpcRange);

    /// <summary>The memory offset now and its range in NVML's "effective" MHz (twice Afterburner's figure).</summary>
    public (int Offset, int Min, int Max)? MemoryOffset() => Offset(ClockMemory, _getMem, _memRange);

    private (int Offset, int Min, int Max)? Offset(int type, delegate* unmanaged<IntPtr, int*, int> get, delegate* unmanaged<IntPtr, int*, int*, int> range)
    {
        if (_getClockOffsets is not null)
        {
            var info = new ClockOffset { Version = OffsetVersion, Type = type, Pstate = 0 };
            if (_getClockOffsets(_device, &info) == Success && info.MaxMHz > info.MinMHz)
            {
                return (info.OffsetMHz, info.MinMHz, info.MaxMHz);
            }
        }

        int offset = 0, min = 0, max = 0;
        if (get is not null && range is not null && get(_device, &offset) == Success && range(_device, &min, &max) == Success && max > min)
        {
            return (offset, min, max);
        }

        return null;
    }

    public int SetCoreOffset(int mhz) => SetOffset(ClockGraphics, mhz, _setGpc);

    public int SetMemoryOffset(int effectiveMHz) => SetOffset(ClockMemory, effectiveMHz, _setMem);

    private int SetOffset(int type, int mhz, delegate* unmanaged<IntPtr, int, int> legacy)
    {
        int result = NotSupported;
        if (_setClockOffsets is not null)
        {
            var info = new ClockOffset { Version = OffsetVersion, Type = type, Pstate = 0, OffsetMHz = mhz };
            result = _setClockOffsets(_device, &info);
        }

        if (result != Success && legacy is not null)
        {
            result = legacy(_device, mhz);
        }

        return result;
    }

    // ---- Power -------------------------------------------------------------------------------------------------------

    /// <summary>The power limit's range and default (milliwatts), from the card's firmware.</summary>
    public (uint Min, uint Max, uint Default, uint Current)? Power()
    {
        uint min = 0, max = 0, standard = 0, current = 0;
        if (_powerConstraints is null || _powerDefault is null || _powerConstraints(_device, &min, &max) != Success || _powerDefault(_device, &standard) != Success || standard == 0)
        {
            return null;
        }

        if (_powerLimit is not null)
        {
            _powerLimit(_device, &current);
        }

        return (min, max, standard, current == 0 ? standard : current);
    }

    public int SetPowerLimit(uint milliwatts) => _setPowerLimit is null ? NotSupported : _setPowerLimit(_device, milliwatts);

    public double? PowerWatts()
    {
        uint mw = 0;
        return _powerUsage is not null && _powerUsage(_device, &mw) == Success ? mw / 1000.0 : null;
    }

    // ---- The clock cap -------------------------------------------------------------------------------------------------

    public bool CanCap => _lockClocks is not null && _resetClocks is not null;

    /// <summary>Caps the core clock (the card still idles low: the lower bound is left open), or removes the cap with 0.</summary>
    public int Cap(int mhz)
    {
        if (!CanCap)
        {
            return NotSupported;
        }

        if (mhz <= 0)
        {
            return _resetClocks(_device);
        }

        int result = _lockClocks(_device, 0, (uint)mhz);
        return result == Success ? result : _lockClocks(_device, 210, (uint)mhz); // drivers that refuse an open lower bound
    }

    // ---- Fans and readings ------------------------------------------------------------------------------------------------

    public (int Count, int Min, int Max) Fans()
    {
        uint count = 0, min = 0, max = 100;
        if (_fans is null || _setFan is null || _defaultFan is null || _fans(_device, &count) != Success)
        {
            return (0, 0, 100);
        }

        if (_fanRange is not null && _fanRange(_device, &min, &max) != Success)
        {
            (min, max) = (30, 100);
        }

        return ((int)count, (int)min, (int)Math.Max(min, max));
    }

    public int SetFan(int fan, int percent) => _setFan is null ? NotSupported : _setFan(_device, (uint)fan, (uint)percent);

    public int DefaultFan(int fan) => _defaultFan is null ? NotSupported : _defaultFan(_device, (uint)fan);

    public int? FanPercent()
    {
        uint percent = 0;
        return _getFan is not null && _getFan(_device, 0, &percent) == Success ? (int)percent : null;
    }

    public double? Temperature()
    {
        uint celsius = 0;
        return _temperature is not null && _temperature(_device, 0, &celsius) == Success ? celsius : null;
    }

    public int? CoreClock() => Clock(ClockGraphics);

    public int? MemoryClock() => Clock(ClockMemory);

    private int? Clock(int type)
    {
        uint mhz = 0;
        return _clock is not null && _clock(_device, type, &mhz) == Success ? (int)mhz : null;
    }

    public static string Describe(int result) => result switch
    {
        Success => "done",
        NotSupported => "the driver doesn't allow this on this card",
        NoPermission => "the driver refused (no permission)",
        2 => "the driver refused the value",
        _ => $"the driver returned error {result}",
    };
}
