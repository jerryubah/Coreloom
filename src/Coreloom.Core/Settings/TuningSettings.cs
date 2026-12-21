using System.Text.Json.Serialization;
using Coreloom.Core.Tuning;

namespace Coreloom.Core.Settings;

/// <summary>
/// Overclocking and undervolting on the Gaming page (1.9.6–1.9.8, back in 2.0.0): the tuning Coreloom applies to the
/// graphics card, the user's own presets, the fan curve, the activity log, the tunings that passed the long stability
/// test, the score search, and the marks that let Coreloom find a crash at the next start. The fields 1.9.6–1.9.8 knew
/// keep their names and shapes (those versions, and 1.9.9, read this section; see <see cref="Revision"/>).
/// </summary>
public sealed class TuningSettings
{
    /// <summary>2.0.0's settings. Older files have none (0): their tuning hadn't passed a stability test, so it isn't brought back.</summary>
    public const int CurrentRevision = 2;

    /// <summary>The tuning applied (stock = Coreloom leaves the card alone).</summary>
    public GpuTune Applied { get; set; } = GpuTune.Stock;

    /// <summary>What the applied tuning is called on the page ("Score target", "Automatic undervolt", a preset's name).</summary>
    public string? AppliedName { get; set; }

    /// <summary>The card the tuning was made for: another card (a new one, or one swapped in) isn't tuned with it.</summary>
    public string? Card { get; set; }

    /// <summary>Apply the tuning again when Coreloom starts and the card is back at stock (a proven tuning only, since 2.0.0).</summary>
    public bool ApplyAtStartup { get; set; } = true;

    /// <summary>Step the tuning back one notch after a fault of the card.</summary>
    public bool Stabilizer { get; set; } = true;

    public bool FanCurveEnabled { get; set; }

    public List<FanPoint> FanCurve { get; set; } = [.. FanCurves.Default];

    public List<CustomTuningPreset> CustomPresets { get; set; } = [];

    /// <summary>What the stabilizer, the searches and the tests did, newest first.</summary>
    public List<TuningEvent> History { get; set; } = [];

    /// <summary>1.9.6–1.9.8's count of game crashes with the applied tuning (unused since 2.0.0, kept for those versions).</summary>
    public int GameCrashes { get; set; }

    /// <summary>Times the stabilizer stepped this tuning back.</summary>
    public int StepsBack { get; set; }

    /// <summary>1.9.6–1.9.8's automatic overclock or undervolt under way. Not used since 2.0.0, and always cleared, so those versions never act on one.</summary>
    public TuningScanState? Scan { get; set; }

    /// <summary>A tuning was applied and Coreloom hasn't closed cleanly since.</summary>
    public bool AppliedSinceCleanExit { get; set; }

    /// <summary>When the applied tuning was applied (faults before it aren't its doing).</summary>
    public DateTimeOffset? AppliedAt { get; set; }

    /// <summary>The last driver reset Coreloom acted on (its other events, and a crash next to it, are the same fault).</summary>
    public DateTimeOffset? LastDriverReset { get; set; }

    // ---- 2.0.0 --------------------------------------------------------------------------------------------------

    /// <summary>The settings' revision (<see cref="CurrentRevision"/> once 2.0.0 has looked at them).</summary>
    public int Revision { get; set; }

    /// <summary>The GPU benchmark score the search aims for (0 = not chosen yet).</summary>
    public int TargetScore { get; set; }

    /// <summary>The long stability test's length.</summary>
    public int TestMinutes { get; set; } = ScoreSearch.DefaultProveMinutes;

    /// <summary>A score search or stability test under way (still set at the next start: it was interrupted).</summary>
    public ScoreSearchState? Search { get; set; }

    /// <summary>
    /// What a test has on the card (a search's step, the automatic undervolt's, a preset's 20-second check), saved to disk
    /// before it's applied and cleared when the test is over. Still set at the next start: Coreloom or the PC stopped in
    /// the middle of the test, and the card may still carry it.
    /// </summary>
    public TuningUnderTest? UnderTest { get; set; }

    /// <summary>The last search, finished (its scores, so a stepped-back tuning's score can be looked up).</summary>
    public ScoreSearchState? LastSearch { get; set; }

    /// <summary>Tunings that passed the long stability test on this card (newest first).</summary>
    public List<ProvenTuning> Proven { get; set; } = [];

    /// <summary>Where the PC stopped during a search: the next search on that card doesn't go that high.</summary>
    public TuningCrashPoint? CrashPoint { get; set; }

    /// <summary>Minutes of games played with the applied tuning since it was applied.</summary>
    public double GameMinutes { get; set; }

    /// <summary>A game came to the front with the tuning applied and hasn't left (still set after a crash: it was running).</summary>
    public DateTimeOffset? InGameSince { get; set; }

    public string? InGameProgram { get; set; }

    /// <summary>
    /// The tuning an older version left applied, found when 2.0.0 first read these settings: it's put back to stock
    /// once (the driver keeps it until Windows restarts) and kept as a preset. Not saved.
    /// </summary>
    [JsonIgnore]
    public GpuTune? Retired { get; set; }

    /// <summary>Adds a line in time order, newest first (a restart is judged at the next start, with the restart's own time).</summary>
    public void AddEvent(DateTimeOffset at, string text, TuningEventKind kind = TuningEventKind.Info, GpuTune? before = null, GpuTune? after = null)
    {
        int index = History.FindIndex(e => e.At <= at);
        History.Insert(index < 0 ? History.Count : index, new TuningEvent { At = at, Text = text, Kind = kind, Before = before, After = after });
        if (History.Count > 60)
        {
            History.RemoveRange(60, History.Count - 60);
        }
    }

    /// <summary>The applied tuning passed the long test on this card (or was stepped back from one that did).</summary>
    public ProvenTuning? ProofOf(GpuTune tune, string? card) =>
        Proven.FirstOrDefault(p => p.Tune == tune && (string.IsNullOrEmpty(card) || string.IsNullOrEmpty(p.Card) || string.Equals(p.Card, card, StringComparison.OrdinalIgnoreCase)));

    public void AddProof(ProvenTuning proof)
    {
        ArgumentNullException.ThrowIfNull(proof);
        Proven.RemoveAll(p => p.Tune == proof.Tune && string.Equals(p.Card, proof.Card, StringComparison.OrdinalIgnoreCase));
        Proven.Insert(0, proof);
        if (Proven.Count > 12)
        {
            Proven.RemoveRange(12, Proven.Count - 12);
        }
    }

    internal void Normalize()
    {
        Applied ??= GpuTune.Stock;
        FanCurve = FanCurves.Normalize(FanCurve);
        CustomPresets = [.. (CustomPresets ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name)).Take(30)];
        History = [.. (History ?? []).Where(e => e is not null).Take(60)];
        Proven = [.. (Proven ?? []).Where(p => p is not null && p.Tune is not null).Take(12)];
        GameCrashes = Math.Max(0, GameCrashes);
        StepsBack = Math.Max(0, StepsBack);
        TargetScore = Math.Clamp(TargetScore, 0, 10_000_000);
        TestMinutes = ScoreSearch.ProveMinutes.Contains(TestMinutes) ? TestMinutes : ScoreSearch.DefaultProveMinutes;
        GameMinutes = double.IsFinite(GameMinutes) ? Math.Max(0, GameMinutes) : 0;
        Scan = null; // an older version's scan isn't continued, and 2.0.0 doesn't write one
        if (UnderTest is { Tune: null })
        {
            UnderTest = UnderTest with { Tune = GpuTune.Stock };
        }

        if (CrashPoint is { Tune: null })
        {
            CrashPoint = null;
        }

        if (Revision < CurrentRevision)
        {
            MigrateFromOlder();
            Revision = CurrentRevision;
        }
    }

    /// <summary>
    /// 1.9.6–1.9.8 applied presets after a 20-second check and brought them back at every start. 2.0.0 only brings
    /// back what passed its long stability test, so a tuning they left is put back to stock (once) and kept as a preset.
    /// </summary>
    private void MigrateFromOlder()
    {
        if (Applied.IsStock)
        {
            return;
        }

        Retired = Applied;
        string name = $"From {(AppliedName is { Length: > 0 } n ? n : "1.9.8")}";
        if (!CustomPresets.Any(p => p.Tune == Applied))
        {
            CustomPresets.Insert(0, new CustomTuningPreset { Name = name.Length > 40 ? name[..40] : name, Tune = Applied, Note = "What Coreloom 1.9.8 or earlier applied." });
        }

        AddEvent(DateTimeOffset.Now,
            $"Your earlier tuning ({Applied.Describe()}) is saved as the preset \"{name}\". Coreloom 2.0.0 only brings back settings that passed its stability test, so the card went back to stock.");
        Applied = GpuTune.Stock;
        AppliedName = null;
        AppliedSinceCleanExit = false;
        GameCrashes = 0;
        StepsBack = 0;
    }
}

/// <summary>A tuning a test put on the card (since 2.0.0).</summary>
public sealed record TuningUnderTest
{
    public GpuTune Tune { get; init; } = GpuTune.Stock;

    /// <summary>When this step of the test started (an unexpected restart after it stopped the test).</summary>
    public DateTimeOffset At { get; init; }

    /// <summary>What the test was, for the activity log: "the search", "the automatic undervolt", "Performance's 20-second check".</summary>
    public string What { get; init; } = "";
}

/// <summary>Where the PC stopped during a search on a card (since 2.0.0).</summary>
public sealed record TuningCrashPoint
{
    public GpuTune Tune { get; init; } = GpuTune.Stock;

    public string? Card { get; init; }

    public DateTimeOffset At { get; init; }
}

/// <summary>A tuning that passed the long stability test (since 2.0.0).</summary>
public sealed record ProvenTuning
{
    public GpuTune Tune { get; init; } = GpuTune.Stock;

    public string? Card { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>The test's length; 0 for a tuning the stabilizer stepped back from a proven one (at least as stable).</summary>
    public int Minutes { get; init; }

    /// <summary>The three runs after the test (empty when not measured).</summary>
    public List<double> Scores { get; init; } = [];

    /// <summary>The target it was found for (0 = none).</summary>
    public int Target { get; init; }

    public int HeldClockMHz { get; init; }

    /// <summary>Stepped back from a proven tuning by the stabilizer (not tested itself).</summary>
    public bool SteppedBack { get; init; }
}
