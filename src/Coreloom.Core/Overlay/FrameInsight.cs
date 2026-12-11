using System.Globalization;

namespace Coreloom.Core.Overlay;

/// <summary>One frame as PresentMon reports it (a CSV row), with only what Coreloom reads.</summary>
/// <param name="ProcessId">The program that presented it.</param>
/// <param name="Time">When it was presented, in seconds since the recording started (PresentMon's TimeInSeconds).</param>
/// <param name="BetweenPresents">Milliseconds since the program's previous present.</param>
/// <param name="BetweenDisplayChange">Milliseconds the previous frame stayed on screen before this one, or null when this frame wasn't shown.</param>
/// <param name="BetweenSimulationStart">
/// Milliseconds between the game's own frame starts, from its NVIDIA Reflex (PC Latency) markers: only on frames the
/// game rendered itself, so it is null on generated frames and in games without the markers.
/// </param>
/// <param name="FrameType">"Application", or the frame generation that made it ("Intel XeSS-FG", "AMD AFMF", …); null without the column.</param>
/// <param name="PcLatency">NVIDIA's PC Latency for this frame (milliseconds from input to the frame going to the display), for Reflex games.</param>
/// <param name="InputToPhoton">Milliseconds from the earliest keyboard or mouse input that went into this frame until it was shown; null when no input did.</param>
public sealed record PresentMonFrame(
    int ProcessId,
    double Time,
    double BetweenPresents,
    double? BetweenDisplayChange,
    double? BetweenSimulationStart,
    string? FrameType,
    double? PcLatency,
    double? InputToPhoton)
{
    /// <summary>A frame made by frame generation (the type says so), not rendered by the game.</summary>
    public bool IsGenerated => FrameType is { Length: > 0 } type && !string.Equals(type, "Application", StringComparison.OrdinalIgnoreCase);

    /// <summary>The frame reached the screen.</summary>
    public bool IsDisplayed => BetweenDisplayChange is > 0;
}

/// <summary>
/// Reads the CSV PresentMon writes (since Coreloom 1.9.5). Columns are found by name in its header, so their order and
/// the extra columns of other versions don't matter; "NA" is a missing value. Numbers are invariant ("16.6667").
/// </summary>
public sealed class PresentMonCsv
{
    private int _processId = -1;
    private int _time = -1;
    private int _betweenPresents = -1;
    private int _betweenDisplayChange = -1;
    private int _betweenSimulationStart = -1;
    private int _frameType = -1;
    private int _pcLatency = -1;
    private int _inputToPhoton = -1;
    private int _columns;
    private bool _timeInMilliseconds;

    /// <summary>A header has been read.</summary>
    public bool HasHeader => _processId >= 0;

    /// <summary>The header named PresentMon's PC Latency column (it does with <c>--track_pc_latency</c>).</summary>
    public bool HasPcLatency => _pcLatency >= 0;

    /// <summary>
    /// Reads one line: a header (returns null and learns the columns) or a frame (returns it); anything else, such as
    /// a warning, returns null.
    /// </summary>
    public PresentMonFrame? Read(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var fields = line.TrimEnd('\r').Split(',');
        if (fields.Length > 1 && fields[0] == "Application")
        {
            Learn(fields);
            return null;
        }

        if (!HasHeader || fields.Length < _columns)
        {
            return null;
        }

        if (!int.TryParse(fields[_processId], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid)
            || Number(fields, _time) is not double time
            || Number(fields, _betweenPresents) is not double between)
        {
            return null;
        }

        return new PresentMonFrame(
            pid,
            time,
            between,
            Number(fields, _betweenDisplayChange),
            Number(fields, _betweenSimulationStart),
            _frameType >= 0 ? fields[_frameType] : null,
            Number(fields, _pcLatency),
            Number(fields, _inputToPhoton));
    }

    private void Learn(string[] header)
    {
        int Find(params string[] names)
        {
            foreach (string name in names)
            {
                int i = Array.IndexOf(header, name);
                if (i >= 0)
                {
                    return i;
                }
            }

            return -1;
        }

        _processId = Find("ProcessID");
        _time = Find("TimeInSeconds", "TimeInMs", "CPUStartTimeInSeconds", "CPUStartTime");
        _betweenPresents = Find("MsBetweenPresents", "FrameTime");
        _betweenDisplayChange = Find("MsBetweenDisplayChange");
        _betweenSimulationStart = Find("MsBetweenSimulationStart");
        _frameType = Find("FrameType");
        _pcLatency = Find("MsPCLatency");
        _inputToPhoton = Find("MsAllInputToPhotonLatency", "AllInputToPhotonLatency");
        _columns = header.Length;
        _timeInMilliseconds = _time >= 0 && header[_time] == "TimeInMs";
    }

    private double? Number(string[] fields, int index)
    {
        if (index < 0 || index >= fields.Length || fields[index] is "NA" or "" ||
            !double.TryParse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
        {
            return null;
        }

        return index == _time && _timeInMilliseconds ? value / 1000 : value;
    }
}

/// <summary>How the frames the game rendered itself were told apart from generated ones.</summary>
public enum RenderedFrameSource
{
    /// <summary>Nothing to tell them apart: every presented frame counts as the game's own.</summary>
    Presents,

    /// <summary>The game's NVIDIA Reflex (PC Latency) markers: one per frame it renders (every DLSS Frame Generation game has them).</summary>
    ReflexMarkers,

    /// <summary>The frame type the frame generation reports (Intel XeSS-FG, AMD FSR frame generation, AMD Fluid Motion Frames).</summary>
    FrameTypes,
}

/// <summary>What PresentMon says about the game in front over the last moments.</summary>
/// <param name="DisplayedFps">Frames reaching the screen each second, generated ones included.</param>
/// <param name="RenderedFps">Frames the game rendered itself each second (the "real" frame rate).</param>
/// <param name="Source">How rendered frames were told apart.</param>
/// <param name="FrameGenerationFactor">Shown frames per rendered frame (2, 3, 4…) while frame generation is on, else null.</param>
/// <param name="PcLatency">NVIDIA's PC Latency (Reflex games), averaged over the last two seconds, in milliseconds.</param>
/// <param name="InputLatency">Input to photon: from keyboard or mouse input to the frame showing it on screen, averaged over the last inputs, in milliseconds.</param>
public sealed record FrameInsight(
    double DisplayedFps,
    double RenderedFps,
    RenderedFrameSource Source,
    int? FrameGenerationFactor,
    double? PcLatency,
    double? InputLatency)
{
    /// <summary>The game generates frames between the ones it renders (DLSS, FSR or XeSS frame generation, AFMF).</summary>
    public bool FrameGeneration => FrameGenerationFactor is > 1;

    /// <summary>The rendered frame rate is known for certain (from the game's markers or the frame types), not just assumed.</summary>
    public bool RenderedKnown => Source != RenderedFrameSource.Presents || FrameGeneration;

    /// <summary>The latency to show: PC Latency where the game reports it, else input to photon.</summary>
    public double? Latency => PcLatency ?? InputLatency;
}

/// <summary>
/// Keeps PresentMon's latest frames per program and sums them up (<see cref="FrameInsight"/>): the frame rate shown on
/// screen, the rate the game renders itself (which frame generation multiplies), and latency. Time is PresentMon's own
/// clock, so delays in reading its output don't change the rates.
/// </summary>
public sealed class FrameInsightTracker
{
    /// <summary>Frame rates are taken over this many seconds of frames.</summary>
    public const double RateSeconds = 1.0;

    /// <summary>PC Latency is averaged over this many seconds.</summary>
    public const double PcLatencySeconds = 2.0;

    /// <summary>Input latency is averaged over the inputs of this many seconds, and shown as unknown when there were none.</summary>
    public const double InputSeconds = 5.0;

    /// <summary>Shown frames per rendered one from which frame generation counts as on (2× is 2.0; a steady game without it is 1.0).</summary>
    public const double FrameGenerationThreshold = 1.4;

    private const int MaxFrames = 4096;

    private readonly Dictionary<int, Queue<PresentMonFrame>> _frames = [];
    private readonly object _gate = new();

    public void Add(PresentMonFrame frame)
    {
        lock (_gate)
        {
            if (!_frames.TryGetValue(frame.ProcessId, out var queue))
            {
                queue = new Queue<PresentMonFrame>();
                _frames[frame.ProcessId] = queue;
            }

            queue.Enqueue(frame);
            while (queue.Count > MaxFrames || (queue.Count > 0 && frame.Time - queue.Peek().Time > InputSeconds + 1))
            {
                queue.Dequeue();
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _frames.Clear();
        }
    }

    /// <summary>The newest frame's time for a program, or null.</summary>
    public double? Newest(int processId)
    {
        lock (_gate)
        {
            return _frames.TryGetValue(processId, out var queue) && queue.Count > 0 ? queue.Last().Time : null;
        }
    }

    /// <summary>The sums for a program, or null when it hasn't shown frames lately.</summary>
    public FrameInsight? Get(int processId)
    {
        PresentMonFrame[] frames;
        lock (_gate)
        {
            if (!_frames.TryGetValue(processId, out var queue) || queue.Count < 2)
            {
                return null;
            }

            frames = [.. queue];
        }

        return Summarize(frames);
    }

    /// <summary>The sums over a program's frames, oldest first.</summary>
    public static FrameInsight? Summarize(IReadOnlyList<PresentMonFrame> frames)
    {
        if (frames.Count < 2)
        {
            return null;
        }

        double newest = frames[^1].Time;
        var recent = frames.Where(f => newest - f.Time <= RateSeconds).ToList();
        if (recent.Count < 2)
        {
            return null;
        }

        double? displayed = Rate(recent.Where(f => f.IsDisplayed).Select(f => f.BetweenDisplayChange!.Value));
        double presented = Rate(recent.Skip(1).Select(f => f.BetweenPresents)) ?? 0;
        double shown = displayed ?? presented;

        // The game's own frames: its Reflex markers when it has them (one per rendered frame), else the frame types the
        // frame generation reports, else every present.
        double rendered = presented;
        var source = RenderedFrameSource.Presents;
        var simulation = recent.Where(f => f.BetweenSimulationStart is > 0).Select(f => f.BetweenSimulationStart!.Value).ToList();
        if (simulation.Count >= 2 && Rate(simulation) is double fromMarkers)
        {
            rendered = fromMarkers;
            source = RenderedFrameSource.ReflexMarkers;
        }
        else if (recent.Any(f => f.IsGenerated))
        {
            double span = Math.Max(recent[^1].Time - recent[0].Time, 1e-3);
            int own = recent.Count(f => !f.IsGenerated);
            rendered = own / span;
            source = RenderedFrameSource.FrameTypes;
        }

        int? factor = null;
        if (source != RenderedFrameSource.Presents && rendered > 0)
        {
            double ratio = shown / rendered;
            if (ratio >= FrameGenerationThreshold)
            {
                factor = (int)Math.Round(ratio);
            }
        }

        var pcLatency = Average(frames.Where(f => newest - f.Time <= PcLatencySeconds && f.PcLatency is > 0).Select(f => f.PcLatency!.Value));
        var inputLatency = Average(frames.Where(f => newest - f.Time <= InputSeconds && f.InputToPhoton is > 0).Select(f => f.InputToPhoton!.Value));
        return new FrameInsight(shown, rendered, source, factor, pcLatency, inputLatency);
    }

    /// <summary>Frames per second from frame intervals in milliseconds (their mean), or null without any.</summary>
    private static double? Rate(IEnumerable<double> intervals)
    {
        double sum = 0;
        int count = 0;
        foreach (double interval in intervals)
        {
            if (interval > 0 && double.IsFinite(interval))
            {
                sum += interval;
                count++;
            }
        }

        return count == 0 || sum <= 0 ? null : 1000.0 * count / sum;
    }

    private static double? Average(IEnumerable<double> values)
    {
        double sum = 0;
        int count = 0;
        foreach (double value in values)
        {
            if (double.IsFinite(value))
            {
                sum += value;
                count++;
            }
        }

        return count == 0 ? null : sum / count;
    }
}
