namespace Coreloom.Core.Overlay;

/// <summary>
/// Which present calls are frames (1.9.8), decided the way PresentMon decides, from the present start and stop events
/// of each thread:
/// <list type="bullet">
/// <item>A DXGI present with DXGI_PRESENT_TEST only asks whether the window can still be shown; it shows nothing. Some
/// games and engines make one before every real present, which counted every frame twice.</item>
/// <item>A present that starts while another present is still running on the same thread is part of it: a layer such as
/// ReShade or an interop runtime handing the frame on, Direct3D 9 calling into DXGI, or DXGI's multiplane-overlay path.
/// Only the outermost present is a frame.</item>
/// </list>
/// Without stop events (none seen after <see cref="StopsExpectedAfter"/> starts), every start but a test present counts,
/// so a Windows that doesn't write them never loses frames. One instance per event-tracing session; not thread-safe
/// (the session's single consumer thread calls it).
/// </summary>
public sealed class PresentCalls
{
    /// <summary>Starts after which stop events should have been seen if Windows writes them.</summary>
    public const int StopsExpectedAfter = 120;

    private readonly Dictionary<uint, (int Depth, long Since)> _threads = [];
    private readonly long _stale;
    private long _starts;
    private long _stops;

    /// <param name="ticksPerSecond">The event timestamps' frequency.</param>
    public PresentCalls(long ticksPerSecond)
    {
        // A present call that has run this long lost its stop event: no single present blocks for a quarter second.
        _stale = Math.Max(1, ticksPerSecond / 4);
    }

    /// <summary>Test presents seen (not frames).</summary>
    public long TestPresents { get; private set; }

    /// <summary>Presents inside another present on the same thread (not frames).</summary>
    public long NestedPresents { get; private set; }

    /// <summary>Whether stop events arrive, so nesting can be judged.</summary>
    public bool SeesStops => _stops > 0;

    /// <summary>A present call starts on <paramref name="threadId"/>; returns whether it is a frame.</summary>
    public bool Start(uint threadId, long timestamp, bool test)
    {
        _starts++;
        bool judgeNesting = _stops > 0 || _starts <= StopsExpectedAfter;
        _threads.TryGetValue(threadId, out var call);
        if (call.Depth > 0 && timestamp - call.Since > _stale)
        {
            call = default; // its stop never came
        }

        bool nested = judgeNesting && call.Depth > 0;
        if (test)
        {
            TestPresents++;
        }
        else if (nested)
        {
            NestedPresents++;
        }

        if (judgeNesting)
        {
            _threads[threadId] = (call.Depth + 1, call.Depth == 0 ? timestamp : call.Since);
            if (_threads.Count > 4096)
            {
                _threads.Clear(); // threads that ended mid-present; never in a normal session
            }
        }

        return !test && !nested;
    }

    /// <summary>A present call ends on <paramref name="threadId"/>.</summary>
    public void Stop(uint threadId)
    {
        _stops++;
        if (_threads.TryGetValue(threadId, out var call))
        {
            if (call.Depth <= 1)
            {
                _threads.Remove(threadId);
            }
            else
            {
                _threads[threadId] = (call.Depth - 1, call.Since);
            }
        }
    }

    /// <summary>Forgets every thread (the session restarted).</summary>
    public void Clear()
    {
        _threads.Clear();
        _starts = 0;
        _stops = 0;
        TestPresents = 0;
        NestedPresents = 0;
    }
}
