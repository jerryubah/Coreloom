using System.Text.Json;
using System.Text.Json.Serialization;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;

namespace Coreloom.Core.Tests;

/// <summary>2.1.0: the overlay's Compact and Expanded views and what they measure about the game in front.</summary>
public class Release210Tests
{
    private const long Mb = 1024 * 1024;

    // ---- Direct3D's events ------------------------------------------------------------------------------------

    /// <summary>Builds an event's data field by field, with 8-byte pointers or a 32-bit game's 4-byte ones.</summary>
    private sealed class Data(bool narrow = false)
    {
        private readonly List<byte> _bytes = [];

        public Data P(ulong value)
        {
            _bytes.AddRange(narrow ? BitConverter.GetBytes((uint)value) : BitConverter.GetBytes(value));
            return this;
        }

        public Data U(params uint[] values)
        {
            foreach (uint value in values)
            {
                _bytes.AddRange(BitConverter.GetBytes(value));
            }

            return this;
        }

        public Data L(ulong value)
        {
            _bytes.AddRange(BitConverter.GetBytes(value));
            return this;
        }

        public Data B(params byte[] values)
        {
            _bytes.AddRange(values);
            return this;
        }

        public byte[] Bytes => [.. _bytes];
    }

    private static byte[] Heap(ulong id, long size, uint type = 1, ulong own = 0, uint pool = 0, bool narrow = false) =>
        new Data(narrow).P(1).P(id).L((ulong)size).L(65536).U(type, 1, pool, 1, 1, 0x44).P(own).U(0, 0).Bytes;

    /// <summary>A Direct3D 12 resource as Windows describes it; placement 0 placed, 1 committed, 2 a heap's own buffer, 3 reserved.</summary>
    private static byte[] Resource(ulong id, uint placement, long size, uint width = 0, uint height = 1, uint flags = 0, ulong heap = 0, long offset = 0, bool buffer = false, bool narrow = false) =>
        new Data(narrow).P(1).P(id).P(9).U(buffer ? 1u : 3u).L(buffer ? (ulong)size : width).U(height, 1, 1, 1, 1, 28, 1, 0, 0, flags, placement)
            .P(heap).L((ulong)offset).L(65536).L((ulong)size).U(0, 0, 0).P(0).L(0).Bytes;

    private static byte[] SwapChain(ulong id, uint width, uint height, bool narrow = false)
    {
        var data = new Data(narrow).P(id).P(2).P(3).P(0).B(2, 2).P(10).P(11).P(0).P(0).U(width, height, 0, 1, 28);
        return data.Bytes;
    }

    private static bool Read12(GraphicsObjects objects, ushort id, byte[] data, bool narrow = false) => GraphicsEvents.Read(GraphicsEvents.Direct3D12, id, data, narrow, objects);

    [Fact]
    public void Events_AsWindowsSentThem_AreRead()
    {
        // From the probe run on GitHub's Windows machine (2026-12-23): a swap chain of 960×540 with two buffers, and a
        // Direct3D 11 vertex buffer of 48 MB and a BC7 texture of 2048×2048 with 12 mip levels.
        var objects = new GraphicsObjects();
        Assert.True(GraphicsEvents.Read(GraphicsEvents.Dxgi, 12, Convert.FromHexString(
            "6019F0924102000020AEE292410200006025E492410200000000000000000000020298B1DB9241020000F8C8DB924102000000000000000000000000000000000000C00300001C02000000000000010000001C000000"), false, objects));
        Assert.True(GraphicsEvents.Read(GraphicsEvents.Direct3D11, 8, Convert.FromHexString(
            "602FE49279020000E02EE4927902000020E8DF9279020000010000000000000000000003010000000100000001000000010000000000000001000000000000000100000000000000000000000000000000000000F030E4927902000000000000"), false, objects));
        Assert.True(GraphicsEvents.Read(GraphicsEvents.Direct3D11, 14, Convert.FromHexString(
            "6025E49279020000000000000000000020E8DF927902000003000000000000000008000000080000010000000C000000010000006200000001000000000000000800000000000000000000000000000000000000F026E4927902000000000000"), false, objects));

        var summary = objects.Summarize();
        Assert.NotNull(summary);
        Assert.Equal((960, 540), summary.Output);
        Assert.Equal(48 * Mb, summary.Memory[GraphicsMemoryKind.Geometry]);
        Assert.Equal(5_592_432, summary.Memory[GraphicsMemoryKind.Textures]); // 4 MB and its mip levels
        Assert.Null(summary.Render); // no depth buffer
        Assert.Equal(0, summary.Pipelines);
        Assert.Equal(2, summary.Resources);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // a 32-bit game's pointers
    public void Direct3D12_MemoryByKind_CountsEveryByteOnce(bool narrow)
    {
        var objects = new GraphicsObjects();
        void Add(ushort id, byte[] data) => Assert.True(Read12(objects, id, data, narrow));

        // Committed: a texture, a vertex buffer, an acceleration structure, and upload and read-back buffers in system memory.
        Add(GraphicsEvents.ResourceRundown, Resource(100, 1, 20 * Mb, 2048, 2048, narrow: narrow));
        Add(GraphicsEvents.HeapRundown, Heap(200, 20 * Mb, own: 100, narrow: narrow));
        Add(GraphicsEvents.HeapRundown, Heap(201, 48 * Mb, own: 101, narrow: narrow));
        Add(GraphicsEvents.ResourceRundown, Resource(101, 1, 48 * Mb, buffer: true, narrow: narrow));
        Add(GraphicsEvents.ResourceRundown, Resource(102, 1, 24 * Mb, flags: 0x104, buffer: true, narrow: narrow));
        Add(GraphicsEvents.HeapRundown, Heap(202, 24 * Mb, own: 102, narrow: narrow));
        Add(GraphicsEvents.ResourceRundown, Resource(103, 1, 16 * Mb, buffer: true, narrow: narrow));
        Add(GraphicsEvents.HeapRundown, Heap(203, 16 * Mb, type: 2, own: 103, narrow: narrow));
        Add(GraphicsEvents.ResourceRundown, Resource(104, 1, 4 * Mb, buffer: true, narrow: narrow));
        Add(GraphicsEvents.HeapRundown, Heap(204, 4 * Mb, type: 3, own: 104, narrow: narrow));

        // A heap of 64 MB with a target and a texture, and another texture over the first one's memory.
        Add(GraphicsEvents.HeapStart, Heap(300, 64 * Mb, own: 301, narrow: narrow));
        Add(GraphicsEvents.ResourceStart, Resource(301, 2, 64 * Mb, buffer: true, narrow: narrow)); // the runtime's own
        Add(GraphicsEvents.ResourceStart, Resource(302, 0, 20 * Mb, 2560, 1440, flags: 0x1, heap: 300, narrow: narrow));
        Add(GraphicsEvents.ResourceStart, Resource(303, 0, 20 * Mb, 2048, 2048, heap: 300, offset: 32 * Mb, narrow: narrow));
        Add(GraphicsEvents.ResourceStart, Resource(304, 0, 24 * Mb, 2048, 2048, heap: 300, offset: 32 * Mb, narrow: narrow));

        // A streamed texture and the pool its tiles come from.
        Add(GraphicsEvents.ResourceStart, Resource(400, 3, 256 * Mb, 8192, 8192, narrow: narrow));
        Add(GraphicsEvents.HeapStart, Heap(401, 32 * Mb, own: 402, narrow: narrow));
        Add(GraphicsEvents.ResourceStart, Resource(402, 2, 32 * Mb, buffer: true, narrow: narrow));

        // A buffer in graphics memory the processor writes to (a GPU upload heap).
        Add(GraphicsEvents.ResourceStart, Resource(500, 1, 8 * Mb, buffer: true, narrow: narrow));
        Add(GraphicsEvents.HeapStart, Heap(501, 8 * Mb, type: 5, own: 500, narrow: narrow));

        var memory = objects.Summarize()!.Memory;
        Assert.Equal((20 + 24) * Mb, memory[GraphicsMemoryKind.Textures]); // the two textures at one place count once
        Assert.Equal(20 * Mb, memory[GraphicsMemoryKind.RenderTargets]);
        Assert.Equal(48 * Mb, memory[GraphicsMemoryKind.Geometry]); // not the upload and read-back buffers
        Assert.Equal(24 * Mb, memory[GraphicsMemoryKind.RayTracing]);
        Assert.Equal(32 * Mb, memory[GraphicsMemoryKind.Streamed]);
        Assert.Equal(8 * Mb, memory[GraphicsMemoryKind.Copies]);

        // Released again.
        Add(GraphicsEvents.ResourceStop, Resource(100, 1, 20 * Mb, 2048, 2048, narrow: narrow));
        Add(GraphicsEvents.HeapStop, Heap(200, 20 * Mb, own: 100, narrow: narrow));
        Assert.Equal(24 * Mb, objects.Summarize()!.Memory[GraphicsMemoryKind.Textures]);
    }

    [Fact]
    public void Pipelines_AreCounted_AsTheyComeAndGo()
    {
        var objects = new GraphicsObjects();
        for (ulong i = 1; i <= 5; i++)
        {
            Assert.True(Read12(objects, GraphicsEvents.PipelineRundown, new Data().P(1).P(i).Bytes));
        }

        Assert.False(Read12(objects, GraphicsEvents.PipelineStart, new Data().P(1).P(5).Bytes)); // listed and made: once
        Assert.True(Read12(objects, GraphicsEvents.StateObjectStart, new Data().P(1).P(9).Bytes));
        Assert.True(Read12(objects, GraphicsEvents.PipelineStop, new Data().P(1).P(2).Bytes));
        Assert.Equal(5, objects.Summarize()!.Pipelines);
        objects.Clear();
        Assert.Null(objects.Summarize());
    }

    [Fact]
    public void ShortOrOtherEvents_AreLeftOut()
    {
        var objects = new GraphicsObjects();
        Assert.False(Read12(objects, GraphicsEvents.ResourceStart, Resource(1, 1, Mb, 64, 64)[..60]));
        Assert.False(Read12(objects, 94, new Data().P(1).P(2).Bytes));
        Assert.False(GraphicsEvents.Read(GraphicsEvents.Direct3D11, 18, new byte[64], false, objects));
        Assert.False(GraphicsEvents.Read(PresentEvents.D3D9Provider, 1, new byte[64], false, objects));
        Assert.False(GraphicsEvents.Read(GraphicsEvents.Dxgi, PresentEvents.DxgiPresentStart, new byte[64], false, objects));
        Assert.False(GraphicsEvents.Read(GraphicsEvents.Dxgi, GraphicsEvents.ResizeBuffersStop, new Data().P(1).U(0x887A0001).B(2, 2).P(0).P(0).P(0).P(0).U(100, 100).Bytes, false, objects)); // failed
        Assert.Null(objects.Summarize((1920, 1080)));
    }

    [Fact]
    public void OnlyTheObjectsOwnEvents_AreAskedFor()
    {
        foreach (var provider in GraphicsEvents.Providers)
        {
            Assert.InRange(provider.EventIds.Count, 1, PresentEvents.MaxFilteredIds);
            Assert.NotEqual(0UL, provider.AnyKeywords & 0xFFFF);
        }

        // Never what the runtimes write while drawing: command lists, markers, presents.
        var direct3D12 = GraphicsEvents.Providers.Single(p => p.Provider == GraphicsEvents.Direct3D12);
        Assert.DoesNotContain(direct3D12.EventIds, id => id is 50 or 52 or 53 or 54 or 139 or 141);
        Assert.Equal(0x84UL, direct3D12.AllKeywords & 0xFFFF);
        Assert.DoesNotContain(GraphicsEvents.Providers.Single(p => p.Provider == GraphicsEvents.Dxgi).EventIds, id => id is 42 or 55);
        Assert.Equal([0x92, 0x10, 0, 0], GraphicsEvents.ProcessFilter(4242));
    }

    // ---- The resolution a game renders at -----------------------------------------------------------------------

    private static GraphicsResource Target(int width, int height, bool depth = false) =>
        new(GraphicsMemoryKind.RenderTargets, true, width, height, 1, depth, true, 0, 0, Mb, true, GraphicsPlacement.Committed);

    [Fact]
    public void RenderSize_IsTheDepthBufferMostIsDrawnWith()
    {
        // DLSS Quality at 3440×1440: the scene at 2288×960, a shadow map, half-size smoke, and post-processing at the output's size.
        GraphicsResource[] upscaled =
        [
            Target(2288, 960, depth: true), Target(2288, 960), Target(2288, 960), Target(2288, 960), Target(2288, 960),
            Target(4096, 4096, depth: true), Target(1144, 480, depth: true), Target(1144, 480),
            Target(3440, 1440), Target(3440, 1440), Target(3440, 1440), Target(3440, 1440), Target(3440, 1440), Target(3440, 1440), Target(3440, 1440),
        ];
        Assert.Equal((2288, 960), GraphicsObjects.RenderSize(upscaled, (3440, 1440)));

        // At native resolution, with a half-size depth buffer too.
        GraphicsResource[] native = [Target(2560, 1440, depth: true), Target(2560, 1440), Target(2560, 1440), Target(1280, 720, depth: true), Target(1280, 720)];
        Assert.Equal((2560, 1440), GraphicsObjects.RenderSize(native, (2560, 1440)));

        // Nothing shaped like the output: unknown, not a guess.
        Assert.Null(GraphicsObjects.RenderSize([Target(2048, 2048, depth: true), Target(2560, 1440)], (2560, 1440)));
        Assert.Null(GraphicsObjects.RenderSize(upscaled, (0, 0)));
    }

    [Fact]
    public void Summary_SaysWhetherSomethingUpscales_AndUsesTheWindowWithoutASwapChain()
    {
        var objects = new GraphicsObjects();
        objects.AddResource(1, Target(2560, 1440, depth: true));
        objects.AddResource(2, Target(2560, 1440));
        var summary = objects.Summarize((3840, 2160))!;
        Assert.Equal(((3840, 2160), (2560, 1440)), (summary.Output!.Value, summary.Render!.Value));
        Assert.True(summary.Upscaled);
        Assert.Equal(0.667, summary.RenderScale!.Value, 3);

        // A swap chain says it better than the window, and the largest one is the game's.
        objects.AddSwapChain(7, 320, 200);
        objects.AddSwapChain(8, 2560, 1440);
        summary = objects.Summarize((3840, 2160))!;
        Assert.Equal((2560, 1440), summary.Output);
        Assert.False(summary.Upscaled);
    }

    [Theory]
    [InlineData(28u, 1920u, 1080u, 1u, 8_294_400L)]     // RGBA8
    [InlineData(10u, 1920u, 1080u, 1u, 16_588_800L)]    // RGBA16F
    [InlineData(71u, 1024u, 1024u, 1u, 524_288L)]       // BC1
    [InlineData(98u, 1024u, 1024u, 11u, 1_398_128L)]    // BC7 with all its mip levels (the smallest take a whole block)
    [InlineData(45u, 100u, 100u, 1u, 40_000L)]          // D24S8
    public void TextureSizes_FollowTheirFormats(uint format, uint width, uint height, uint mips, long expected) =>
        Assert.Equal(expected, TextureFormats.Size(format, width, height, 1, mips, 1, 1));

    // ---- Frames ---------------------------------------------------------------------------------------------------

    [Fact]
    public void FrameRates_KnowTheLastMinutesSlowestFrames()
    {
        const long Second = 10_000_000;
        var tracker = new FrameRateTracker(Second);
        long t = Second;
        for (int i = 0; i < 100 * 50; i++) // 50 s at 100 FPS, a 60 ms frame early on
        {
            t += i == 500 ? 600_000 : 100_000;
            tracker.OnPresent(1, t);
        }

        var stats = tracker.Get(1, t)!.Value;
        Assert.Equal(100, stats.Fps, 0);
        Assert.Equal(100, stats.LowFps, 0); // the slow frame is more than ten seconds old
        Assert.Equal(60, stats.LongestMilliseconds, 1);
        Assert.Equal(1000 / 20.0, stats.VeryLowFps, 0); // the slowest 5 of 5,000: 60 ms and four of 10 ms

        for (int i = 0; i < 100 * 20; i++) // 20 s more: it is over a minute ago
        {
            t += 100_000;
            tracker.OnPresent(1, t);
        }

        stats = tracker.Get(1, t)!.Value;
        Assert.Equal(10, stats.LongestMilliseconds, 1);
        Assert.Equal(100, stats.VeryLowFps, 0);
    }

    [Fact]
    public void ALoadingScreen_IsNotALongFrame_AndFramesOutOfOrderAreNeither()
    {
        const long Second = 10_000_000;
        var tracker = new FrameRateTracker(Second);
        long t = Second;
        for (int i = 0; i < 400; i++)
        {
            t += i == 200 ? 5 * Second : 100_000; // five seconds without a frame
            if (i % 50 == 10)
            {
                tracker.OnPresent(1, t + 100_000); // the next frame's event comes first
                tracker.OnPresent(1, t);
                t += 100_000;
            }
            else
            {
                tracker.OnPresent(1, t);
            }
        }

        Assert.Equal(10, tracker.Get(1, t)!.Value.LongestMilliseconds, 1);
    }

    private static FrameRateStats Rate(double fps) => new(fps, 1000 / fps, fps * 0.8, (int)fps, fps * 0.7, 1500 / fps);

    [Fact]
    public void OwnFrames_ComeFromReflexMarkers_ThenFrameTypes_AndOnlyWhileFramesAreGenerated()
    {
        // DLSS 2×: 66 shown over 33 of the game's own.
        var dlss = GameFrames.From(Rate(66), Rate(33), null, null)!.Value;
        Assert.Equal((2, OwnFrameSource.Reflex, true), (dlss.Factor, dlss.Source, dlss.Generating));
        Assert.Equal(33, dlss.Rendered.Fps);
        Assert.Equal(30.3, dlss.Rendered.FrameTimeMilliseconds, 1);
        Assert.Equal(4, GameFrames.From(Rate(103), Rate(26), null, null)!.Value.Factor);

        // Reflex without frame generation: the frames shown are the game's own.
        var plain = GameFrames.From(Rate(100), Rate(99), null, null)!.Value;
        Assert.Equal((false, OwnFrameSource.Shown), (plain.Generating, plain.Source));
        Assert.Equal(100, plain.Rendered.Fps);

        // FSR 3 by its frame types.
        var insight = new FrameInsight(120, 60, RenderedFrameSource.FrameTypes, 2, null, null);
        var fsr = GameFrames.From(Rate(120), null, insight, Rate(60))!.Value;
        Assert.Equal((2, OwnFrameSource.FrameTypes, 60.0), (fsr.Factor, fsr.Source, fsr.Rendered.Fps));

        // Generated by the display hardware: PresentMon sees four frames for each the game hands over.
        var hidden = GameFrames.From(Rate(30), Rate(30), new FrameInsight(120, 30, RenderedFrameSource.ReflexMarkers, 4, null, null), null)!.Value;
        Assert.Equal((4, 120.0), (hidden.Factor, hidden.Shown.Fps));

        Assert.Null(GameFrames.From(null, Rate(30), null, null));
    }

    [Fact]
    public void Technologies_AreKnownByTheirFiles_AndNameTheGenerator()
    {
        var streamline = GameTechnologies.None.With("nvngx_dlss.dll").With("sl.dlss_g.dll").With("game.exe");
        Assert.Equal((true, true, false), (streamline.Dlss, streamline.DlssFrames, streamline.Fsr));
        var both = streamline.With("amd_fidelityfx_dx12.dll").With("LIBXESS.DLL");
        Assert.Equal((true, true, true, false), (both.Fsr, both.FsrFrames, both.Xess, both.XessFrames));

        Assert.Equal(FrameGenerator.Dlss, both.Generator(OwnFrameSource.Reflex, null, cardHasDlssFrames: true));
        Assert.Equal(FrameGenerator.Fsr, both.Generator(OwnFrameSource.Reflex, null, cardHasDlssFrames: false)); // an AMD or older card can't be using DLSS
        Assert.Equal(FrameGenerator.Xess, both.Generator(OwnFrameSource.FrameTypes, "Intel XeSS-FG", true));
        Assert.Equal(FrameGenerator.Afmf, GameTechnologies.None.Generator(OwnFrameSource.FrameTypes, "AMD_AFMF", false));
        Assert.Equal(FrameGenerator.Unknown, GameTechnologies.None.Generator(OwnFrameSource.Reflex, null, true));
        Assert.Equal("DLSS 4×", GameTechnologies.Label(FrameGenerator.Dlss, 4));
        Assert.Equal("2× frame gen", GameTechnologies.Label(FrameGenerator.Unknown, 2));
    }

    [Fact]
    public void AGamesFolder_IsTheLibrarys_OrTheOneUnderItsStore()
    {
        string[] library = [@"D:\Games\Big Game", @"D:\Games"];
        Assert.Equal(@"D:\Games\Big Game", GameFiles.RootOf(@"D:\Games\Big Game\bin\x64\game.exe", library));
        Assert.Equal(@"C:\Steam\steamapps\common\Racer", GameFiles.RootOf(@"C:\Steam\steamapps\common\Racer\Racer\Binaries\Win64\Racer-Win64-Shipping.exe", []));
        Assert.Equal(@"E:\Stuff\Racer", GameFiles.RootOf(@"E:\Stuff\Racer\Project\Binaries\Win64\Racer.exe", []));
        Assert.Equal(@"E:\Stuff\Old", GameFiles.RootOf(@"E:\Stuff\Old\old.exe", []));
        Assert.Null(GameFiles.RootOf(null, library));
        Assert.Null(GameFiles.RootOf(@"C:\Windows\explorer.exe", library)); // never all of Windows

        string folder = Path.Combine(Path.GetTempPath(), "coreloom-game-" + Guid.NewGuid().ToString("N"));
        string plugin = Path.Combine(folder, "Engine", "Plugins", "Runtime", "Nvidia", "DLSS", "Binaries", "ThirdParty", "Win64"); // as Unreal has it
        Directory.CreateDirectory(plugin);
        File.WriteAllText(Path.Combine(plugin, "nvngx_dlssg.dll"), string.Empty);
        File.WriteAllText(Path.Combine(folder, "libxess.dll"), string.Empty);
        try
        {
            Assert.Equal(GameTechnologies.None with { DlssFrames = true, Xess = true }, GameFiles.FindIn(folder));
            Assert.Equal(GameTechnologies.None, GameFiles.FindIn(Path.Combine(folder, "missing")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- What limits the frame rate -------------------------------------------------------------------------------

    private static FrameLimitInputs Limits(double gpu, double thread = 40, double fps = 90, int cap = 0, int hz = 240, double? scale = null, long used = 10, long budget = 14, bool generating = false, GameTechnologies? ships = null) =>
        new(gpu, 50, thread, new GameVideoMemory(used, budget, 1, 10), fps, cap, hz, generating, scale, ships ?? GameTechnologies.None);

    [Fact]
    public void TheLimit_GoesByWhatIsMeasured_WithATipThatFits()
    {
        Assert.Equal(FrameLimitKind.GraphicsCard, FrameLimits.Judge(Limits(99)));
        Assert.Equal(FrameLimitKind.Processor, FrameLimits.Judge(Limits(60, thread: 97)));
        Assert.Equal(FrameLimitKind.GraphicsMemory, FrameLimits.Judge(Limits(99, used: 14, budget: 14)));
        Assert.Equal(FrameLimitKind.FrameCap, FrameLimits.Judge(Limits(70, fps: 116, cap: 116)));
        Assert.Equal(FrameLimitKind.Refresh, FrameLimits.Judge(Limits(70, fps: 239.4)));
        Assert.Equal(FrameLimitKind.None, FrameLimits.Judge(Limits(70)));
        Assert.Equal(FrameLimitKind.None, FrameLimits.Judge(Limits(99, fps: 0)));

        var dlss = GameTechnologies.None with { Dlss = true, DlssFrames = true };
        Assert.Contains("Turn on DLSS", FrameLimits.Tip(FrameLimitKind.GraphicsCard, Limits(99, ships: dlss)));
        Assert.Contains("faster upscaling mode", FrameLimits.Tip(FrameLimitKind.GraphicsCard, Limits(99, scale: 0.67, ships: dlss)));
        Assert.Contains("Frame generation helps", FrameLimits.Tip(FrameLimitKind.Processor, Limits(60, ships: dlss)));
        Assert.DoesNotContain("Frame generation", FrameLimits.Tip(FrameLimitKind.Processor, Limits(60, ships: dlss, generating: true)));
        foreach (var kind in Enum.GetValues<FrameLimitKind>())
        {
            Assert.False(string.IsNullOrWhiteSpace(FrameLimits.Title(kind)));
            Assert.False(string.IsNullOrWhiteSpace(FrameLimits.Tip(kind, Limits(50))));
        }
    }

    // ---- The graph --------------------------------------------------------------------------------------------------

    private static FrameTimeReader Steady(double ms) => (Span<double> buffer, out double age) =>
    {
        age = 0;
        buffer.Fill(ms);
        return buffer.Length;
    };

    [Fact]
    public void TheGraph_KeepsTheScaleItIsGiven()
    {
        var model = new FrameGraphModel();
        Assert.True(model.Update(Steady(30), 0, 0.016, 41.7));
        Assert.Equal(41.7, model.Scale, 3);
        for (int i = 0; i < 200; i++)
        {
            model.Update(Steady(12), 0, 0.05, 20.8);
        }

        Assert.Equal(20.8, model.Scale, 1);
        model.Clear();
        model.Update(Steady(12), 0, 0.016);
        Assert.Equal(24, model.Scale, 1); // by itself again: twice the typical frame
    }

    [Fact]
    public void TheGraph_IsCutToThePanelsCorners_AndHasNoBaselineThere()
    {
        const int W = 200, H = 60;
        var model = new FrameGraphModel();
        model.Update(Steady(10), 0, 0.016);
        uint[] square = new uint[W * H], round = new uint[W * H];
        var raster = new FrameGraphRaster();
        raster.Draw(square, W, H, model, new FrameGraphLook(0x5B8CFF, 1, 1));
        raster.Draw(round, W, H, model, new FrameGraphLook(0x5B8CFF, 1, 1, 16));

        Assert.NotEqual(0u, square[(H - 1) * W]);
        Assert.Equal(0u, round[(H - 1) * W]);             // the corners themselves are clear
        Assert.Equal(0u, round[(H * W) - 1]);
        Assert.Equal(square[(30 * W) + 100], round[(30 * W) + 100]); // the rest is as before
        Assert.Equal(square[(H - 17) * W], round[(H - 17) * W]);

        // With nothing to draw it stays empty along the edge.
        model.Clear();
        raster.Draw(round, W, H, model, new FrameGraphLook(0x5B8CFF, 1, 1, 16));
        Assert.All(round, p => Assert.Equal(0u, p));
    }

    // ---- Settings ----------------------------------------------------------------------------------------------------

    [Fact]
    public void TheViews_KeepTheirOwnReadings_AndOldSettingsKeepTheirLines()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

        // Settings saved by 2.0.0: Compact, with the chosen lines still there under Lines.
        var old = JsonSerializer.Deserialize<OverlaySettings>("""{"enabled":true,"items":["fps","gpu-temp","ram"],"revision":2,"size":"Expanded"}""", options)!.Normalize();
        Assert.Equal(OverlayView.Compact, old.View);
        Assert.Equal(["fps", "gpu-temp", "ram"], old.ItemsFor(OverlayView.Lines));
        Assert.Equal(OverlayCatalog.CompactDefaults(), old.CompactItems);
        Assert.Equal(OverlayCatalog.ExpandedDefaults(), old.ExpandedItems);
        Assert.Equal(OverlaySize.Expanded, old.Size); // the size of that name is untouched
        Assert.False(old.Suggestions);

        var broken = new OverlaySettings { View = (OverlayView)9, CompactItems = null!, ExpandedItems = ["fps", "nonsense", "fps"] }.Normalize();
        Assert.Equal(OverlayView.Compact, broken.View);
        Assert.Equal(OverlayCatalog.CompactDefaults(), broken.CompactItems);
        Assert.Equal(["fps"], broken.ExpandedItems);
        Assert.Equal([], new OverlaySettings { CompactItems = [] }.Normalize().CompactItems); // nothing chosen stays nothing
    }

    [Fact]
    public void TheCatalog_KnowsWhatIsAboutTheGame()
    {
        Assert.All(OverlayCatalog.CompactDefaults().Concat(OverlayCatalog.ExpandedDefaults()), id => Assert.Contains(OverlayCatalog.All, i => i.Id == id));
        Assert.Equal(OverlayCatalog.Normalize(OverlayCatalog.ExpandedDefaults()), OverlayCatalog.ExpandedDefaults());
        Assert.True(OverlayCatalog.IsGame(OverlayCatalog.Resolution));
        Assert.True(OverlayCatalog.IsInGameOnly(OverlayCatalog.Pipelines));
        Assert.False(OverlayCatalog.IsInGameOnly(OverlayCatalog.GpuLoad));
        Assert.True(OverlayCatalog.IsSensor(OverlayCatalog.CopiedPerFrame));
        Assert.False(OverlayCatalog.IsSensor(OverlayCatalog.GameCpu));
        Assert.DoesNotContain(OverlayCatalog.All, i => OverlayCatalog.OnMac(i.Id) && OverlayCatalog.IsInGameOnly(i.Id));
        Assert.DoesNotContain(OverlayCatalog.Defaults(), OverlayCatalog.IsInGameOnly); // the lines out of the box are as they were
    }

    [Fact]
    public void TheHotkeyWithCtrl_SwitchesTheView_OrWithAltWhenItHasCtrl()
    {
        Assert.Equal(HotkeyModifiers.Control, Hotkeys.SwitchModifier(HotkeyModifiers.None));
        Assert.Equal(HotkeyModifiers.Control, Hotkeys.SwitchModifier(HotkeyModifiers.Alt));
        Assert.Equal(HotkeyModifiers.Alt, Hotkeys.SwitchModifier(HotkeyModifiers.Control | HotkeyModifiers.Shift));
        Assert.Equal(HotkeyModifiers.None, Hotkeys.SwitchModifier(HotkeyModifiers.Control | HotkeyModifiers.Alt));
    }

    [Fact]
    public void HeldKeys_ComeFromTheKeyEvents_SoAQuickPressCounts()
    {
        var keys = new HeldModifiers();
        var t = TimeSpan.FromSeconds(100);
        keys.OnKey(0xA2, true, t); // left Ctrl; by the time End's event is read, Windows says it's up again
        Assert.Equal(HotkeyModifiers.Control, keys.Held(HotkeyModifiers.None, t));
        keys.OnKey(0x23, true, t); // End is no modifier
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, keys.Held(HotkeyModifiers.Shift, t));
        keys.OnKey(0xA2, false, t);
        Assert.Equal(HotkeyModifiers.None, keys.Held(HotkeyModifiers.None, t));

        // Held for long, Windows says so itself; a release that was missed (Ctrl + Alt + Del) is forgotten.
        keys.OnKey(0x11, true, t);
        Assert.Equal(HotkeyModifiers.Control, keys.Held(HotkeyModifiers.Control, t + TimeSpan.FromSeconds(30)));
        Assert.Equal(HotkeyModifiers.None, keys.Held(HotkeyModifiers.None, t + TimeSpan.FromSeconds(2)));
    }
}
