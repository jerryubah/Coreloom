namespace Coreloom.Core.Tuning;

public enum TuningScanKind
{
    /// <summary>Higher clocks: the core offset raised until a test fails, then the memory offset.</summary>
    Overclock,

    /// <summary>The same clocks at a lower voltage: the clock capped where the card runs at stock, the curve raised under it.</summary>
    Undervolt,
}

public enum TuningScanPhase
{
    /// <summary>The undervolt's first test at stock, to learn the clock the card holds under load.</summary>
    Baseline,

    Core,

    Memory,

    /// <summary>The result tested once more, longer.</summary>
    Confirm,

    Done,
}

/// <summary>Where an automatic overclock or undervolt is: the tuning under test, the last one that passed, and how it ended.</summary>
public sealed record TuningScanState
{
    public TuningScanKind Kind { get; init; }

    public TuningScanPhase Phase { get; init; }

    public GpuTune Testing { get; init; } = GpuTune.Stock;

    public GpuTune LastGood { get; init; } = GpuTune.Stock;

    /// <summary>The best work rate a memory step reached (a faster memory clock that does less work is erroring and retrying).</summary>
    public double BestWork { get; init; }

    public int Steps { get; init; }

    public int ConfirmTries { get; init; }

    /// <summary>How it ended, in a sentence, once <see cref="Phase"/> is Done.</summary>
    public string? Outcome { get; init; }

    /// <summary>The tuning it found (stock when nothing held).</summary>
    public GpuTune Result => Phase == TuningScanPhase.Done ? Testing : LastGood;
}

/// <summary>
/// The automatic overclock and undervolt (since 1.9.6), as a sequence of tests: each step applies a tuning, the caller
/// runs Coreloom's graphics stress test on it (calculations checked against the card's first answers, the driver
/// watched for resets) and reports whether it passed. The overclock raises the core offset 30 MHz at a time, then the
/// memory offset 250 MHz at a time (stopping too when the memory does less work, which is it correcting its own
/// errors); the undervolt learns the clock the card holds at stock and raises the curve under that clock 30 MHz at a
/// time, which lowers the voltage it needs. Where a step fails, the result is the last step that passed less a safety
/// step, confirmed with a longer test. If the PC crashes during a test, the next start ends the scan the same way.
/// </summary>
public static class TuningScan
{
    public const int CoreStep = 30;
    public const int MemoryStep = 250;
    public const int CoreScanMax = 300;
    public const int MemoryScanMax = 2000;
    public const int StepSeconds = 25;
    public const int ConfirmSeconds = 60;

    /// <summary>The first test: the overclock's first core step (with the highest power limit allowed), or the undervolt's baseline at stock.</summary>
    public static TuningScanState Start(TuningScanKind kind, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (kind == TuningScanKind.Undervolt)
        {
            return new TuningScanState { Kind = kind, Phase = TuningScanPhase.Baseline, Testing = GpuTune.Stock, LastGood = GpuTune.Stock };
        }

        var start = limits.Clamp(new GpuTune { PowerPercent = limits.PowerMaxPercent });
        return new TuningScanState { Kind = kind, Phase = TuningScanPhase.Core, LastGood = start, Testing = limits.Clamp(start with { CoreOffsetMHz = CoreStep }) };
    }

    /// <summary>
    /// The next test after <see cref="TuningScanState.Testing"/> passed or failed; <paramref name="work"/> is the work
    /// rate it reached, <paramref name="clockMHz"/> the core clock it held (the undervolt's baseline uses it).
    /// </summary>
    public static TuningScanState Next(TuningScanState state, bool passed, double work, int clockMHz, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(limits);
        var next = state with { Steps = state.Steps + 1 };
        switch (state.Phase)
        {
            case TuningScanPhase.Baseline:
            {
                if (!passed || clockMHz <= 0)
                {
                    return Done(next, GpuTune.Stock, passed ? "Coreloom couldn't read the clock the card holds under load, so it can't undervolt it." : "The card didn't pass the test at its own settings, so Coreloom left it at stock.");
                }

                int cap = clockMHz / GpuTuneLimits.CoreStep * GpuTuneLimits.CoreStep;
                var good = limits.Clamp(new GpuTune { MaxClockMHz = cap });
                return next with { Phase = TuningScanPhase.Core, LastGood = good, Testing = limits.Clamp(good with { CoreOffsetMHz = CoreStep }) };
            }

            case TuningScanPhase.Core:
            {
                int ceiling = Math.Min(Math.Min(limits.CoreMax, GpuTuneLimits.HardCoreMax), CoreScanMax);
                if (passed)
                {
                    var good = state.Testing;
                    if (good.CoreOffsetMHz + CoreStep > ceiling)
                    {
                        return AfterCore(next with { LastGood = good }, good, limits, "reached the most Coreloom tries");
                    }

                    return next with { LastGood = good, Testing = limits.Clamp(good with { CoreOffsetMHz = good.CoreOffsetMHz + CoreStep }) };
                }

                // A safety step under the last one that passed.
                var kept = state.LastGood with { CoreOffsetMHz = Math.Max(0, state.LastGood.CoreOffsetMHz - GpuTuneLimits.CoreStep) };
                return AfterCore(next with { LastGood = kept }, kept, limits, $"failed at {GpuTune.Signed(state.Testing.CoreOffsetMHz)} MHz");
            }

            case TuningScanPhase.Memory:
            {
                int ceiling = Math.Min(Math.Min(limits.MemoryMax, GpuTuneLimits.HardMemoryMax), MemoryScanMax);
                bool slower = state.BestWork > 0 && work < state.BestWork * 0.99;
                if (passed && !slower)
                {
                    var good = state.Testing;
                    var withBest = next with { LastGood = good, BestWork = Math.Max(state.BestWork, work) };
                    if (good.MemoryOffsetMHz + MemoryStep > ceiling)
                    {
                        return Confirm(withBest, good);
                    }

                    return withBest with { Testing = limits.Clamp(good with { MemoryOffsetMHz = good.MemoryOffsetMHz + MemoryStep }) };
                }

                // Failed, or did less work (the memory correcting its own errors): back to a step under the last good one.
                var kept = state.LastGood with { MemoryOffsetMHz = Math.Max(0, state.LastGood.MemoryOffsetMHz - (slower && passed ? 0 : MemoryStep)) };
                return Confirm(next with { LastGood = kept }, kept);
            }

            case TuningScanPhase.Confirm:
            {
                if (passed)
                {
                    var result = Meaningful(state.Testing);
                    return Done(next, result, Found(state.Kind, result));
                }

                if (state.ConfirmTries >= 2)
                {
                    return Done(next, GpuTune.Stock, "The result didn't hold in the longer test three times, so Coreloom left the card at stock.");
                }

                var back = state.Testing with
                {
                    CoreOffsetMHz = Math.Max(0, state.Testing.CoreOffsetMHz - CoreStep),
                    MemoryOffsetMHz = Math.Max(0, state.Testing.MemoryOffsetMHz - MemoryStep),
                };
                return next with { Testing = back, LastGood = back, ConfirmTries = state.ConfirmTries + 1 };
            }

            default:
                return state;
        }
    }

    /// <summary>The PC crashed (or Coreloom was ended) while <see cref="TuningScanState.Testing"/> was under test: the scan ends as if it failed.</summary>
    public static TuningScanState AfterCrash(TuningScanState state, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Phase == TuningScanPhase.Done)
        {
            return state;
        }

        var failed = Next(state, passed: false, 0, 0, limits);
        // No more tests after a crash: what was kept stands (one more safety step for a result never confirmed).
        var result = failed.Phase == TuningScanPhase.Done ? failed.Testing : failed.LastGood with
        {
            CoreOffsetMHz = Math.Max(0, failed.LastGood.CoreOffsetMHz - GpuTuneLimits.CoreStep),
        };
        result = Meaningful(limits.Clamp(result));
        return Done(failed, result,
            $"The PC stopped during the test at {state.Testing.Describe()}, so the scan ended there. Coreloom kept {(result.IsStock ? "the card at stock" : result.Describe())}, a safety step under the last test that passed.");
    }

    private static TuningScanState AfterCore(TuningScanState state, GpuTune kept, GpuTuneLimits limits, string why)
    {
        if (state.Kind == TuningScanKind.Overclock && limits.CanOffsetMemory)
        {
            return state with { Phase = TuningScanPhase.Memory, LastGood = kept, BestWork = 0, Testing = limits.Clamp(kept with { MemoryOffsetMHz = MemoryStep }) };
        }

        _ = why;
        return Confirm(state, kept);
    }

    /// <summary>Stock when nothing was raised (a cap or a power limit alone isn't what the scan was for).</summary>
    private static GpuTune Meaningful(GpuTune tune) => tune.CoreOffsetMHz <= 0 && tune.MemoryOffsetMHz <= 0 ? GpuTune.Stock : tune;

    private static TuningScanState Confirm(TuningScanState state, GpuTune tune) =>
        state with { Phase = TuningScanPhase.Confirm, Testing = tune, LastGood = tune };

    private static TuningScanState Done(TuningScanState state, GpuTune result, string outcome) =>
        state with { Phase = TuningScanPhase.Done, Testing = result, LastGood = result, Outcome = outcome };

    private static string Found(TuningScanKind kind, GpuTune tune) => tune.IsStock
        ? "The card didn't hold any step above its own settings, so Coreloom left it at stock."
        : kind == TuningScanKind.Undervolt
            ? $"Your card holds {tune.MaxClockMHz:N0} MHz with the curve raised {tune.CoreOffsetMHz} MHz: the same clock at a lower voltage."
            : $"Your card holds {tune.Describe()}.";
}
