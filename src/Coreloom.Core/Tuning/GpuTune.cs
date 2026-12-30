using System.Globalization;

namespace Coreloom.Core.Tuning;

/// <summary>
/// A graphics card tuning (since 1.9.6), in the units overclocking guides use: the core clock offset (MHz, the whole
/// voltage/frequency curve shifted up or down), the memory clock offset (MHz as MSI Afterburner shows it, half of
/// NVIDIA's "effective" figure), the power limit (% of the card's default) and an optional cap on the core clock (MHz,
/// 0 = none). A positive offset with a cap is an undervolt: the card reaches the capped clock at a lower voltage and
/// stays there. Coreloom never sets a voltage: the card's firmware keeps choosing it from its own curve.
/// </summary>
public sealed record GpuTune
{
    public int CoreOffsetMHz { get; init; }

    public int MemoryOffsetMHz { get; init; }

    public int PowerPercent { get; init; } = 100;

    public int MaxClockMHz { get; init; }

    public static GpuTune Stock { get; } = new();

    public bool IsStock => CoreOffsetMHz == 0 && MemoryOffsetMHz == 0 && PowerPercent == 100 && MaxClockMHz == 0;

    /// <summary>An undervolt (a cap on the clock with the curve raised under it) rather than an overclock.</summary>
    public bool IsUndervolt => MaxClockMHz > 0;

    /// <summary>"+180 MHz core, +1,000 MHz memory, 90 % power and a 2,700 MHz cap", or "Stock".</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (CoreOffsetMHz != 0)
        {
            parts.Add($"{Signed(CoreOffsetMHz)} MHz core");
        }

        if (MemoryOffsetMHz != 0)
        {
            parts.Add($"{Signed(MemoryOffsetMHz)} MHz memory");
        }

        if (PowerPercent != 100)
        {
            parts.Add($"{PowerPercent} % power");
        }

        if (MaxClockMHz > 0)
        {
            parts.Add($"a {MaxClockMHz.ToString("N0", CultureInfo.InvariantCulture)} MHz cap");
        }

        return parts.Count switch
        {
            0 => "Stock",
            1 => parts[0],
            _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}",
        };
    }

    /// <summary>The same as short as it reads, for a search's steps: "+180 core, +1,000 memory, 90 % power" (the cap goes with the power).</summary>
    public string Brief()
    {
        var parts = new List<string>();
        if (CoreOffsetMHz != 0)
        {
            parts.Add($"{Signed(CoreOffsetMHz)} core");
        }

        if (MemoryOffsetMHz != 0)
        {
            parts.Add($"{Signed(MemoryOffsetMHz)} memory");
        }

        if (PowerPercent != 100)
        {
            parts.Add($"{PowerPercent} % power");
        }

        return parts.Count > 0 ? string.Join(", ", parts) : MaxClockMHz > 0 ? Describe() : "Stock";
    }

    public static string Signed(int value) => (value > 0 ? "+" : value < 0 ? "−" : "") + Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture);
}

/// <summary>
/// What the card allows (from its driver) and what Coreloom allows on top: the driver's ranges for the offsets and the
/// power limit come from the card's own firmware, so a value inside them can't overstep what the card was built for;
/// Coreloom narrows the offsets further (<see cref="HardCoreMax"/>, <see cref="HardMemoryMax"/>) because offsets past
/// those are never stable and only invite crashes.
/// </summary>
public sealed record GpuTuneLimits
{
    /// <summary>Coreloom's own ceiling on the core offset, whatever the driver allows.</summary>
    public const int HardCoreMax = 500;

    /// <summary>Coreloom's own ceiling on the memory offset (Afterburner's units), whatever the driver allows.</summary>
    public const int HardMemoryMax = 3000;

    /// <summary>The driver works in 15 MHz steps on the core curve.</summary>
    public const int CoreStep = 15;

    public bool CanOffsetCore { get; init; }

    public bool CanOffsetMemory { get; init; }

    public bool CanSetPower { get; init; }

    public bool CanCapClock { get; init; }

    public int CoreMin { get; init; } = -300;

    public int CoreMax { get; init; } = 300;

    public int MemoryMin { get; init; } = -1000;

    public int MemoryMax { get; init; } = 1500;

    public int PowerMinPercent { get; init; } = 50;

    public int PowerMaxPercent { get; init; } = 100;

    /// <summary>The card's default power limit (W), for showing the percentage as watts.</summary>
    public double DefaultPowerWatts { get; init; }

    public int ClockCapMin { get; init; } = 900;

    public int ClockCapMax { get; init; } = 3300;

    /// <summary>Fans the driver lets Coreloom set (0 = none: laptops, some blower cards).</summary>
    public int Fans { get; init; }

    public int FanMinPercent { get; init; } = 30;

    public int FanMaxPercent { get; init; } = 100;

    public bool CanTune => CanOffsetCore || CanOffsetMemory || CanSetPower || CanCapClock;

    /// <summary>A tuning brought inside what the card and Coreloom allow (offsets in 15 MHz core steps).</summary>
    public GpuTune Clamp(GpuTune tune)
    {
        ArgumentNullException.ThrowIfNull(tune);
        int coreMax = Math.Min(CoreMax, HardCoreMax);
        int memoryMax = Math.Min(MemoryMax, HardMemoryMax);
        int core = CanOffsetCore ? Math.Clamp(tune.CoreOffsetMHz, Math.Max(CoreMin, -HardCoreMax), Math.Max(0, coreMax)) : 0;
        core = (int)Math.Round(core / (double)CoreStep, MidpointRounding.ToZero) * CoreStep;
        int memory = CanOffsetMemory ? Math.Clamp(tune.MemoryOffsetMHz, Math.Max(MemoryMin, -HardMemoryMax), Math.Max(0, memoryMax)) : 0;
        int power = CanSetPower ? Math.Clamp(tune.PowerPercent, PowerMinPercent, Math.Max(PowerMinPercent, PowerMaxPercent)) : 100;
        int cap = CanCapClock && tune.MaxClockMHz > 0 ? Math.Clamp(tune.MaxClockMHz, ClockCapMin, ClockCapMax) : 0;
        return new GpuTune { CoreOffsetMHz = core, MemoryOffsetMHz = memory, PowerPercent = power, MaxClockMHz = cap };
    }
}
