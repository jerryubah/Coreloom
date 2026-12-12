namespace Coreloom.Core.Tuning;

/// <summary>What went wrong with a tuning applied.</summary>
public enum InstabilityKind
{
    /// <summary>The graphics driver stopped responding and recovered (Windows' "Display" event 4101, or an nvlddmkm error).</summary>
    DriverReset,

    /// <summary>A game closed with a crash code.</summary>
    GameCrash,

    /// <summary>The PC restarted unexpectedly while the tuning was applied.</summary>
    SystemCrash,
}

/// <summary>One line of the stabilizer's history: when, what happened, and what Coreloom changed.</summary>
public sealed record TuningEvent
{
    public DateTimeOffset At { get; init; }

    public string Text { get; init; } = "";
}

/// <summary>
/// The stabilizer (since 1.9.6): when the tuned card crashes, it steps the tuning back to the last point it was stable
/// at, a little below where it crashed, so it doesn't reach that point again. A driver reset or a PC crash steps back
/// at once; game crashes (which have other causes too) after the second one with the same tuning. The core offset goes
/// first (it is what usually gives way), the memory offset every other time; once there is nothing left to give back
/// the card returns to stock.
/// </summary>
public static class Stabilizer
{
    public const int GameCrashesBeforeStepping = 2;
    public const int CoreStepMHz = 15;
    public const int MemoryStepMHz = 100;

    /// <summary>The tuning one step back from <paramref name="tune"/>; <paramref name="stepsSoFar"/> counts earlier steps back.</summary>
    public static GpuTune StepBack(GpuTune tune, InstabilityKind kind, int stepsSoFar)
    {
        ArgumentNullException.ThrowIfNull(tune);
        bool hard = kind is InstabilityKind.DriverReset or InstabilityKind.SystemCrash;
        int coreStep = hard ? CoreStepMHz * 2 : CoreStepMHz;
        int memoryStep = hard ? MemoryStepMHz * 2 : MemoryStepMHz;
        int core = tune.CoreOffsetMHz;
        int memory = tune.MemoryOffsetMHz;
        bool coreLeft = core > 0;
        bool memoryLeft = memory > 0;
        if (!coreLeft && !memoryLeft)
        {
            return GpuTune.Stock; // nothing left to give back: the card's own settings
        }

        if (coreLeft)
        {
            core = Math.Max(0, core - coreStep);
        }

        if (memoryLeft && (!coreLeft || stepsSoFar % 2 == 1))
        {
            memory = Math.Max(0, memory - memoryStep);
        }

        return tune with { CoreOffsetMHz = core, MemoryOffsetMHz = memory };
    }

    /// <summary>Whether this crash steps the tuning back (a game crash only from the second with the same tuning).</summary>
    public static bool Steps(InstabilityKind kind, int gameCrashesWithThisTuning) =>
        kind != InstabilityKind.GameCrash || gameCrashesWithThisTuning >= GameCrashesBeforeStepping;

    public static string Describe(InstabilityKind kind, string? where) => kind switch
    {
        InstabilityKind.DriverReset => where is null ? "The graphics driver stopped responding and recovered" : $"The graphics driver stopped responding in {where}",
        InstabilityKind.GameCrash => $"{where ?? "A game"} crashed",
        _ => "The PC restarted unexpectedly",
    };
}
