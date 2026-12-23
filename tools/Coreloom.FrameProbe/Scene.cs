using System.Runtime.InteropServices;
using System.Text;

namespace Coreloom.FrameProbe;

/// <summary>
/// <c>--scene</c> (for the overlay's game readings): makes the graphics objects a game makes, so what Coreloom reads about
/// them from Windows' Direct3D events can be compared with what was really created. The "game" renders at two thirds of
/// its window (a 640×360 depth buffer and color target for a 960×540 window), as with DLSS or FSR Quality. What it made
/// is reported as scene_… lines (bytes, counts and sizes).
/// </summary>
internal static unsafe class Scene
{
    public const int RenderWidth = 640, RenderHeight = 360;
    private const long Mb = 1024 * 1024;

    private static void* Vt(IntPtr instance, int slot) => (*(void***)instance)[slot];

    private static void Ok(int hr, string what)
    {
        if (hr < 0)
        {
            throw new InvalidOperationException($"{what} failed (0x{hr:X8})");
        }
    }

    // ---- Direct3D 12 ------------------------------------------------------------------------------------------

    private static readonly Guid ResourceId = new("696442be-a72e-4059-bc79-5b5c98040fad");
    private static readonly Guid HeapId = new("6b3b2502-6e51-45b3-90ee-9884265e8df3");
    private static readonly Guid RootSignatureId = new("c54a6b66-72df-4ee8-8be5-a946a1429214");
    private static readonly Guid PipelineId = new("765a30f3-f624-4c6f-a828-ace948622445");

    /// <summary>D3D12_RESOURCE_DESC (56 bytes): a 2D texture, or a buffer when <paramref name="height"/> is 0.</summary>
    private static void Describe(byte* desc, long width, int height, int mips, int format, uint flags, uint layout = 0)
    {
        new Span<byte>(desc, 56).Clear();
        bool buffer = height == 0;
        *(uint*)(desc + 0) = buffer ? 1u : 3u; // BUFFER, TEXTURE2D
        *(ulong*)(desc + 16) = (ulong)width;
        *(uint*)(desc + 24) = buffer ? 1u : (uint)height;
        *(ushort*)(desc + 28) = 1;
        *(ushort*)(desc + 30) = (ushort)mips;
        *(int*)(desc + 32) = format;
        *(uint*)(desc + 36) = 1;
        *(uint*)(desc + 44) = buffer ? 1u : layout; // ROW_MAJOR for buffers
        *(uint*)(desc + 48) = flags;
    }

    private static IntPtr Committed(IntPtr device, uint heapType, byte* desc, uint state)
    {
        uint* heap = stackalloc uint[5] { heapType, 0, 0, 0, 0 };
        var id = ResourceId;
        IntPtr resource;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, uint, void*, uint, void*, Guid*, IntPtr*, int>)Vt(device, 27))(device, heap, 0, desc, state, null, &id, &resource), "CreateCommittedResource");
        return resource;
    }

    private static IntPtr Heap(IntPtr device, long size, uint flags)
    {
        byte* desc = stackalloc byte[48];
        new Span<byte>(desc, 48).Clear();
        *(ulong*)desc = (ulong)size;
        *(uint*)(desc + 8) = 1; // DEFAULT
        *(uint*)(desc + 40) = flags;
        var id = HeapId;
        IntPtr heap;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int>)Vt(device, 28))(device, desc, &id, &heap), "CreateHeap");
        return heap;
    }

    private static IntPtr Placed(IntPtr device, IntPtr heap, long offset, byte* desc, uint state)
    {
        var id = ResourceId;
        IntPtr resource;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, ulong, void*, uint, void*, Guid*, IntPtr*, int>)Vt(device, 29))(device, heap, (ulong)offset, desc, state, null, &id, &resource), "CreatePlacedResource");
        return resource;
    }

    public static void Direct3D12(IntPtr device, StringBuilder report)
    {
        byte* desc = stackalloc byte[56];

        // The render-size targets: depth (D32) and color (RGBA16F), and an output-size color target.
        Describe(desc, RenderWidth, RenderHeight, 1, 40, 0x2);
        Committed(device, 1, desc, 0x10);
        Describe(desc, RenderWidth, RenderHeight, 1, 10, 0x1);
        Committed(device, 1, desc, 0x4);
        Describe(desc, 960, 540, 1, 10, 0x4);
        Committed(device, 1, desc, 0x8);
        // A shadow map: a depth buffer that isn't the render size.
        Describe(desc, 2048, 2048, 1, 40, 0x2);
        Committed(device, 1, desc, 0x10);

        // Textures: three committed (2048×2048 RGBA8 with mips, about 22 MB each), and a 64 MB heap with two placed, the
        // second twice at the same place (aliasing).
        Describe(desc, 2048, 2048, 0, 28, 0);
        for (int i = 0; i < 3; i++)
        {
            Committed(device, 1, desc, 0);
        }

        IntPtr textures = Heap(device, 64 * Mb, 0x4 | 0x40);
        Placed(device, textures, 0, desc, 0);
        Placed(device, textures, 32 * Mb, desc, 0);
        Placed(device, textures, 32 * Mb, desc, 0);

        // Geometry: a 48 MB vertex buffer; an upload buffer of 16 MB and a read-back buffer of 4 MB in system memory.
        Describe(desc, 48 * Mb, 0, 1, 0, 0);
        Committed(device, 1, desc, 0);
        Describe(desc, 16 * Mb, 0, 1, 0, 0);
        Committed(device, 2, desc, 0xAC3);
        Describe(desc, 4 * Mb, 0, 1, 0, 0);
        Committed(device, 3, desc, 0x400);
        report.AppendLine("scene_geometry_mb=48");
        report.AppendLine("scene_upload_mb=16");

        // Ray tracing: an acceleration structure's buffer, marked by the state it starts in, and by the resource flag
        // newer games set (either is refused where the machine can't trace rays).
        foreach (var (name, flags, state) in new[] { ("state", 0x4u, 0x400000u), ("flag", 0x4u | 0x100u, 0x400000u) })
        {
            try
            {
                Describe(desc, 24 * Mb, 0, 1, 0, flags);
                Committed(device, 1, desc, state);
                report.AppendLine($"scene_raytracing_{name}_mb=24");
            }
            catch (InvalidOperationException e)
            {
                report.AppendLine($"scene_raytracing_{name}=refused: {e.Message}");
            }
        }

        // A streamed (reserved) texture with a 32 MB pool of tiles nothing is placed in.
        try
        {
            Describe(desc, 8192, 8192, 1, 28, 0, 2 /* 64KB_UNDEFINED_SWIZZLE */);
            var id = ResourceId;
            IntPtr reserved;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, uint, void*, Guid*, IntPtr*, int>)Vt(device, 30))(device, desc, 0, null, &id, &reserved), "CreateReservedResource");
            Heap(device, 32 * Mb, 0x4 | 0x40);
            report.AppendLine("scene_streamed_mb=32");
        }
        catch (InvalidOperationException e)
        {
            report.AppendLine($"scene_streamed=refused: {e.Message}");
        }

        try
        {
            report.AppendLine($"scene_pipelines={Pipelines(device)}");
        }
        catch (Exception e) when (e is InvalidOperationException or DllNotFoundException)
        {
            report.AppendLine($"scene_pipelines=failed: {e.Message}");
        }

        report.AppendLine($"scene_render={RenderWidth}x{RenderHeight}");
    }

    /// <summary>
    /// <c>--objects N</c>: as many textures as a big game keeps (small ones, placed in one heap), and what a frame of such a
    /// game does with them: makes one and lets one go, so a hitch while Windows lists them all would show in the frame times.
    /// </summary>
    public sealed class Crowd(IntPtr device, int count)
    {
        private readonly IntPtr _heap = Heap(device, (count + 2L) * 4096, 0x4 | 0x40);
        private IntPtr _streamed;
        private int _turn;

        public void Fill(StringBuilder report)
        {
            for (int i = 0; i < count; i++)
            {
                Make(i);
            }

            report.AppendLine($"scene_objects={count}");
        }

        public void Frame()
        {
            var last = _streamed;
            _streamed = Make(count + (_turn++ % 2));
            if (last != IntPtr.Zero)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Vt(last, 2))(last); // Release
            }
        }

        private IntPtr Make(int slot)
        {
            byte* desc = stackalloc byte[56];
            Describe(desc, 16, 16, 1, 28, 0);
            *(ulong*)(desc + 8) = 4096; // small textures
            return Placed(device, _heap, slot * 4096L, desc, 0);
        }
    }

    /// <summary>Five compute and seven graphics pipelines.</summary>
    private static int Pipelines(IntPtr device)
    {
        byte* rootDesc = stackalloc byte[40];
        new Span<byte>(rootDesc, 40).Clear();
        IntPtr blob, error;
        Ok(D3D12SerializeRootSignature(rootDesc, 1, &blob, &error), "D3D12SerializeRootSignature");
        var rootId = RootSignatureId;
        IntPtr root;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, void*, nuint, Guid*, IntPtr*, int>)Vt(device, 16))(device, 0, Data(blob), Size(blob), &rootId, &root), "CreateRootSignature");

        var pipelineId = PipelineId;
        int made = 0;
        byte* desc = stackalloc byte[656];
        for (int i = 0; i < 5; i++)
        {
            IntPtr cs = Compile($"RWByteAddressBuffer b : register(u0); [numthreads({i + 1},1,1)] void main() {{ }}", "cs_5_0");
            new Span<byte>(desc, 56).Clear();
            *(IntPtr*)desc = root;
            *(IntPtr*)(desc + 8) = (IntPtr)Data(cs);
            *(nuint*)(desc + 16) = Size(cs);
            IntPtr pipeline;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int>)Vt(device, 11))(device, desc, &pipelineId, &pipeline), "CreateComputePipelineState");
            made++;
        }

        IntPtr vs = Compile("float4 main(uint i : SV_VertexID) : SV_Position { return float4(i, 0, 0, 1); }", "vs_5_0");
        for (int i = 0; i < 7; i++)
        {
            IntPtr ps = Compile($"float4 main() : SV_Target {{ return {i}; }}", "ps_5_0");
            new Span<byte>(desc, 656).Clear();
            *(IntPtr*)desc = root;
            *(IntPtr*)(desc + 8) = (IntPtr)Data(vs);
            *(nuint*)(desc + 16) = Size(vs);
            *(IntPtr*)(desc + 24) = (IntPtr)Data(ps);
            *(nuint*)(desc + 32) = Size(ps);
            for (int t = 0; t < 8; t++)
            {
                byte* target = desc + 128 + (40 * t);
                *(uint*)(target + 8) = 2; // ONE, ZERO, ADD for color and alpha; no logic op; write all channels
                *(uint*)(target + 12) = 1;
                *(uint*)(target + 16) = 1;
                *(uint*)(target + 20) = 2;
                *(uint*)(target + 24) = 1;
                *(uint*)(target + 28) = 1;
                *(uint*)(target + 32) = 4;
                target[36] = 15;
            }

            *(uint*)(desc + 448) = 0xFFFFFFFF; // SampleMask
            *(uint*)(desc + 452) = 3; // solid
            *(uint*)(desc + 456) = 1; // no culling
            *(uint*)(desc + 476) = 1; // depth clip
            *(uint*)(desc + 572) = 3; // triangles
            *(uint*)(desc + 576) = 1;
            *(uint*)(desc + 580) = 28;
            *(uint*)(desc + 616) = 1;
            IntPtr pipeline;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int>)Vt(device, 10))(device, desc, &pipelineId, &pipeline), "CreateGraphicsPipelineState");
            made++;
        }

        return made;
    }

    private static IntPtr Compile(string source, string target)
    {
        byte[] text = Encoding.ASCII.GetBytes(source);
        byte[] entry = "main\0"u8.ToArray();
        byte[] model = Encoding.ASCII.GetBytes(target + "\0");
        IntPtr code, error;
        fixed (byte* t = text, e = entry, m = model)
        {
            Ok(D3DCompile(t, (nuint)text.Length, null, null, null, e, m, 0, 0, &code, &error), $"D3DCompile {target}");
        }

        return code;
    }

    private static void* Data(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, void*>)Vt(blob, 3))(blob);

    private static nuint Size(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)Vt(blob, 4))(blob);

    // ---- Direct3D 11 ------------------------------------------------------------------------------------------

    public static void Direct3D11(IntPtr device, StringBuilder report)
    {
        Texture(device, RenderWidth, RenderHeight, 1, 40, 0x40);  // D32, depth-stencil
        Texture(device, RenderWidth, RenderHeight, 1, 10, 0x28);  // RGBA16F, render target and shader resource
        Texture(device, 960, 540, 1, 10, 0x88);                   // unordered access and shader resource
        Texture(device, 2048, 2048, 1, 40, 0x40);                 // a shadow map
        for (int i = 0; i < 4; i++)
        {
            Texture(device, 2048, 2048, 0, 98, 0x8);              // BC7 with mips: 5.3 MB each
        }

        uint* desc = stackalloc uint[6] { 48 * 1024 * 1024, 0, 0x1, 0, 0, 0 }; // a vertex buffer
        IntPtr buffer;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, void*, IntPtr*, int>)Vt(device, 3))(device, desc, null, &buffer), "CreateBuffer");
        report.AppendLine("scene_geometry_mb=48");
        report.AppendLine("scene_textures_mb=21.3");
        report.AppendLine($"scene_render={RenderWidth}x{RenderHeight}");
    }

    private static void Texture(IntPtr device, uint width, uint height, uint mips, uint format, uint bind)
    {
        uint* desc = stackalloc uint[11] { width, height, mips, 1, format, 1, 0, 0, bind, 0, 0 };
        IntPtr texture;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, void*, void*, IntPtr*, int>)Vt(device, 5))(device, desc, null, &texture), "CreateTexture2D");
    }

    [DllImport("d3d12.dll")]
    private static extern int D3D12SerializeRootSignature(void* desc, uint version, IntPtr* blob, IntPtr* error);

    [DllImport("d3dcompiler_47.dll")]
    private static extern int D3DCompile(void* source, nuint size, void* name, void* defines, void* include, void* entry, void* target, uint flags1, uint flags2, IntPtr* code, IntPtr* error);
}
