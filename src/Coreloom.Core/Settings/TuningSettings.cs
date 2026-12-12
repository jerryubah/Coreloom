using Coreloom.Core.Tuning;

namespace Coreloom.Core.Settings;

/// <summary>
/// Overclocking and undervolting on the Gaming page (since 1.9.6): the tuning Coreloom applies to the graphics card,
/// the user's own presets, the fan curve, the stabilizer's history, and the marks that let Coreloom find a crash at
/// the next start (a scan under way, a tuning applied without a clean exit).
/// </summary>
public sealed class TuningSettings
{
    /// <summary>The tuning applied (stock = Coreloom leaves the card alone).</summary>
    public GpuTune Applied { get; set; } = GpuTune.Stock;

    /// <summary>What the applied tuning is called on the page ("Efficient undervolt", "Automatic undervolt", a preset's name).</summary>
    public string? AppliedName { get; set; }

    /// <summary>The card the tuning was made for: another card (a new one, or one swapped in) isn't tuned with it.</summary>
    public string? Card { get; set; }

    /// <summary>Apply the tuning again when Coreloom starts (unless the PC crashed with it).</summary>
    public bool ApplyAtStartup { get; set; } = true;

    /// <summary>Step the tuning back after a driver reset, a PC crash or repeated game crashes.</summary>
    public bool Stabilizer { get; set; } = true;

    public bool FanCurveEnabled { get; set; }

    public List<FanPoint> FanCurve { get; set; } = [.. FanCurves.Default];

    public List<CustomTuningPreset> CustomPresets { get; set; } = [];

    /// <summary>What the stabilizer and the scans did, newest first.</summary>
    public List<TuningEvent> History { get; set; } = [];

    /// <summary>Game crashes with the applied tuning (the stabilizer steps back from the second).</summary>
    public int GameCrashes { get; set; }

    /// <summary>Times the stabilizer stepped this tuning back.</summary>
    public int StepsBack { get; set; }

    /// <summary>An automatic overclock or undervolt under way (still set at the next start: the PC crashed during it).</summary>
    public TuningScanState? Scan { get; set; }

    /// <summary>A tuning was applied and Coreloom hasn't closed cleanly since (with an unexpected restart, it isn't applied again by itself).</summary>
    public bool AppliedSinceCleanExit { get; set; }

    /// <summary>When the applied tuning was applied (crashes before it aren't its doing).</summary>
    public DateTimeOffset? AppliedAt { get; set; }

    /// <summary>The last driver-reset event Coreloom acted on (so one isn't counted twice).</summary>
    public DateTimeOffset? LastDriverReset { get; set; }

    public void AddEvent(DateTimeOffset at, string text)
    {
        History.Insert(0, new TuningEvent { At = at, Text = text });
        if (History.Count > 40)
        {
            History.RemoveRange(40, History.Count - 40);
        }
    }

    internal void Normalize()
    {
        Applied ??= GpuTune.Stock;
        FanCurve = FanCurves.Normalize(FanCurve);
        CustomPresets = [.. (CustomPresets ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name)).Take(30)];
        History = [.. (History ?? []).Where(e => e is not null).Take(40)];
        GameCrashes = Math.Max(0, GameCrashes);
        StepsBack = Math.Max(0, StepsBack);
    }
}
