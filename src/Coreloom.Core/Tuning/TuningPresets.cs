namespace Coreloom.Core.Tuning;

public enum TuningPresetKind
{
    /// <summary>The card's own settings.</summary>
    Stock,

    /// <summary>The same clocks (or nearly) at a lower voltage: cooler, quieter, less power.</summary>
    Undervolt,

    /// <summary>Higher clocks.</summary>
    Overclock,

    /// <summary>The user's own (from results they found or tested).</summary>
    Custom,
}

/// <summary>A ready-made tuning for a card, or one the user saved.</summary>
public sealed record TuningPreset(string Id, string Name, TuningPresetKind Kind, string Summary, GpuTune Tune);

/// <summary>A preset the user saved: their own name and values, and where the values came from.</summary>
public sealed record CustomTuningPreset
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];

    public string Name { get; init; } = "My preset";

    public GpuTune Tune { get; init; } = GpuTune.Stock;

    /// <summary>Where the values came from ("a forum thread", "Coreloom's automatic undervolt").</summary>
    public string? Note { get; init; }
}

/// <summary>
/// Ready-made tunings per NVIDIA card (since 1.9.6): starting points from results commonly reported for each model
/// (an undervolt to the card's usual gaming clock at about 0.90–0.95 V on 40 and 50 series cards, 0.85–0.90 V on 30
/// series; overclocks a little under what most samples hold). They are deliberately on the careful side of those
/// results: every card is different, so Coreloom checks a preset with a short stability test when it is applied, and
/// the stabilizer steps it back if a game or the driver ever crashes with it.
/// </summary>
public static class TuningPresets
{
    /// <summary>
    /// One family of cards: how names are recognised, the clock it usually holds in games at stock, and the
    /// undervolt (cap and offset) and overclocks (core and memory offsets) commonly reported as stable.
    /// </summary>
    public sealed record CardFamily(string Name, string[] Matches, int GamingClock, int UndervoltCap, int UndervoltOffset,
        int QuietCap, int OcCore, int OcMemory, int MaxCore, int MaxMemory, string Voltage);

    // Most specific names first ("4070 Ti Super" before "4070 Ti" before "4070"). Core offsets are in the driver's
    // 15 MHz steps, so a preset shows the value the card gets.
    private static readonly CardFamily[] Families =
    [
        new("RTX 5090", ["rtx 5090"], 2800, 2700, 225, 2500, 195, 1000, 300, 2000, "about 0.90 V"),
        new("RTX 5080", ["rtx 5080"], 2850, 2800, 240, 2600, 255, 1500, 375, 2000, "about 0.92 V"),
        new("RTX 5070 Ti", ["rtx 5070 ti"], 2800, 2750, 240, 2550, 255, 1500, 345, 2000, "about 0.92 V"),
        new("RTX 5070", ["rtx 5070"], 2750, 2650, 225, 2500, 225, 1500, 300, 2000, "about 0.92 V"),
        new("RTX 5060 Ti", ["rtx 5060 ti"], 2800, 2700, 225, 2500, 225, 1000, 300, 1500, "about 0.92 V"),
        new("RTX 5060", ["rtx 5060"], 2750, 2650, 210, 2450, 210, 1000, 285, 1500, "about 0.92 V"),
        new("RTX 4090", ["rtx 4090"], 2750, 2700, 180, 2500, 150, 1000, 210, 1500, "about 0.95 V"),
        new("RTX 4080", ["rtx 4080"], 2790, 2700, 165, 2550, 150, 1000, 210, 1500, "about 0.95 V"),
        new("RTX 4070 Ti", ["rtx 4070 ti"], 2780, 2700, 165, 2550, 150, 1000, 210, 1400, "about 0.95 V"),
        new("RTX 4070", ["rtx 4070"], 2760, 2650, 150, 2500, 150, 1000, 195, 1300, "about 0.95 V"),
        new("RTX 4060", ["rtx 4060"], 2800, 2700, 150, 2550, 150, 1000, 195, 1250, "about 0.95 V"),
        new("RTX 3090", ["rtx 3090"], 1950, 1850, 150, 1750, 90, 500, 135, 800, "about 0.875 V"),
        new("RTX 3080", ["rtx 3080"], 1950, 1850, 150, 1750, 90, 600, 135, 900, "about 0.875 V"),
        new("RTX 3070", ["rtx 3070"], 1950, 1890, 150, 1800, 120, 800, 165, 1000, "about 0.90 V"),
        new("RTX 3060", ["rtx 3060"], 1950, 1890, 150, 1800, 120, 1000, 165, 1250, "about 0.90 V"),
        new("RTX 3050", ["rtx 3050"], 1900, 1845, 120, 1750, 90, 800, 135, 1000, "about 0.90 V"),
        new("RTX 20 series", ["rtx 2080", "rtx 2070", "rtx 2060", "titan rtx"], 1900, 1845, 120, 1750, 90, 600, 135, 800, "about 0.90 V"),
        new("GTX 16 series", ["gtx 1660", "gtx 1650"], 1900, 1845, 105, 1750, 90, 500, 135, 750, "about 0.90 V"),
    ];

    /// <summary>The family a card belongs to ("NVIDIA GeForce RTX 4070 Ti SUPER" → RTX 4070 Ti), or null.</summary>
    public static CardFamily? Identify(string? gpuName)
    {
        if (string.IsNullOrWhiteSpace(gpuName))
        {
            return null;
        }

        string name = " " + gpuName.ToLowerInvariant().Replace("geforce", " ", StringComparison.Ordinal) + " ";
        if (name.Contains("laptop", StringComparison.Ordinal) || name.Contains("mobile", StringComparison.Ordinal) || name.Contains("max-q", StringComparison.Ordinal))
        {
            return null; // laptop chips share desktop names but not their clocks, power or cooling
        }

        name = System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ");
        foreach (var family in Families)
        {
            foreach (string match in family.Matches)
            {
                int at = name.IndexOf(match, StringComparison.Ordinal);
                if (at < 0)
                {
                    continue;
                }

                // "rtx 4070" mustn't take a "rtx 4070 ti": a family without "ti" in its name skips a Ti.
                string rest = name[(at + match.Length)..];
                if (!match.EndsWith(" ti", StringComparison.Ordinal) && rest.StartsWith(" ti", StringComparison.Ordinal)
                    && Families.Any(f => f.Matches.Contains(match + " ti")))
                {
                    continue;
                }

                if (char.IsDigit(rest.FirstOrDefault()))
                {
                    continue; // "rtx 50900"
                }

                return family;
            }
        }

        return null;
    }

    /// <summary>The presets for a card: stock, two undervolts and two overclocks (empty for a card Coreloom doesn't know).</summary>
    public static IReadOnlyList<TuningPreset> For(string? gpuName)
    {
        if (Identify(gpuName) is not { } f)
        {
            return [];
        }

        return
        [
            new("stock", "Stock", TuningPresetKind.Stock, "The card's own clocks, voltage and power limit.", GpuTune.Stock),
            new("undervolt", "Efficient undervolt", TuningPresetKind.Undervolt,
                $"Holds {f.UndervoltCap:N0} MHz at {f.Voltage} instead of the full boost voltage: about the same frame rate, noticeably less heat and power.",
                new GpuTune { CoreOffsetMHz = f.UndervoltOffset, MaxClockMHz = f.UndervoltCap }),
            new("quiet", "Quiet undervolt", TuningPresetKind.Undervolt,
                $"Caps the core at {f.QuietCap:N0} MHz with the same lower voltage and 85 % power: a few percent slower, much cooler and quieter.",
                new GpuTune { CoreOffsetMHz = f.UndervoltOffset, MaxClockMHz = f.QuietCap, PowerPercent = 85 }),
            new("overclock", "Balanced overclock", TuningPresetKind.Overclock,
                $"+{f.OcCore} MHz core and +{f.OcMemory:N0} MHz memory, which most {f.Name} cards hold.",
                new GpuTune { CoreOffsetMHz = f.OcCore, MemoryOffsetMHz = f.OcMemory }),
            new("performance", "Performance overclock", TuningPresetKind.Overclock,
                $"+{f.MaxCore} MHz core, +{f.MaxMemory:N0} MHz memory and the highest power limit the card's firmware allows: the most speed, more heat.",
                new GpuTune { CoreOffsetMHz = f.MaxCore, MemoryOffsetMHz = f.MaxMemory, PowerPercent = 999 }),
        ];
    }
}
