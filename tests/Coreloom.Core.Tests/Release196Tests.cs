using System.Text;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;

namespace Coreloom.Core.Tests;

/// <summary>1.9.6: real frame rates from the game's Reflex markers, the main swap chain, and drawing inside games.</summary>
public class Release196Tests
{
    // ---- Reflex markers -------------------------------------------------------------------------------------

    /// <summary>TraceLogging event metadata as the ETW extended item carries it: size, a tag byte, the name, the fields.</summary>
    private static byte[] Metadata(string name, params byte[] extensionBytes)
    {
        var body = new List<byte>();
        body.AddRange(extensionBytes.Length == 0 ? [0x00] : extensionBytes);
        body.AddRange(Encoding.UTF8.GetBytes(name));
        body.Add(0);
        body.AddRange(Encoding.UTF8.GetBytes("Marker"));
        body.Add(0);
        body.Add(8); // TlgInUINT32
        body.AddRange(Encoding.UTF8.GetBytes("FrameID"));
        body.Add(0);
        body.Add(10); // TlgInUINT64
        int size = body.Count + 2;
        return [(byte)(size & 0xFF), (byte)(size >> 8), .. body];
    }

    [Fact]
    public void ReflexMarkerEvents_AreRecognisedByName_AndRead()
    {
        Assert.Equal("PCLStatsEvent", ReflexMarkers.EventName(Metadata("PCLStatsEvent")));
        Assert.Equal("ReflexStatsEvent", ReflexMarkers.EventName(Metadata("ReflexStatsEvent", 0x81, 0x02)));
        Assert.True(ReflexMarkers.IsMarkerEvent("PCLStatsEvent"));
        Assert.True(ReflexMarkers.IsMarkerEvent("ReflexStatsEvent"));
        Assert.False(ReflexMarkers.IsMarkerEvent("PCLStatsInput"));
        Assert.Null(ReflexMarkers.EventName([1]));

        byte[] data = [.. BitConverter.GetBytes(ReflexMarkers.SimulationStart), .. BitConverter.GetBytes(4242UL)];
        Assert.Equal((0u, 4242UL), ReflexMarkers.Read(data));
        Assert.Null(ReflexMarkers.Read(data.AsSpan(0, 8)));
        Assert.Equal(new Guid("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB"), ReflexMarkers.Provider);
    }

    [Theory]
    [InlineData(120, 60, 2)]
    [InlineData(118, 61, 2)]
    [InlineData(180, 60, 3)]
    [InlineData(240, 61, 4)]
    [InlineData(80, 60, null)]
    [InlineData(60, 60, null)]
    [InlineData(0, 60, null)]
    public void TheFrameGenerationFactor_IsTheNearestWholeRatio(double shown, double rendered, int? factor) =>
        Assert.Equal(factor, ReflexMarkers.Factor(shown, rendered));

    [Fact]
    public void RealFps_PrefersReflexMarkers_ThenPresentMon_ThenFps()
    {
        var shown = new FrameRateStats(120, 8.3, 100, 120);

        // DLSS Frame Generation 2×: the game makes 60 of the 120 frames; PresentMon (which found nothing) is ignored.
        var dlss = RealFrameRate.From(shown, new FrameRateStats(60, 16.7, 50, 60), new FrameInsight(120, 120, RenderedFrameSource.Presents, null, null, null));
        Assert.Equal((60.0, 2, RealFrameSource.Reflex), (dlss.Fps!.Value, dlss.Factor!.Value, dlss.Source));

        // Multi frame generation 4× on an RTX 50.
        var mfg = RealFrameRate.From(new FrameRateStats(236, 4.2, 200, 236), new FrameRateStats(59, 17, 50, 59), null);
        Assert.Equal(4, mfg.Factor);

        // A Reflex game without frame generation: every frame is its own, so real is FPS's number.
        var plain = RealFrameRate.From(shown, new FrameRateStats(119, 8.4, 100, 119), null);
        Assert.Equal((120.0, (int?)null, RealFrameSource.Reflex), (plain.Fps!.Value, plain.Factor, plain.Source));

        // FSR Frame Generation found by PresentMon's frame types.
        var fsr = RealFrameRate.From(shown, null, new FrameInsight(120, 60, RenderedFrameSource.FrameTypes, 2, null, null));
        Assert.Equal((60.0, 2, RealFrameSource.PresentMon), (fsr.Fps!.Value, fsr.Factor!.Value, fsr.Source));

        // Nothing found: FPS's own number.
        var none = RealFrameRate.From(shown, null, null);
        Assert.Equal((120.0, (int?)null, RealFrameSource.Shown), (none.Fps!.Value, none.Factor, none.Source));
        Assert.Equal(RealFrameSource.None, RealFrameRate.From(null, null, null).Source);
    }

    // ---- The main swap chain --------------------------------------------------------------------------------

    [Fact]
    public void OnlyTheProcesssMainSwapChainCounts()
    {
        var tracker = new FrameRateTracker(1000);
        // 2 s of a game at 100 FPS on swap chain A, with a second swap chain B (a launcher window) at 30 FPS beside it,
        // in the order the events arrive.
        var presents = Enumerable.Range(0, 201).Select(i => (Time: i * 10L, Chain: 0xAUL))
            .Concat(Enumerable.Range(0, 61).Select(i => (Time: 3 + i * 33L, Chain: 0xBUL)))
            .OrderBy(p => p.Time);
        foreach (var (time, chain) in presents)
        {
            tracker.OnPresent(7, time, chain);
        }

        var stats = tracker.Get(7, 2000)!.Value;
        Assert.InRange(stats.Fps, 98, 102); // not 130

        // Without swap chains (0) every frame counts, as before.
        var plain = new FrameRateTracker(1000);
        for (int t = 0; t <= 1000; t += 10)
        {
            plain.OnPresent(1, t);
        }

        Assert.InRange(plain.Get(1, 1000)!.Value.Fps, 98, 102);
    }

    [Fact]
    public void ANewMainSwapChain_TakesOver_WhenTheOldOneStops()
    {
        var tracker = new FrameRateTracker(1000);
        for (int t = 0; t < 1000; t += 10)
        {
            tracker.OnPresent(7, t, 0xA);
        }

        // The game recreated its swap chain (a resolution change): A stops, C runs at 60 FPS.
        for (int t = 1000; t <= 4000; t += 16)
        {
            tracker.OnPresent(7, t, 0xC);
        }

        Assert.InRange(tracker.Get(7, 4000)!.Value.Fps, 58, 64);
    }

    // ---- Drawing inside games -------------------------------------------------------------------------------

    [Fact]
    public void Version197_TurnsDrawingInsideOff_OnceForEveryone()
    {
        var from196 = new OverlaySettings { DrawInsideGames = true, Revision = 1 }.Normalize();
        Assert.False(from196.DrawInsideGames);
        Assert.Equal(2, from196.Revision);
        var chosenSince = new OverlaySettings { DrawInsideGames = true, Revision = 2 }.Normalize();
        Assert.True(chosenSince.DrawInsideGames); // turned on again by hand in 1.9.7: stays on
    }

    [Fact]
    public void DrawingInsideGames_IsOffByDefault_AndTheOwnWindowListIsTidied()
    {
        var settings = new OverlaySettings();
        Assert.False(settings.DrawInsideGames);
        settings.WindowOnlyGames = [@"C:\Games\Valorant\VALORANT-Win64-Shipping.exe", "valorant-win64-shipping.EXE", " ", "game.exe"];
        settings.Normalize();
        Assert.Equal(["VALORANT-Win64-Shipping.exe", "game.exe"], settings.WindowOnlyGames);
    }

    private static readonly string[] Dx11 = ["kernel32.dll", "dxgi.dll", "d3d11.dll", "user32.dll"];

    private static InGameVerdict Judge(string path, string[] modules, string[]? beside = null, bool is64 = true, string[]? library = null,
        OverlaySettings? settings = null) =>
        InGameOverlay.Judge(path, is64, modules, beside ?? ["Game.exe", "Data"], library ?? [], settings ?? new OverlaySettings { DrawInsideGames = true });

    [Fact]
    public void ASteamDirectXGame_IsDrawnInside()
    {
        Assert.Equal(InGameVerdict.Inside, Judge(@"D:\SteamLibrary\steamapps\common\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe", ["dxgi.dll", "D3D12.dll"]));
        Assert.Equal(InGameVerdict.Inside, Judge(@"C:\Program Files\Epic Games\Hades\Hades.exe", Dx11));
    }

    [Fact]
    public void ALibraryGameOutsideAStoreFolder_IsDrawnInside_ButAProgramThatIsNoGame_IsNot()
    {
        string[] library = [@"E:\MyGames\Witcher 3"];
        Assert.Equal(InGameVerdict.Inside, Judge(@"E:\MyGames\Witcher 3\bin\x64_dx12\witcher3.exe", Dx11, library: library));
        Assert.Equal(InGameVerdict.NotAGame, Judge(@"C:\Program Files\Google\Chrome\Application\chrome.exe", Dx11, library: library));
        Assert.Equal(InGameVerdict.NotAGame, Judge(@"E:\MyGamesExtra\tool.exe", Dx11, library: library)); // a folder's prefix isn't the folder
        Assert.Equal(InGameVerdict.NotAGame, Judge("", Dx11));
    }

    [Fact]
    public void GamesWithAntiCheat_KeepTheWindow()
    {
        const string Game = @"C:\Program Files (x86)\Steam\steamapps\common\Apex Legends\r5apex.exe";
        Assert.Equal(InGameVerdict.AntiCheat, Judge(Game, [.. Dx11, "EasyAntiCheat_EOS.dll"]));
        Assert.Equal(InGameVerdict.AntiCheat, Judge(Game, Dx11, beside: ["r5apex.exe", "EasyAntiCheat"]));
        Assert.Equal(InGameVerdict.AntiCheat, Judge(Game, [.. Dx11, "BEClient_x64.dll"]));
        Assert.Equal(InGameVerdict.AntiCheat, Judge(Game, Dx11, beside: ["start_protected_game.exe"]));
        Assert.Equal(InGameVerdict.AntiCheat, Judge(@"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe", [.. Dx11, "vgk.sys"]));
        Assert.Equal(InGameVerdict.AntiCheat, Judge(@"C:\Games\Fortnite\FortniteClient-Win64-Shipping_EAC_EOS.exe", Dx11));
        // Anti-cheat is the reason given even for a 32-bit or non-DirectX game: the window is the answer either way.
        Assert.Equal(InGameVerdict.AntiCheat, Judge(Game, ["opengl32.dll", "BEClient.dll"], is64: false));
    }

    [Fact]
    public void ThirtyTwoBitGames_OtherGraphicsAndTheOwnWindowList_KeepTheWindow()
    {
        const string Game = @"C:\Games\Old\old.exe";
        Assert.Equal(InGameVerdict.ThirtyTwoBit, Judge(Game, Dx11, is64: false));
        Assert.Equal(InGameVerdict.NotDirectX, Judge(Game, ["vulkan-1.dll", "dxgi.dll"]));
        Assert.Equal(InGameVerdict.NotDirectX, Judge(Game, ["d3d9.dll"]));
        Assert.Equal(InGameVerdict.NotDirectX, Judge(Game, ["dxgi.dll"]));

        var settings = new OverlaySettings { DrawInsideGames = true, WindowOnlyGames = ["OLD.EXE"] };
        Assert.Equal(InGameVerdict.WindowOnly, Judge(Game, Dx11, settings: settings));
        Assert.Equal(InGameVerdict.TurnedOff, Judge(Game, Dx11, settings: new OverlaySettings { DrawInsideGames = false }));
    }

    [Fact]
    public void ModulesWithFullPaths_AreJudgedByTheirNames() =>
        Assert.Equal(InGameVerdict.Inside, Judge(@"C:\Games\x\x.exe", [@"C:\Windows\System32\dxgi.dll", @"C:\Windows\System32\d3d11.dll"]));

    [Theory]
    [InlineData(0xC0000005u, true)]  // access violation
    [InlineData(0xC0000409u, true)]  // stack buffer overrun / fail-fast
    [InlineData(0xE06D7363u, true)]  // unhandled C++ exception
    [InlineData(0u, false)]
    [InlineData(1u, false)]
    [InlineData(0xC000013Au, false)] // closed with Ctrl+C
    public void ACrashExitCode_IsToldApart_FromAnOrdinaryExit(uint code, bool crash) => Assert.Equal(crash, InGameOverlay.IsCrash(code));

    [Fact]
    public void EachVerdict_HasALineForTheGamingPage()
    {
        foreach (var verdict in Enum.GetValues<InGameVerdict>())
        {
            string line = InGameOverlay.Describe(verdict, "game.exe");
            Assert.Contains("game.exe", line);
            Assert.EndsWith(".", line);
        }

        Assert.Contains("no frames", InGameOverlay.Describe(InGameVerdict.Inside, "game.exe"));
    }
}
