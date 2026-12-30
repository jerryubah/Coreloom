using Coreloom.Core.Tuning;

namespace Coreloom.ViewModels.Services;

/// <summary>What the graphics card allows and how it is running right now.</summary>
public sealed record GpuTuningStatus
{
    /// <summary>An NVIDIA card whose driver lets Coreloom change at least one of its settings.</summary>
    public bool Available { get; init; }

    /// <summary>Why tuning isn't available, in a sentence for the page.</summary>
    public string? Problem { get; init; }

    public string Card { get; init; } = "";

    public GpuTuneLimits Limits { get; init; } = new();

    /// <summary>The offsets and power limit the driver reports now (the cap isn't readable: the service reports the one it set).</summary>
    public GpuTune Current { get; init; } = GpuTune.Stock;

    /// <summary>The card's stock voltage/frequency curve (empty when the driver doesn't give it).</summary>
    public IReadOnlyList<VfPoint> Curve { get; init; } = [];

    public double? Temperature { get; init; }

    public int? FanPercent { get; init; }

    public int? CoreClock { get; init; }

    public int? MemoryClock { get; init; }

    public double? PowerWatts { get; init; }

    public double? MilliVolts { get; init; }
}

/// <summary>
/// How a stress test went. <paramref name="Inconclusive"/>: it stopped for a reason that says nothing about the tuning
/// (the card got too hot, it couldn't be found); the problem says which. <paramref name="Watts"/>: the card's average
/// power once it was warm (since 2.1.0).
/// </summary>
public sealed record TuningTestResult(bool Passed, double WorkPerSecond, int HeldClockMHz, string? Problem, bool Inconclusive = false, double? PeakCelsius = null, double? Watts = null);

/// <summary>A stability test's progress (0–1) and what the card is doing.</summary>
public readonly record struct TuningTestProgress(double Fraction, int? ClockMHz, double? Temperature, double? MilliVolts);

/// <summary>
/// The graphics card's clocks, power limit and fans (since 1.9.6): NVIDIA's own driver interfaces on Windows. Every
/// change stays inside what the card's firmware allows; nothing here sets a voltage.
/// </summary>
public interface IGpuTuningService
{
    /// <summary>Reads what the card allows and how it runs (cheap; called every second while the section shows).</summary>
    GpuTuningStatus Status();

    /// <summary>Applies a tuning (stock puts the card back to its own settings) and returns what the driver took, or a problem.</summary>
    Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default);

    /// <summary>A fan curve Coreloom follows from now on, or null for the card's own fan control.</summary>
    void SetFanCurve(IReadOnlyList<FanPoint>? curve);

    /// <summary>
    /// Applies the tuning and runs the graphics stress test on it (every answer checked against the card's first, the
    /// driver watched for resets, stopped if the card overheats), keeping the PC awake while it runs.
    /// </summary>
    Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Applies the tuning and runs the GPU benchmark once, exactly as the Benchmarking page does (since 2.0.0).</summary>
    Task<ScoreRun> ScoreAsync(GpuTune tune, CancellationToken cancellationToken);

    /// <summary>A driver reset or a program crash Windows recorded (judged by the page with <see cref="CardFaults"/>).</summary>
    event EventHandler<FaultEvent>? Fault;

    /// <summary>Starts watching the event logs for driver resets and program crashes.</summary>
    void Watch(DateTimeOffset since);

    /// <summary>The unexpected restart since a time (with its stop code), or null when Windows shut down properly.</summary>
    FaultEvent? UnexpectedRestartSince(DateTimeOffset since);
}

/// <summary>No tuning (tests, the Mac, systems without an NVIDIA card).</summary>
public sealed class UnsupportedGpuTuningService : IGpuTuningService
{
    public GpuTuningStatus Status() => new() { Problem = "Graphics card tuning needs an NVIDIA graphics card on Windows." };

    public Task<(GpuTune Applied, string? Problem)> ApplyAsync(GpuTune tune, CancellationToken cancellationToken = default) =>
        Task.FromResult((GpuTune.Stock, (string?)"Not available here."));

    public void SetFanCurve(IReadOnlyList<FanPoint>? curve)
    {
    }

    public Task<TuningTestResult> TestAsync(GpuTune tune, int seconds, IProgress<TuningTestProgress>? progress, CancellationToken cancellationToken) =>
        Task.FromResult(new TuningTestResult(false, 0, 0, "Not available here.", Inconclusive: true));

    public Task<ScoreRun> ScoreAsync(GpuTune tune, CancellationToken cancellationToken) =>
        Task.FromResult(new ScoreRun { Passed = false, Problem = "Not available here." });

#pragma warning disable CS0067 // never raised: nothing to watch
    public event EventHandler<FaultEvent>? Fault;
#pragma warning restore CS0067

    public void Watch(DateTimeOffset since)
    {
    }

    public FaultEvent? UnexpectedRestartSince(DateTimeOffset since) => null;
}
