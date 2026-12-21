namespace Coreloom.Core.Tuning;

/// <summary>What a line of the activity log is about (since 2.0.0; older lines have none).</summary>
public enum TuningEventKind
{
    /// <summary>Anything else: applied, a check, a scan's result.</summary>
    Info,

    /// <summary>The stabilizer stepped the tuning back one notch after a fault of the card (it can be undone).</summary>
    StepBack,

    /// <summary>Something went wrong that wasn't the card's tuning: nothing changed.</summary>
    NotTheCard,

    /// <summary>A tuning passed the long stability test.</summary>
    Proven,

    /// <summary>A step back was undone.</summary>
    Undo,
}

/// <summary>One line of the activity log: when, what happened, and what Coreloom changed.</summary>
public sealed record TuningEvent
{
    public DateTimeOffset At { get; init; }

    public string Text { get; init; } = "";

    /// <summary>What the line is about (null in lines saved before 2.0.0).</summary>
    public TuningEventKind? Kind { get; init; }

    /// <summary>A step back's tuning before and after it, so it can be undone.</summary>
    public GpuTune? Before { get; init; }

    public GpuTune? After { get; init; }

    /// <summary>A step back the user undid.</summary>
    public bool Undone { get; init; }
}

/// <summary>
/// The stabilizer (since 1.9.6; rebuilt in 2.0.0): when the graphics card itself fails with the tuning applied (see
/// <see cref="CardFaults"/> for what counts), it steps the tuning back one notch: the core offset by one step of the
/// driver's curve, and the memory offset every other time. Never more than one notch for one fault, never for a crash
/// that wasn't the card's, never upwards; every step is in the activity log and can be undone.
/// </summary>
public static class Stabilizer
{
    /// <summary>One step of the driver's voltage/frequency curve.</summary>
    public const int CoreStepMHz = 15;

    public const int MemoryStepMHz = 100;

    /// <summary>
    /// The tuning one notch back from <paramref name="tune"/>; <paramref name="stepsSoFar"/> counts earlier steps back.
    /// Never higher in anything: with no raised clock left, a raised power limit goes back to 100 %, and a tuning with
    /// nothing raised at all comes back unchanged (there's no overclock in it to blame).
    /// </summary>
    public static GpuTune StepBack(GpuTune tune, int stepsSoFar)
    {
        ArgumentNullException.ThrowIfNull(tune);
        int core = tune.CoreOffsetMHz;
        int memory = tune.MemoryOffsetMHz;
        bool coreLeft = core > 0;
        bool memoryLeft = memory > 0;
        if (!coreLeft && !memoryLeft)
        {
            return tune.PowerPercent > 100 ? tune with { PowerPercent = 100 } : tune;
        }

        if (coreLeft)
        {
            core = Math.Max(0, core - CoreStepMHz);
        }

        if (memoryLeft && (!coreLeft || stepsSoFar % 2 == 1))
        {
            memory = Math.Max(0, memory - MemoryStepMHz);
        }

        return tune with { CoreOffsetMHz = core, MemoryOffsetMHz = memory };
    }
}
