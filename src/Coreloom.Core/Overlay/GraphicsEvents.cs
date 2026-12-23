namespace Coreloom.Core.Overlay;

/// <summary>
/// What a game's graphics memory is used for. The overlay's expanded view shows these with the rest of the game's
/// memory as "Other".
/// </summary>
public enum GraphicsMemoryKind
{
    /// <summary>Pictures the graphics card only reads: surfaces, characters, the interface.</summary>
    Textures,

    /// <summary>Pictures the graphics card draws into: color, depth, motion, shadow maps, the upscaler's history.</summary>
    RenderTargets,

    /// <summary>Buffers: vertices, indices, instance and shader data.</summary>
    Geometry,

    /// <summary>Ray tracing's acceleration structures: the scene as the rays see it.</summary>
    RayTracing,

    /// <summary>Pools that streamed (tiled) textures take their tiles from.</summary>
    Streamed,

    /// <summary>Buffers in graphics memory the processor writes to directly (GPU upload heaps, with Resizable BAR).</summary>
    Copies,
}

/// <summary>
/// A provider the game readings listen to, the keywords that select its object events and the event ids kept.
/// </summary>
public sealed record GraphicsProvider(string Name, Guid Provider, ulong AnyKeywords, ulong AllKeywords, IReadOnlyList<ushort> EventIds);

/// <summary>
/// The events Windows' Direct3D runtimes write about the graphics objects a program makes: every texture and buffer with
/// its size, format and place in memory, every heap, pipeline and swap chain. Microsoft's own tools (PIX, WPR, GPUView)
/// read them; nothing goes into the game. Only the events for objects made and released are asked for, never the ones
/// written while drawing, and the runtimes also list what already exists when asked ("DCStart" events).
/// <para>
/// Ids, keywords and layouts are from the providers' manifests, the same from Windows 10 1803 to Windows 11 26H2. What
/// they don't say was measured with a test game (tools/Coreloom.FrameProbe <c>--scene</c>): a buffer made to hold ray
/// tracing's acceleration structures carries <see cref="FlagRayTracing"/> even when the game only said so through its first
/// state, and the resource events' "HeapType" isn't a heap type but how the resource is placed (<see cref="GraphicsPlacement"/>).
/// </para>
/// </summary>
public static class GraphicsEvents
{
    private const ulong Analytic = 0x8000000000000000;

    public static readonly Guid Direct3D12 = new("5D8087DD-3A9B-4F56-90DF-49196CDC4F11");
    public static readonly Guid Direct3D11 = new("DB6F6DDB-AC77-4E88-8253-819DF9BBF140");
    public static readonly Guid Dxgi = PresentEvents.DxgiProvider;

    // Direct3D 12: Start (made), Stop (released), DCStart (already there).
    public const ushort PipelineStart = 63, PipelineStop = 64, PipelineRundown = 65;
    public const ushort HeapStart = 72, HeapStop = 73, HeapRundown = 74;
    public const ushort ResourceStart = 91, ResourceStop = 92, ResourceRundown = 93;
    public const ushort StateObjectStart = 110, StateObjectStop = 111, StateObjectRundown = 112;

    // Direct3D 11: buffers (6–8), 1D (9–11), 2D (12–14) and 3D textures (15–17), each Start, Stop, DCStart.
    public const ushort FirstD3D11Resource = 6, LastD3D11Resource = 17;

    // DXGI's swap chains.
    public const ushort SwapChainStart = 10, SwapChainStop = 11, SwapChainRundown = 12, ResizeBuffersStop = 46;

    // D3D12_RESOURCE_FLAGS.
    public const uint FlagRenderTarget = 0x1, FlagDepthStencil = 0x2, FlagUnorderedAccess = 0x4, FlagRayTracing = 0x100;

    // D3D11_BIND_FLAG.
    public const uint BindRenderTarget = 0x20, BindDepthStencil = 0x40, BindUnorderedAccess = 0x80;

    /// <summary>The providers and the events asked of each.</summary>
    public static IReadOnlyList<GraphicsProvider> Providers { get; } =
    [
        // "Resources" and "ObjectLifetime" together: only the objects' own events carry both.
        new("Direct3D 12", Direct3D12, Analytic | 0x84, Analytic | 0x84,
            [PipelineStart, PipelineStop, PipelineRundown, HeapStart, HeapStop, HeapRundown, ResourceStart, ResourceStop, ResourceRundown, StateObjectStart, StateObjectStop, StateObjectRundown]),
        new("Direct3D 11", Direct3D11, Analytic | 0x4, Analytic | 0x4, [6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17]),
        // "Objects" (swap chains) and "Events" (their resizes; the presents among them are dropped by the id filter).
        new("DXGI", Dxgi, 0x3, Analytic, [SwapChainStart, SwapChainStop, SwapChainRundown, ResizeBuffersStop]),
    ];

    /// <summary>The bytes of an EVENT_FILTER_TYPE_PID filter: the one process whose events are wanted.</summary>
    public static byte[] ProcessFilter(int processId) => BitConverter.GetBytes((uint)processId);

    /// <summary>
    /// Reads one event into <paramref name="objects"/>. <paramref name="narrow"/>: from a 32-bit game (pointers are four
    /// bytes). Returns false for events that aren't about these objects or are too short.
    /// </summary>
    public static bool Read(Guid provider, ushort id, ReadOnlySpan<byte> data, bool narrow, GraphicsObjects objects)
    {
        var fields = new Fields(data, narrow);
        if (provider == Direct3D12)
        {
            return ReadDirect3D12(id, ref fields, objects);
        }

        if (provider == Direct3D11)
        {
            return ReadDirect3D11(id, ref fields, objects);
        }

        return provider == Dxgi && ReadDxgi(id, ref fields, objects);
    }

    private static bool ReadDirect3D12(ushort id, ref Fields fields, GraphicsObjects objects)
    {
        fields.Pointer(); // the device
        ulong instance = fields.Pointer();
        switch (id)
        {
            case PipelineStart or PipelineRundown or StateObjectStart or StateObjectRundown:
                return fields.Valid && objects.AddPipeline(instance);

            case PipelineStop or StateObjectStop:
                return fields.Valid && objects.RemovePipeline(instance);

            case HeapStop:
                return fields.Valid && objects.RemoveHeap(instance);

            case HeapStart or HeapRundown:
            {
                ulong size = fields.UInt64();
                fields.UInt64(); // alignment
                uint type = fields.UInt32();
                fields.UInt32(); // how the processor's pages are cached
                uint pool = fields.UInt32();
                fields.UInt32();
                fields.UInt32(); // the nodes
                fields.UInt32(); // flags
                ulong committed = fields.Pointer();
                return fields.Valid && objects.AddHeap(instance, new GraphicsHeap((long)Math.Min(size, long.MaxValue), InGraphicsMemory(type, pool), type == 5, committed));
            }

            case ResourceStop:
                return fields.Valid && objects.RemoveResource(instance);

            case ResourceStart or ResourceRundown:
            {
                fields.Pointer(); // the driver's handle
                uint dimension = fields.UInt32(); // 1 buffer, 2–4 textures
                ulong width = fields.UInt64();
                uint height = fields.UInt32();
                fields.UInt32(); // depth
                fields.UInt32(); // mip levels
                uint array = fields.UInt32();
                fields.UInt32(); // planes
                fields.UInt32(); // format
                fields.UInt32();
                fields.UInt32(); // samples
                fields.UInt32(); // layout
                uint flags = fields.UInt32();
                uint placement = fields.UInt32();
                ulong heap = fields.Pointer();
                ulong offset = fields.UInt64();
                fields.UInt64(); // alignment
                ulong size = fields.UInt64();
                if (!fields.Valid)
                {
                    return false;
                }

                bool buffer = dimension == 1;
                bool depth = !buffer && (flags & FlagDepthStencil) != 0;
                bool target = !buffer && (flags & (FlagRenderTarget | FlagDepthStencil | FlagUnorderedAccess)) != 0;
                var kind = buffer
                    ? (flags & FlagRayTracing) != 0 ? GraphicsMemoryKind.RayTracing : GraphicsMemoryKind.Geometry
                    : target ? GraphicsMemoryKind.RenderTargets : GraphicsMemoryKind.Textures;
                return objects.AddResource(instance, new GraphicsResource(kind, dimension == 3, (int)Math.Min(width, int.MaxValue), (int)Math.Min(height, int.MaxValue),
                    (int)Math.Min(array, int.MaxValue), depth, target, heap, (long)Math.Min(offset, long.MaxValue), (long)Math.Min(size, long.MaxValue),
                    InGraphicsMemory: true, placement switch
                    {
                        0 when heap != 0 => GraphicsPlacement.Placed,
                        1 => GraphicsPlacement.Committed,
                        2 => GraphicsPlacement.WholeHeap,
                        _ => GraphicsPlacement.Reserved,
                    }));
            }

            default:
                return false;
        }
    }

    /// <summary>D3D12_HEAP_TYPE: default (1) and GPU upload (5) are in graphics memory, upload and read-back aren't; a custom heap says by its pool (L1 is 2).</summary>
    private static bool InGraphicsMemory(uint heapType, uint pool) => heapType is 1 or 5 || (heapType == 4 && pool != 1);

    private static bool ReadDirect3D11(ushort id, ref Fields fields, GraphicsObjects objects)
    {
        if (id is < FirstD3D11Resource or > LastD3D11Resource)
        {
            return false;
        }

        ulong instance = fields.Pointer();
        if ((id - FirstD3D11Resource) % 3 == 1)
        {
            return fields.Valid && objects.RemoveResource(instance);
        }

        fields.Pointer(); // the DXGI surface
        fields.Pointer(); // the device
        uint dimension = fields.UInt32();
        uint usage = fields.UInt32();
        uint width = fields.UInt32();
        uint height = fields.UInt32();
        uint depth = fields.UInt32();
        uint mips = fields.UInt32();
        uint array = fields.UInt32();
        uint format = fields.UInt32();
        uint samples = fields.UInt32();
        fields.UInt32(); // sample quality
        uint bind = fields.UInt32();
        if (!fields.Valid)
        {
            return false;
        }

        bool buffer = id <= 8;
        bool isDepth = !buffer && (bind & BindDepthStencil) != 0;
        bool target = !buffer && (bind & (BindRenderTarget | BindDepthStencil | BindUnorderedAccess)) != 0;
        long size = buffer ? width : TextureFormats.Size(format, width, Math.Max(1, height), Math.Max(1, depth), Math.Max(1, mips), Math.Max(1, array), Math.Max(1, samples));
        _ = dimension;
        return objects.AddResource(instance, new GraphicsResource(
            buffer ? GraphicsMemoryKind.Geometry : target ? GraphicsMemoryKind.RenderTargets : GraphicsMemoryKind.Textures,
            id is >= 12 and <= 14, (int)Math.Min(width, int.MaxValue), (int)Math.Min(height, int.MaxValue), (int)Math.Min(array, int.MaxValue),
            isDepth, target, 0, 0, size, usage != 3 /* STAGING lives in system memory */, GraphicsPlacement.Committed));
    }

    private static bool ReadDxgi(ushort id, ref Fields fields, GraphicsObjects objects)
    {
        ulong swapChain = fields.Pointer();
        if (id == SwapChainStop)
        {
            return fields.Valid && objects.RemoveSwapChain(swapChain);
        }

        if (id is SwapChainStart or SwapChainRundown)
        {
            fields.Pointer(); // the factory
            fields.Pointer(); // the device
            fields.Pointer(); // the output
        }
        else if (id != ResizeBuffersStop || (int)fields.UInt32() < 0)
        {
            return false; // another event, or a resize that failed
        }

        fields.Byte(); // the buffers the game asked for
        int buffers = fields.Byte();
        for (int i = 0; i < buffers + 2; i++)
        {
            fields.Pointer(); // the back buffers, the primary and its proxy
        }

        uint width = fields.UInt32();
        uint height = fields.UInt32();
        return fields.Valid && width is > 0 and < 65536 && height is > 0 and < 65536 && objects.AddSwapChain(swapChain, (int)width, (int)height);
    }

    /// <summary>Reads an event's fields one after the other; past the end everything reads 0 and <see cref="Valid"/> turns false.</summary>
    private ref struct Fields(ReadOnlySpan<byte> data, bool narrow)
    {
        private ReadOnlySpan<byte> _rest = data;

        public bool Valid { get; private set; } = true;

        public ulong Pointer() => narrow ? UInt32() : UInt64();

        public ulong UInt64() => Take(8) is { Length: 8 } bytes ? BitConverter.ToUInt64(bytes) : 0;

        public uint UInt32() => Take(4) is { Length: 4 } bytes ? BitConverter.ToUInt32(bytes) : 0;

        public byte Byte() => Take(1) is { Length: 1 } bytes ? bytes[0] : (byte)0;

        private ReadOnlySpan<byte> Take(int count)
        {
            if (_rest.Length < count)
            {
                Valid = false;
                _rest = default;
                return default;
            }

            var taken = _rest[..count];
            _rest = _rest[count..];
            return taken;
        }
    }
}

/// <summary>How much memory a Direct3D 11 texture takes, from its format and size (its events don't say; the driver's own padding isn't counted).</summary>
public static class TextureFormats
{
    /// <summary>Bytes of a texture with its mip levels, array slices and samples.</summary>
    public static long Size(uint format, uint width, uint height, uint depth, uint mips, uint array, uint samples)
    {
        var (bits, block) = Layout(format);
        double total = 0;
        double w = width, h = height, d = depth;
        for (uint mip = 0; mip < Math.Min(mips, 16); mip++)
        {
            double columns = block ? Math.Ceiling(w / 4) * 4 : w;
            double rows = block ? Math.Ceiling(h / 4) * 4 : h;
            total += columns * rows * d * bits / 8;
            (w, h, d) = (Math.Max(1, Math.Floor(w / 2)), Math.Max(1, Math.Floor(h / 2)), Math.Max(1, Math.Floor(d / 2)));
        }

        return (long)Math.Min(total * array * samples, long.MaxValue / 2);
    }

    /// <summary>A DXGI_FORMAT's bits per pixel, and whether it is stored in blocks of 4×4 pixels.</summary>
    public static (int Bits, bool Block) Layout(uint format) => format switch
    {
        >= 1 and <= 4 => (128, false),
        >= 5 and <= 8 => (96, false),
        >= 9 and <= 22 => (64, false),
        >= 23 and <= 47 => (32, false),
        >= 48 and <= 59 => (16, false),
        >= 60 and <= 65 => (8, false),
        66 => (1, false),
        >= 67 and <= 69 => (32, false),
        >= 70 and <= 72 => (4, true),    // BC1
        >= 73 and <= 78 => (8, true),    // BC2, BC3
        >= 79 and <= 81 => (4, true),    // BC4
        >= 82 and <= 84 => (8, true),    // BC5
        85 or 86 => (16, false),
        >= 87 and <= 93 => (32, false),
        >= 94 and <= 99 => (8, true),    // BC6H, BC7
        103 or 106 => (12, false),       // NV12
        115 => (16, false),
        _ => (32, false),
    };
}
