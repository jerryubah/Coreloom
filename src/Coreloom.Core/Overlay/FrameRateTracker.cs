namespace Coreloom.Core.Overlay;

/// <summary>Frame rate of one process.</summary>
/// <param name="Fps">Frames in the last second.</param>
/// <param name="FrameTimeMilliseconds">Their average time.</param>
/// <param name="LowFps">1% low: the average frame rate of the slowest 1% of the last ten seconds' frames.</param>
/// <param name="FramesInLastSecond">How many frames that second had.</param>
/// <param name="VeryLowFps">0.1% low: the same for the slowest 0.1% of the last minute's frames (0 when not worked out).</param>
/// <param name="LongestMilliseconds">The longest frame of the last minute (0 when not worked out).</param>
public readonly record struct FrameRateStats(double Fps, double FrameTimeMilliseconds, double LowFps, int FramesInLastSecond, double VeryLowFps = 0, double LongestMilliseconds = 0);

/// <summary>
/// Turns present (frame shown) timestamps into frame rates, per process. Fed from the frame-rate event stream on
/// its own thread and read from the UI; thread-safe. Timestamps are in any monotonic unit given by
/// <c>ticksPerSecond</c> (the overlay uses the performance counter).
/// </summary>
public sealed class FrameRateTracker
{
    /// <summary>Frames kept per process: enough for the 1% low over about ten seconds at high frame rates.</summary>
    public const int Capacity = 4096;

    private static readonly TimeSpan LowWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private readonly Dictionary<int, Frames> _processes = [];
    private readonly long _ticksPerSecond;
    private double[] _scratch = new double[Capacity];

    public FrameRateTracker(long ticksPerSecond)
    {
        _ticksPerSecond = Math.Max(1, ticksPerSecond);
    }

    /// <summary>Processes with frames on record (for diagnostics).</summary>
    public int ProcessCount
    {
        get
        {
            lock (_gate)
            {
                return _processes.Count;
            }
        }
    }

    /// <summary>
    /// Records that a process showed a frame on <paramref name="swapChain"/> (the present event's swap chain; 0 when
    /// unknown). Since 1.9.6 only the process's main swap chain counts: the one that showed the most frames over the last
    /// second, so a launcher window, a video or a second swap chain in the same process doesn't add its frames to the
    /// game's.
    /// </summary>
    public void OnPresent(int processId, long timestamp, ulong swapChain = 0)
    {
        lock (_gate)
        {
            if (!_processes.TryGetValue(processId, out var frames))
            {
                frames = new Frames(_ticksPerSecond);
                _processes[processId] = frames;
            }

            if (frames.Follows(swapChain, timestamp, _ticksPerSecond))
            {
                frames.Add(timestamp);
            }
        }
    }

    /// <summary>
    /// The process's frame rate, or null when it hasn't shown a frame for a moment before <paramref name="now"/> (it is
    /// not drawing, is minimized, or isn't a game).
    /// </summary>
    public FrameRateStats? Get(int processId, long now)
    {
        lock (_gate)
        {
            Forget(now);
            if (!_processes.TryGetValue(processId, out var frames) || frames.Count == 0)
            {
                return null;
            }

            long last = frames.Latest;
            if (now - last > Ticks(StaleAfter))
            {
                return null;
            }

            // Average over the second up to the latest frame (events arrive in small batches, so measuring up to "now"
            // would miss the newest frames).
            long from = last - _ticksPerSecond;
            int inWindow = 0;
            long first = last;
            for (int i = frames.Count - 1; i >= 0; i--)
            {
                long t = frames[i];
                if (t < from)
                {
                    break;
                }

                first = t;
                inWindow++;
            }

            double fps = inWindow >= 2 && last > first
                ? (inWindow - 1) * (double)_ticksPerSecond / (last - first)
                : inWindow;
            double frameTime = fps > 0 ? 1000.0 / fps : 0;

            // 1% low: the average frame rate of the slowest 1% of frames over the last ten seconds.
            long lowFrom = last - Ticks(LowWindow);
            int intervals = 0;
            for (int i = frames.Count - 1; i >= 1; i--)
            {
                long t = frames[i];
                if (t < lowFrom)
                {
                    break;
                }

                long gap = t - frames[i - 1];
                if (gap > 0)
                {
                    _scratch[intervals++] = gap;
                }
            }

            double low = fps;
            if (intervals > 0)
            {
                Array.Sort(_scratch, 0, intervals);
                int slowest = Math.Max(1, (int)Math.Ceiling(intervals * 0.01));
                double sum = 0;
                for (int i = intervals - slowest; i < intervals; i++)
                {
                    sum += _scratch[i];
                }

                double average = sum / slowest;
                low = Math.Min(fps, _ticksPerSecond / average);
            }

            var (veryLow, longest) = frames.LastMinute(last, _ticksPerSecond);
            return new FrameRateStats(fps, frameTime, low, inWindow,
                veryLow > 0 ? Math.Min(low, _ticksPerSecond / veryLow) : low,
                Math.Max(longest * 1000.0 / _ticksPerSecond, 0));
        }
    }

    /// <summary>
    /// The times between the process's latest frames, in milliseconds, oldest first (for the overlay's frame-time graph):
    /// fills as much of <paramref name="buffer"/> as there are frames and returns how many. None when the process
    /// hasn't shown a frame for a moment before <paramref name="now"/>.
    /// </summary>
    public int RecentFrameTimes(int processId, long now, Span<double> buffer) => RecentFrameTimes(processId, now, buffer, out _);

    /// <summary>
    /// As <see cref="RecentFrameTimes(int, long, Span{double})"/>, and how long before <paramref name="now"/> the newest of
    /// them was shown (milliseconds; 0 when there are none), so a graph can place each frame at its moment in time.
    /// </summary>
    public int RecentFrameTimes(int processId, long now, Span<double> buffer, out double newestAgeMilliseconds)
    {
        newestAgeMilliseconds = 0;
        lock (_gate)
        {
            if (buffer.Length == 0 || !_processes.TryGetValue(processId, out var frames) || frames.Count < 2 || now - frames.Latest > Ticks(StaleAfter))
            {
                return 0;
            }

            int count = Math.Min(buffer.Length, frames.Count - 1);
            int first = frames.Count - count;
            double toMilliseconds = 1000.0 / _ticksPerSecond;
            for (int i = 0; i < count; i++)
            {
                buffer[i] = (frames[first + i] - frames[first + i - 1]) * toMilliseconds;
            }

            newestAgeMilliseconds = Math.Max(0, (now - frames.Latest) * toMilliseconds);
            return count;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _processes.Clear();
        }
    }

    private long Ticks(TimeSpan span) => (long)(span.TotalSeconds * _ticksPerSecond);

    private void Forget(long now)
    {
        if (_processes.Count < 8)
        {
            return;
        }

        foreach (int id in _processes.Where(p => now - p.Value.Latest > Ticks(ForgetAfter)).Select(p => p.Key).ToArray())
        {
            _processes.Remove(id);
        }
    }

    /// <summary>A ring of the latest present timestamps, oldest first.</summary>
    private sealed class Frames(long ticksPerSecond)
    {
        private readonly long[] _items = new long[Capacity];
        private readonly Dictionary<ulong, int> _chainCounts = [];
        private readonly Dictionary<long, Second> _seconds = [];
        private long _windowStart;
        private ulong _main;
        private int _start;

        /// <summary>The slowest frames of one second, longest first, and how many frames it had.</summary>
        private sealed class Second
        {
            public const int Kept = 16;
            public readonly long[] Longest = new long[Kept];
            public int Frames;

            public void Add(long gap)
            {
                Frames++;
                int i = Kept - 1;
                if (gap <= Longest[i])
                {
                    return;
                }

                while (i > 0 && Longest[i - 1] < gap)
                {
                    Longest[i] = Longest[i - 1];
                    i--;
                }

                Longest[i] = gap;
            }
        }

        /// <summary>
        /// The last minute's 0.1% slowest frames on average, and its longest (both in ticks). Kept as each second's
        /// sixteen slowest frames, so a minute at any frame rate takes a few kilobytes.
        /// </summary>
        public (double VeryLow, long Longest) LastMinute(long now, long ticksPerSecond)
        {
            long second = now / ticksPerSecond;
            long frames = 0;
            var slowest = new List<long>();
            foreach (var (at, kept) in _seconds)
            {
                if (at > second - 60 && at <= second)
                {
                    frames += kept.Frames;
                    slowest.AddRange(kept.Longest.TakeWhile(t => t > 0));
                }
            }

            if (slowest.Count == 0)
            {
                return (0, 0);
            }

            slowest.Sort();
            int count = Math.Clamp((int)Math.Ceiling(frames * 0.001), 1, slowest.Count);
            double sum = 0;
            for (int i = 1; i <= count; i++)
            {
                sum += slowest[^i];
            }

            return (sum / count, slowest[^1]);
        }

        /// <summary>
        /// Files a frame under its second, a few frames late, so frames that arrive slightly out of order are in their
        /// places by then. A gap of two seconds or more is the game not drawing (loading, minimized), not a long frame.
        /// </summary>
        private void File()
        {
            const int Late = 8;
            if (Count < Late + 2 || _ticks == 0)
            {
                return;
            }

            long at = this[Count - 1 - Late];
            long gap = at - this[Count - 2 - Late];
            if (gap <= 0 || gap >= 2 * _ticks)
            {
                return;
            }

            long second = at / _ticks;
            if (!_seconds.TryGetValue(second, out var kept))
            {
                foreach (long old in _seconds.Keys.Where(k => k <= second - 60 || k > second + 1).ToArray())
                {
                    _seconds.Remove(old);
                }

                _seconds[second] = kept = new Second();
            }

            kept.Add(gap);
        }

        private readonly long _ticks = ticksPerSecond;

        /// <summary>
        /// Whether a frame on <paramref name="swapChain"/> counts: the swap chain with the most frames in the last whole
        /// second becomes the main one (the first one seen until then); frames of unknown swap chains always count.
        /// </summary>
        public bool Follows(ulong swapChain, long timestamp, long ticksPerSecond)
        {
            if (swapChain == 0)
            {
                return true;
            }

            if (_windowStart == 0 || timestamp - _windowStart >= ticksPerSecond || timestamp < _windowStart)
            {
                if (_chainCounts.Count > 0)
                {
                    _main = _chainCounts.MaxBy(c => c.Value).Key;
                    _chainCounts.Clear();
                }

                _windowStart = timestamp;
            }

            _chainCounts[swapChain] = _chainCounts.GetValueOrDefault(swapChain) + 1;
            if (_main == 0)
            {
                _main = swapChain;
            }

            return swapChain == _main;
        }

        public int Count { get; private set; }

        public long Latest => this[Count - 1];

        public long this[int index] => _items[(_start + index) % Capacity];

        public void Add(long timestamp)
        {
            if (Count > 0 && timestamp < Latest)
            {
                Insert(timestamp); // events from different processors can arrive slightly out of order
                return;
            }

            if (Count < Capacity)
            {
                _items[(_start + Count) % Capacity] = timestamp;
                Count++;
            }
            else
            {
                _items[_start] = timestamp;
                _start = (_start + 1) % Capacity;
            }

            File();
        }

        private void Insert(long timestamp)
        {
            // Find its place from the end (it is nearly always among the last few) and shift the newer ones along.
            int index = Count;
            while (index > 0 && this[index - 1] > timestamp)
            {
                index--;
            }

            if (index == 0 && Count == Capacity)
            {
                return; // older than everything kept
            }

            long carry = timestamp;
            for (int i = index; i < Count; i++)
            {
                int physical = (_start + i) % Capacity;
                (carry, _items[physical]) = (_items[physical], carry);
            }

            if (Count < Capacity)
            {
                _items[(_start + Count) % Capacity] = carry;
                Count++;
            }
            else
            {
                // Full: the oldest drops out.
                _items[_start] = carry;
                _start = (_start + 1) % Capacity;
            }
        }
    }
}
