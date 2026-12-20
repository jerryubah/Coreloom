using System.Text.RegularExpressions;

namespace Coreloom.Core.Health;

/// <summary>The processor's cooler, as chosen on the Processor page (since 1.9.9).</summary>
public enum CoolerKind
{
    /// <summary>Coreloom decides: a liquid cooler when a pump has run or a coolant temperature is reported, else it doesn't say.</summary>
    Automatic,

    /// <summary>A heatsink with one or more fans on the CPU fan headers.</summary>
    Air,

    /// <summary>An all-in-one or custom liquid cooler: a pump and radiator fans.</summary>
    Liquid,
}

/// <summary>What the board reports for the processor's cooler, for one frame.</summary>
/// <param name="FanRpm">The fastest fan on a header named for the CPU (radiator fans on a liquid cooler), or null.</param>
/// <param name="PumpRpm">The fastest pump header that has run since Coreloom started (0 when it has stopped since), or null.</param>
/// <param name="CoolantCelsius">A coolant (water, liquid) temperature, or null.</param>
/// <param name="FanName">The header the fan reading comes from, e.g. "CPU Fan #1".</param>
public readonly record struct CoolerReading(double? FanRpm, double? PumpRpm, double? CoolantCelsius, string? FanName = null)
{
    public static CoolerReading None { get; } = new(null, null, null);
}

/// <summary>
/// The motherboard's fan headers and temperatures sorted for the processor's cooler (since 1.9.9). Boards name their
/// headers (LibreHardwareMonitor, for an ASRock X870E Nova WiFi: "CPU Fan #1", "CPU Fan #2", "AIO Pump", "Water Pump",
/// "Chassis Fan #1"…): pumps are "pump" headers (AIO_PUMP, W_PUMP), the cooler's fans are the CPU ones (CPU_FAN, CPU_OPT,
/// AIO, radiator). A header with nothing on it reads 0 RPM, so a pump only counts once it has turned.
/// </summary>
/// <remarks>
/// A liquid cooler on one cable (Arctic's Liquid Freezer III "all-in-one" cable, for one) sends a single speed to the
/// CPU fan header: the pump's, by Arctic's account. Coreloom can't tell that from a fan, so <see cref="CoolerKind.Liquid"/>
/// is a choice on the Processor page; <see cref="CoolerKind.Automatic"/> only finds a liquid cooler with a pump header
/// or a coolant sensor, and otherwise speaks of the CPU cooler rather than a fan.
/// </remarks>
public static partial class CpuCooling
{
    public static bool IsPump(string name) => PumpName().IsMatch(name);

    /// <summary>A fan header named for the processor's cooler (pumps are not fans).</summary>
    public static bool IsCoolerFan(string name) => !IsPump(name) && CoolerFanName().IsMatch(name);

    /// <summary>A board temperature that is the coolant's.</summary>
    public static bool IsCoolant(string name) => CoolantName().IsMatch(name);

    /// <summary>The cooler Coreloom speaks of: the choice, or for Automatic what the readings show (Automatic again when they don't say).</summary>
    public static CoolerKind Resolve(CoolerKind chosen, CoolerReading reading) =>
        chosen != CoolerKind.Automatic ? chosen
        : reading.PumpRpm is not null || reading.CoolantCelsius is not null ? CoolerKind.Liquid
        : CoolerKind.Automatic;

    /// <summary>"Liquid cooler", "Air cooler" or "CPU cooler" (not known).</summary>
    public static string Name(CoolerKind kind) => kind switch
    {
        CoolerKind.Liquid => "Liquid cooler",
        CoolerKind.Air => "Air cooler",
        _ => "CPU cooler",
    };

    [GeneratedRegex(@"pump|\bW[_ ]?PUMP|\bWP\b", RegexOptions.IgnoreCase)]
    private static partial Regex PumpName();

    [GeneratedRegex(@"\bCPU|\bAIO\b|Radiator|\bRAD\b", RegexOptions.IgnoreCase)]
    private static partial Regex CoolerFanName();

    [GeneratedRegex(@"\bwater\b|coolant|liquid", RegexOptions.IgnoreCase)]
    private static partial Regex CoolantName();
}
