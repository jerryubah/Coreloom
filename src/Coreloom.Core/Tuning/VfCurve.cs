namespace Coreloom.Core.Tuning;

/// <summary>A point of the card's voltage/frequency curve: at this voltage the card runs at most this clock.</summary>
public readonly record struct VfPoint(int MilliVolts, int MHz);

/// <summary>
/// The card's voltage/frequency curve and what a tuning does to it (since 1.9.6). The offset moves the whole curve up
/// or down; the cap flattens it at a clock, so the card stops raising its voltage once it reaches that clock. The
/// curve editor works the way undervolting guides describe for MSI Afterburner: pick a voltage and the clock the card
/// should hold there, and the curve is raised to pass through that point and flattened after it.
/// </summary>
public static class VfCurve
{
    /// <summary>The curve with a tuning applied.</summary>
    public static IReadOnlyList<VfPoint> Apply(IReadOnlyList<VfPoint> stock, GpuTune tune)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(tune);
        return [.. stock.Select(p => p with { MHz = Tuned(p.MHz, tune) })];
    }

    private static int Tuned(int mhz, GpuTune tune)
    {
        int shifted = Math.Max(0, mhz + tune.CoreOffsetMHz);
        return tune.MaxClockMHz > 0 ? Math.Min(shifted, tune.MaxClockMHz) : shifted;
    }

    /// <summary>The stock curve's clock at a voltage (straight lines between points), or null outside the curve.</summary>
    public static int? ClockAt(IReadOnlyList<VfPoint> curve, int milliVolts)
    {
        ArgumentNullException.ThrowIfNull(curve);
        if (curve.Count == 0 || milliVolts < curve[0].MilliVolts || milliVolts > curve[^1].MilliVolts)
        {
            return null;
        }

        for (int i = 1; i < curve.Count; i++)
        {
            var (a, b) = (curve[i - 1], curve[i]);
            if (milliVolts <= b.MilliVolts)
            {
                if (b.MilliVolts == a.MilliVolts)
                {
                    return Math.Max(a.MHz, b.MHz);
                }

                double t = (milliVolts - a.MilliVolts) / (double)(b.MilliVolts - a.MilliVolts);
                return (int)Math.Round(a.MHz + ((b.MHz - a.MHz) * t));
            }
        }

        return curve[^1].MHz;
    }

    /// <summary>
    /// The lowest voltage at which the tuned curve reaches its highest clock: where the card sits under full load
    /// (when power and temperature let it). Null for an empty curve.
    /// </summary>
    public static (int MilliVolts, int MHz)? TopOf(IReadOnlyList<VfPoint> stock, GpuTune tune)
    {
        var tuned = Apply(stock, tune);
        if (tuned.Count == 0)
        {
            return null;
        }

        int top = tuned.Max(p => p.MHz);
        var first = tuned.First(p => p.MHz >= top);
        return (first.MilliVolts, top);
    }

    /// <summary>
    /// The tuning that makes the card hold <paramref name="mhz"/> from <paramref name="milliVolts"/> up (the curve
    /// raised to pass through that point, then flat): an undervolt when the point is above the stock curve. The
    /// memory offset and power limit of <paramref name="basis"/> are kept.
    /// </summary>
    public static GpuTune Through(IReadOnlyList<VfPoint> stock, int milliVolts, int mhz, GpuTune basis)
    {
        ArgumentNullException.ThrowIfNull(basis);
        int? at = ClockAt(stock, milliVolts);
        if (at is null)
        {
            return basis;
        }

        int offset = (int)Math.Ceiling((mhz - at.Value) / (double)GpuTuneLimits.CoreStep) * GpuTuneLimits.CoreStep;
        return basis with { CoreOffsetMHz = offset, MaxClockMHz = mhz };
    }

    /// <summary>
    /// The graphics part of a raw curve read from the driver: points in order of voltage, the empty ones dropped, and
    /// cut where the voltage falls back (the driver's table continues with other clock domains there).
    /// </summary>
    public static IReadOnlyList<VfPoint> Clean(IEnumerable<VfPoint> raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var points = new List<VfPoint>();
        foreach (var p in raw)
        {
            if (p.MilliVolts <= 0 || p.MHz <= 0)
            {
                continue;
            }

            if (points.Count > 0 && p.MilliVolts < points[^1].MilliVolts)
            {
                break;
            }

            points.Add(p);
        }

        return points;
    }
}
