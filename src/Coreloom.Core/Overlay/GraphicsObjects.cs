namespace Coreloom.Core.Overlay;

/// <summary>
/// A heap a game made (Direct3D 12): its size, where it is, whether the processor writes to it directly, and the resource
/// it came with: the one it was made for, or the runtime's own buffer over a heap the game places resources in.
/// </summary>
public readonly record struct GraphicsHeap(long Size, bool InGraphicsMemory, bool ProcessorWrites, ulong Resource);

/// <summary>Where a resource's memory comes from.</summary>
public enum GraphicsPlacement
{
    /// <summary>In a heap the game made, at an offset; others can lie over it.</summary>
    Placed,

    /// <summary>In a heap of its own.</summary>
    Committed,

    /// <summary>The runtime's own buffer over a whole heap: not one of the game's.</summary>
    WholeHeap,

    /// <summary>Streamed: it takes tiles from the game's pools as it needs them.</summary>
    Reserved,
}

/// <summary>A texture or buffer a game made.</summary>
public readonly record struct GraphicsResource(
    GraphicsMemoryKind Kind,
    bool Is2D,
    int Width,
    int Height,
    int ArraySize,
    bool Depth,
    bool Target,
    ulong Heap,
    long Offset,
    long Size,
    bool InGraphicsMemory,
    GraphicsPlacement Placement);

/// <summary>What the graphics objects of the game in front add up to.</summary>
/// <param name="Output">The size of its frames on their way to the screen (its largest swap chain), or null when unknown.</param>
/// <param name="Render">The size it renders at, from its depth buffers, or null when that can't be told.</param>
/// <param name="Memory">Bytes of graphics memory by what they're for (only the kinds it uses).</param>
/// <param name="Pipelines">Pipelines (compiled shaders with their settings) ready to use; 0 with Direct3D 11, which has none.</param>
/// <param name="Resources">Textures and buffers it holds.</param>
public sealed record GraphicsSummary(
    (int Width, int Height)? Output,
    (int Width, int Height)? Render,
    IReadOnlyDictionary<GraphicsMemoryKind, long> Memory,
    int Pipelines,
    int Resources)
{
    /// <summary>The rendered size against the output's, across (0.67 for DLSS Quality), or null when either is unknown.</summary>
    public double? RenderScale => Output is { Width: > 0 } output && Render is { } render ? render.Width / (double)output.Width : null;

    /// <summary>The game renders at a lower resolution than it shows, so something upscales it (DLSS, FSR, XeSS, its own).</summary>
    public bool Upscaled => RenderScale is < 0.98;
}

/// <summary>
/// The graphics objects the game in front holds, kept up to date from Windows' Direct3D events (<see cref="GraphicsEvents"/>).
/// Fed from the event thread and read from the UI; thread-safe.
/// </summary>
public sealed class GraphicsObjects
{
    private const int MaxObjects = 2_000_000; // far beyond any game; a stream of bad events can't fill the memory

    private readonly object _gate = new();
    private readonly Dictionary<ulong, GraphicsResource> _resources = [];
    private readonly Dictionary<ulong, GraphicsHeap> _heaps = [];
    private readonly Dictionary<ulong, (int Width, int Height)> _swapChains = [];
    private readonly HashSet<ulong> _pipelines = [];
    private GraphicsSummary? _summary;
    private (int, int)? _swapChainSize;
    private (int, int)? _sizedFor; // the output RenderSize was last worked out for (while nothing changed)

    /// <summary>Objects seen since the last <see cref="Clear"/> (nothing yet: the game isn't Direct3D 11 or 12, or hasn't answered).</summary>
    public bool Any
    {
        get
        {
            lock (_gate)
            {
                return _resources.Count > 0 || _pipelines.Count > 0;
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _resources.Clear();
            _heaps.Clear();
            _swapChains.Clear();
            _pipelines.Clear();
            _summary = null;
        }
    }

    public bool AddPipeline(ulong id) => Change(() => _pipelines.Count < MaxObjects && _pipelines.Add(id));

    public bool RemovePipeline(ulong id) => Change(() => _pipelines.Remove(id));

    public bool AddHeap(ulong id, GraphicsHeap heap) => Change(() => Put(_heaps, id, heap));

    public bool RemoveHeap(ulong id) => Change(() => _heaps.Remove(id));

    public bool AddResource(ulong id, GraphicsResource resource) => Change(() => Put(_resources, id, resource));

    public bool RemoveResource(ulong id) => Change(() => _resources.Remove(id));

    public bool AddSwapChain(ulong id, int width, int height) => Change(() => Put(_swapChains, id, (width, height)));

    public bool RemoveSwapChain(ulong id) => Change(() => _swapChains.Remove(id));

    private static bool Put<T>(Dictionary<ulong, T> items, ulong id, T value)
    {
        if (items.Count >= MaxObjects && !items.ContainsKey(id))
        {
            return false;
        }

        items[id] = value;
        return true;
    }

    private bool Change(Func<bool> change)
    {
        lock (_gate)
        {
            bool changed = change();
            if (changed)
            {
                _summary = null;
            }

            return changed;
        }
    }

    /// <summary>
    /// The sums now, or null while nothing is known. <paramref name="window"/> is the game's window in pixels, used as the
    /// output size when no swap chain was seen. Worked out again only after something changed.
    /// </summary>
    public GraphicsSummary? Summarize((int Width, int Height)? window = null)
    {
        lock (_gate)
        {
            if (_resources.Count == 0 && _pipelines.Count == 0)
            {
                return null;
            }

            if (_summary is null)
            {
                _summary = new GraphicsSummary(Largest(), null, Memory(), _pipelines.Count, _resources.Count);
                _swapChainSize = _summary.Output;
                _sizedFor = null;
            }

            if ((_swapChainSize ?? window) is { } output && _sizedFor != output)
            {
                _sizedFor = output;
                _summary = _summary with { Output = output, Render = RenderSize(_resources.Values, output) };
            }

            return _summary;
        }
    }

    private (int, int)? Largest()
    {
        (int Width, int Height)? best = null;
        foreach (var size in _swapChains.Values)
        {
            if (best is not { } b || (long)size.Width * size.Height > (long)b.Width * b.Height)
            {
                best = size;
            }
        }

        return best;
    }

    // ---- Memory ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Graphics memory by kind. Resources share heaps and can lie over each other in one (a game reuses the same memory
    /// for targets it doesn't need at the same time), so each heap's bytes are counted once, for the resource that comes
    /// first. A heap of streamed textures' tiles has nothing placed in it: when the game has streamed textures, such heaps
    /// are their pools.
    /// </summary>
    private Dictionary<GraphicsMemoryKind, long> Memory()
    {
        var totals = new Dictionary<GraphicsMemoryKind, long>();
        void Count(GraphicsMemoryKind kind, long bytes)
        {
            if (bytes > 0)
            {
                totals[kind] = totals.GetValueOrDefault(kind) + bytes;
            }
        }

        var own = new Dictionary<ulong, GraphicsHeap>(); // committed resources' own heaps
        foreach (var heap in _heaps.Values)
        {
            if (heap.Resource != 0)
            {
                own[heap.Resource] = heap;
            }
        }

        bool streams = false;
        var placed = new Dictionary<ulong, List<GraphicsResource>>();
        foreach (var (id, resource) in _resources)
        {
            switch (resource.Placement)
            {
                case GraphicsPlacement.Reserved:
                    streams = true;
                    break;

                case GraphicsPlacement.Placed:
                    if (!placed.TryGetValue(resource.Heap, out var list))
                    {
                        placed[resource.Heap] = list = [];
                    }

                    list.Add(resource);
                    break;

                case GraphicsPlacement.Committed when own.TryGetValue(id, out var heap):
                    if (heap.InGraphicsMemory)
                    {
                        Count(heap.ProcessorWrites ? GraphicsMemoryKind.Copies : resource.Kind, heap.Size);
                    }

                    break;

                case GraphicsPlacement.Committed when resource.InGraphicsMemory: // Direct3D 11
                    Count(resource.Kind, resource.Size);
                    break;
            }
        }

        foreach (var (id, heap) in _heaps)
        {
            if (!heap.InGraphicsMemory || (_resources.TryGetValue(heap.Resource, out var first) && first.Placement == GraphicsPlacement.Committed))
            {
                continue;
            }

            if (!placed.TryGetValue(id, out var list))
            {
                if (streams)
                {
                    Count(GraphicsMemoryKind.Streamed, heap.Size);
                }

                continue;
            }

            list.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            long covered = 0;
            foreach (var resource in list)
            {
                long from = Math.Max(covered, resource.Offset);
                long to = Math.Min(heap.Size, resource.Offset + Math.Max(0, resource.Size));
                if (to > from)
                {
                    Count(heap.ProcessorWrites ? GraphicsMemoryKind.Copies : resource.Kind, to - from);
                    covered = to;
                }
            }
        }

        return totals;
    }

    // ---- The resolution it renders at ----------------------------------------------------------------------------

    /// <summary>
    /// The size a game renders at. Every game draws its scene into a depth buffer of that size, together with color
    /// targets of the same size; upscaling and the interface come after, without one. So: of the depth buffers shaped like
    /// the output (which leaves out shadow maps) and between a quarter of its width and twice it, the size with the most
    /// targets drawn at it. Half-size depth buffers (for smoke, ambient occlusion) have fewer. Null when there is none.
    /// </summary>
    public static (int Width, int Height)? RenderSize(IEnumerable<GraphicsResource> resources, (int Width, int Height) output)
    {
        if (output.Width <= 0 || output.Height <= 0)
        {
            return null;
        }

        double shape = output.Width / (double)output.Height;
        var sizes = new Dictionary<(int Width, int Height), (int Depths, int Targets)>();
        foreach (var r in resources)
        {
            if (!r.Target || !r.Is2D || r.Height <= 0 || r.Width < output.Width / 4 || r.Width > output.Width * 2)
            {
                continue;
            }

            if (Math.Abs((r.Width / (double)r.Height / shape) - 1) > 0.03)
            {
                continue;
            }

            var (depths, targets) = sizes.GetValueOrDefault((r.Width, r.Height));
            sizes[(r.Width, r.Height)] = (depths + (r.Depth ? 1 : 0), targets + 1);
        }

        (int Width, int Height)? best = null;
        int most = 0;
        foreach (var (size, (depths, targets)) in sizes)
        {
            if (depths > 0 && (targets > most || (targets == most && best is { } b && size.Width > b.Width)))
            {
                best = size;
                most = targets;
            }
        }

        return best;
    }
}
