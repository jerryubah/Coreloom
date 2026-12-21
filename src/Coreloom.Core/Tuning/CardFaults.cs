using System.Globalization;

namespace Coreloom.Core.Tuning;

/// <summary>What Windows recorded when something went wrong.</summary>
public enum FaultSource
{
    /// <summary>The graphics driver stopped responding and recovered ("Display" 4101) or reported an error of the card (nvlddmkm).</summary>
    DriverReset,

    /// <summary>A program closed with a crash ("Application Error" 1000).</summary>
    ProgramCrash,

    /// <summary>Windows restarted without shutting down ("Kernel-Power" 41 or "EventLog" 6008).</summary>
    UnexpectedRestart,
}

/// <summary>One thing that went wrong, as Coreloom reads it from Windows' event logs (since 2.0.0).</summary>
public sealed record FaultEvent
{
    public FaultSource Source { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>The program that crashed ("SOTTR.exe"), or the program in front when the driver reset.</summary>
    public string? Program { get; init; }

    /// <summary>The module a crash happened in (the event's "Faulting module name": "nvwgf2umx.dll", "SOTTR.exe", "dxgi.dll").</summary>
    public string? Module { get; init; }

    /// <summary>The crash's exception code (0xC0000005 is an access violation, 0x887A0006 the graphics device hanging).</summary>
    public uint? ExceptionCode { get; init; }

    /// <summary>A restart's stop code (Kernel-Power 41's BugcheckCode: 0 after a power cut, a hard reset or a freeze).</summary>
    public uint? StopCode { get; init; }

    /// <summary>Where it was read ("Display 4101", "nvlddmkm 153", "Application Error 1000"), for the log.</summary>
    public string? Origin { get; init; }

    /// <summary>The crashed program is a game in the library.</summary>
    public bool IsGame { get; init; }

    /// <summary>For a restart: a game or Coreloom's own test was running with the tuning when Windows stopped (Coreloom's own mark).</summary>
    public bool DuringLoad { get; init; }
}

/// <summary>Whose fault it was.</summary>
public enum FaultVerdict
{
    /// <summary>The graphics card's tuning: the stabilizer steps it back one notch.</summary>
    Card,

    /// <summary>Something else (the game's own code, a mod or an overlay, another program): nothing changes.</summary>
    NotTheCard,
}

/// <summary>
/// A verdict: what happened ("SOTTR.exe crashed in dxgi.dll") and, for one that wasn't the card, why not ("outside
/// NVIDIA's graphics driver, with no driver reset"), in phrases for the activity log.
/// </summary>
public sealed record FaultJudgement(FaultVerdict Verdict, string What, string? Why = null)
{
    public string Reason => Why is null ? What : $"{What} ({Why})";
}

/// <summary>
/// Judges whether something that went wrong was the graphics card's tuning (since 2.0.0). 1.9.6–1.9.8's stabilizer
/// stepped a tuning back after any two crashes of a library game; games crash for many reasons that have nothing to do
/// with the card's clocks (their own bugs, mods such as ReShade, overlays, anti-cheat), so a tuning was worn down by
/// crashes it didn't cause. Only these are the card's:
/// <list type="bullet">
/// <item>a driver reset (several events within <see cref="SameFault"/> are one reset);</item>
/// <item>a game crashing inside NVIDIA's graphics driver (<see cref="DriverModules"/>), with a lost graphics device
/// (<see cref="DeviceLostCodes"/>), or within <see cref="CrashNearReset"/> of a driver reset (then the reset is what
/// counts, once);</item>
/// <item>Windows stopping with a graphics stop code (<see cref="VideoStopCodes"/>), or without one (a freeze, a hard
/// reset) while a game or Coreloom's test was running with the tuning.</item>
/// </list>
/// </summary>
public static class CardFaults
{
    /// <summary>Events of one driver reset arrive together ("Display" 4101 with nvlddmkm 153 or 14): one fault.</summary>
    public static readonly TimeSpan SameFault = TimeSpan.FromSeconds(60);

    /// <summary>A game crash this close to a driver reset went down with the card.</summary>
    public static readonly TimeSpan CrashNearReset = TimeSpan.FromSeconds(90);

    /// <summary>
    /// NVIDIA's user-mode graphics drivers: Direct3D 11/12 (nvwgf2umx), Direct3D 9 (nvd3dumx), OpenGL and Vulkan
    /// (nvoglv64), the shader compiler (nvgpucomp64) and the loader (nvldumdx), with their 32-bit names. A game that
    /// crashes inside one of them with an overclock is the usual sign of a card that doesn't hold it.
    /// </summary>
    public static readonly IReadOnlyList<string> DriverModules =
    [
        "nvwgf2umx.dll", "nvwgf2um.dll", "nvd3dumx.dll", "nvd3dum.dll", "nvoglv64.dll", "nvoglv32.dll",
        "nvgpucomp64.dll", "nvgpucomp32.dll", "nvldumdx.dll", "nvldumd.dll",
    ];

    /// <summary>DXGI's device removed, hung, reset and driver internal error codes, raised by games that stop on a lost device.</summary>
    public static readonly IReadOnlyList<uint> DeviceLostCodes = [0x887A0005, 0x887A0006, 0x887A0007, 0x887A0020];

    /// <summary>
    /// Windows' graphics stop codes: VIDEO_TDR_FAILURE (0x116), VIDEO_TDR_TIMEOUT_DETECTED (0x117), VIDEO_SCHEDULER_INTERNAL_ERROR
    /// (0x119), VIDEO_MEMORY_MANAGEMENT_INTERNAL (0x10E), VIDEO_DXGKRNL_FATAL_ERROR (0x113) and VIDEO_ENGINE_TIMEOUT_DETECTED (0x141).
    /// </summary>
    public static readonly IReadOnlyDictionary<uint, string> VideoStopCodes = new Dictionary<uint, string>
    {
        [0x116] = "VIDEO_TDR_FAILURE",
        [0x117] = "VIDEO_TDR_TIMEOUT_DETECTED",
        [0x119] = "VIDEO_SCHEDULER_INTERNAL_ERROR",
        [0x10E] = "VIDEO_MEMORY_MANAGEMENT_INTERNAL",
        [0x113] = "VIDEO_DXGKRNL_FATAL_ERROR",
        [0x141] = "VIDEO_ENGINE_TIMEOUT_DETECTED",
    };

    /// <summary>
    /// Windows' Display 4101 ("Display driver %1 stopped responding and has successfully recovered") names the driver in
    /// its first value: "nvlddmkm" for NVIDIA's. Another one (a processor's built-in graphics: "amdkmdag", "igfx") isn't
    /// the NVIDIA card's reset. An empty value counts, to be safe.
    /// </summary>
    public static bool IsNvidiaDriver(string? driver) =>
        string.IsNullOrWhiteSpace(driver)
        || driver.Contains("nvlddmkm", StringComparison.OrdinalIgnoreCase)
        || driver.Contains("nvidia", StringComparison.OrdinalIgnoreCase);

    public static bool IsDriverModule(string? module) =>
        module is { Length: > 0 } && DriverModules.Contains(FileName(module), StringComparer.OrdinalIgnoreCase);

    /// <summary>The file name of a module path Windows wrote ("C:\Windows\…\nvwgf2umx.dll"), on any system.</summary>
    private static string FileName(string module)
    {
        string trimmed = module.Trim();
        int slash = trimmed.LastIndexOfAny(['\\', '/']);
        return slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
    }

    /// <summary>
    /// Whose fault <paramref name="fault"/> was. <paramref name="driverResets"/> are the times of driver resets
    /// already seen (a game crash next to one is that reset, not a second fault).
    /// </summary>
    public static FaultJudgement Judge(FaultEvent fault, IEnumerable<DateTimeOffset>? driverResets = null)
    {
        ArgumentNullException.ThrowIfNull(fault);
        switch (fault.Source)
        {
            case FaultSource.DriverReset:
                return new(FaultVerdict.Card, fault.Program is { Length: > 0 } p
                    ? $"The graphics driver stopped responding in {p}"
                    : "The graphics driver stopped responding");

            case FaultSource.ProgramCrash:
            {
                string program = fault.Program is { Length: > 0 } name ? name : "A program";
                if (!fault.IsGame)
                {
                    return new(FaultVerdict.NotTheCard, $"{program} crashed", "it isn't a game in your library");
                }

                if (IsDriverModule(fault.Module))
                {
                    return new(FaultVerdict.Card, $"{program} crashed inside NVIDIA's graphics driver ({FileName(fault.Module!)})");
                }

                if (fault.ExceptionCode is uint code && DeviceLostCodes.Contains(code))
                {
                    return new(FaultVerdict.Card, $"{program} lost its graphics device ({Hex(code)})");
                }

                if (driverResets?.Any(r => (fault.At - r).Duration() <= CrashNearReset) == true)
                {
                    return new(FaultVerdict.Card, $"{program} crashed with a driver reset");
                }

                string where = fault.Module is { Length: > 0 } m ? $" in {FileName(m)}" : "";
                return new(FaultVerdict.NotTheCard, $"{program} crashed{where}", "outside NVIDIA's graphics driver, with no driver reset");
            }

            default:
            {
                if (fault.StopCode is uint stop && VideoStopCodes.TryGetValue(stop, out string? video))
                {
                    return new(FaultVerdict.Card, $"Windows stopped with a graphics error ({video})");
                }

                if (fault.StopCode is uint other && other != 0)
                {
                    return new(FaultVerdict.NotTheCard, $"Windows stopped with stop code {Hex(other)}", "not one of its graphics stop codes");
                }

                return fault.DuringLoad
                    ? new(FaultVerdict.Card, fault.Program is { Length: > 0 } running
                        ? $"The PC restarted unexpectedly while {running} was running"
                        : "The PC restarted unexpectedly during a test")
                    : new(FaultVerdict.NotTheCard, "The PC restarted unexpectedly", "no game or test was running");
            }
        }
    }

    /// <summary>Whether a driver reset at <paramref name="at"/> is one already counted (its events arrive together).</summary>
    public static bool SameReset(DateTimeOffset at, DateTimeOffset? last) => last is { } l && (at - l).Duration() <= SameFault;

    private static string Hex(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
}
