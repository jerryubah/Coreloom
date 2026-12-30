namespace Coreloom.Core.Tuning;

/// <summary>What a search aims for besides the score (since 2.0.2): the four presets, each reaching the same target its own way.</summary>
public enum TuningGoal
{
    /// <summary>Only the long stability test of a tuning already chosen.</summary>
    None,

    /// <summary>The least power that reaches the target.</summary>
    Quiet,

    /// <summary>The target at a lower power limit, with gentle offsets.</summary>
    Efficient,

    /// <summary>The smallest overclock that reaches the target at the card's own power limit (2.0.0's Find settings).</summary>
    Balanced,

    /// <summary>The most the card holds: the target is the least it should score.</summary>
    Performance,
}

/// <summary>A preset of the page: its goal, its name and what it does in a line.</summary>
public sealed record TuningGoalInfo(TuningGoal Goal, string Id, string Name, string Promise)
{
    public bool IsUndervolt => Goal is TuningGoal.Quiet or TuningGoal.Efficient;
}

/// <summary>
/// How a goal is searched for on a card: the power limit it starts at and the most it may use (percent of the card's
/// default), and how far its offsets go.
/// </summary>
public sealed record TuningGoalPlan(TuningGoal Goal, int PowerStart, int PowerCeiling, int CoreCeiling, int MemoryCeiling, bool CapsClock);

/// <summary>
/// The presets (since 2.0.2). Up to 2.0.1 they were fixed values commonly reported for each card, which said nothing
/// about the score. Now every preset is found on the user's own card with the score target as its goal: the undervolts
/// start from a lower power limit with the clock capped at the highest one the card used at stock, raise the offsets
/// (the same clocks at a lower voltage) until the score is back up to the target, and allow a little more power only
/// when the offsets have nothing left to give. What's commonly reported for the card only says how far to go.
/// </summary>
public static class TuningGoals
{
    /// <summary>An undervolt that runs out of offsets gets this much more power (percent of the card's default) and carries on.</summary>
    public const int PowerStep = 5;

    /// <summary>And this much more clock.</summary>
    public const int CapStep = 45;

    public static TuningGoalInfo Quiet { get; } = new(TuningGoal.Quiet, "quiet", "Quiet undervolt", "Your target on as little power as your card needs: the coolest and quietest.");

    public static TuningGoalInfo Efficient { get; } = new(TuningGoal.Efficient, "undervolt", "Efficient undervolt", "Your target with less power and heat, further from your card's limits.");

    public static TuningGoalInfo Balanced { get; } = new(TuningGoal.Balanced, "overclock", "Balanced overclock", "Your target with the smallest overclock, at your card's own power limit.");

    public static TuningGoalInfo Performance { get; } = new(TuningGoal.Performance, "performance", "Performance overclock", "Past your target, to the highest score your card holds in a long test.");

    public static IReadOnlyList<TuningGoalInfo> All { get; } = [Quiet, Efficient, Balanced, Performance];

    public static TuningGoalInfo? Info(TuningGoal goal) => All.FirstOrDefault(g => g.Goal == goal);

    public static bool IsUndervolt(TuningGoal goal) => goal is TuningGoal.Quiet or TuningGoal.Efficient;

    /// <summary>Why a goal can't be searched for on this card, or null when it can.</summary>
    public static string? Unavailable(TuningGoal goal, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return IsUndervolt(goal) && (!limits.CanSetPower || limits.PowerMinPercent > 95)
            ? "The driver doesn't let Coreloom lower this card's power limit."
            : !limits.CanOffsetCore && !limits.CanOffsetMemory
                ? "The driver doesn't let Coreloom change this card's clocks."
                : null;
    }

    public static TuningGoalPlan Plan(TuningGoal goal, string? gpuName, GpuTuneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        var family = TuningPresets.Identify(gpuName);
        int coreMost = Math.Max(0, Math.Min(ScoreSearch.CoreCeiling, Math.Min(limits.CoreMax, GpuTuneLimits.HardCoreMax)));
        int memoryMost = Math.Max(0, Math.Min(ScoreSearch.MemoryCeiling, Math.Min(limits.MemoryMax, GpuTuneLimits.HardMemoryMax)));
        int powerMost = limits.CanSetPower ? Math.Max(100, limits.PowerMaxPercent) : 100;
        int undervolt = family?.UndervoltOffset ?? 150;
        TuningGoalPlan Undervolt(int start, int ceiling, int core, int memory)
        {
            int from = limits.CanSetPower ? Math.Max(start, limits.PowerMinPercent) : 100;
            return new(goal, from, limits.CanSetPower ? Math.Max(from, ceiling) : 100,
                Math.Min(coreMost, core / ScoreSearch.CoreStep * ScoreSearch.CoreStep),
                Math.Min(memoryMost, memory / ScoreSearch.MemoryStep * ScoreSearch.MemoryStep), limits.CanCapClock);
        }

        return goal switch
        {
            // As far as undervolts of this card are commonly reported to hold.
            TuningGoal.Quiet => Undervolt(70, 90, undervolt, family?.MaxMemory ?? 1500),
            // Two thirds of that, so there's room left before the card's limit.
            TuningGoal.Efficient => Undervolt(85, 95, undervolt * 2 / 3, family?.OcMemory ?? 750),
            TuningGoal.Performance => new(goal, powerMost, powerMost, coreMost, memoryMost, false),
            _ => new(goal, 100, powerMost, coreMost, memoryMost, false),
        };
    }
}
