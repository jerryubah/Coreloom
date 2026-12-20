namespace Coreloom.Core.Settings;

/// <summary>
/// What Coreloom 1.9.6–1.9.8 saved for Overclocking &amp; Undervolting, which 1.9.9 removed. Only the parts that say
/// whether the graphics card may still be tuned are read: the driver keeps clock offsets, a clock cap and a power
/// limit until Windows restarts, so the first 1.9.9 start puts the card back to stock once (see
/// <see cref="NeedsStockReset"/>) and then drops this section from the settings file.
/// </summary>
public sealed class RetiredTuning
{
    /// <summary>The tuning 1.9.6–1.9.8 applied (null or all zero/100 % = stock).</summary>
    public RetiredGpuTune? Applied { get; set; }

    /// <summary>1.9.6–1.9.8 drove the card's fans from its own curve.</summary>
    public bool FanCurveEnabled { get; set; }

    /// <summary>True when the card may still carry a tuning or a fan curve from 1.9.6–1.9.8.</summary>
    public bool NeedsStockReset => Applied is { IsStock: false } || FanCurveEnabled;
}

/// <summary>The saved shape of 1.9.6–1.9.8's tuning (MHz offsets, power limit in % of the card's default, clock cap).</summary>
public sealed class RetiredGpuTune
{
    public int CoreOffsetMHz { get; set; }

    public int MemoryOffsetMHz { get; set; }

    public int PowerPercent { get; set; } = 100;

    public int MaxClockMHz { get; set; }

    public bool IsStock => CoreOffsetMHz == 0 && MemoryOffsetMHz == 0 && PowerPercent == 100 && MaxClockMHz == 0;

    /// <summary>"+300 MHz core · +2,000 MHz memory", for the log.</summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (CoreOffsetMHz != 0)
        {
            parts.Add($"{CoreOffsetMHz:+#;-#} MHz core");
        }

        if (MaxClockMHz > 0)
        {
            parts.Add($"capped at {MaxClockMHz} MHz");
        }

        if (MemoryOffsetMHz != 0)
        {
            parts.Add($"{MemoryOffsetMHz:+#;-#} MHz memory");
        }

        if (PowerPercent != 100)
        {
            parts.Add($"{PowerPercent} % power");
        }

        return parts.Count == 0 ? "stock" : string.Join(" · ", parts);
    }
}
