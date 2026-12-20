using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Coreloom.Core.Formatting;
using Coreloom.Core.Health;
using Coreloom.Core.Settings;
using Coreloom.Core.Telemetry;
using Coreloom.Core.Updates;

namespace Coreloom.Core.Tests;

/// <summary>
/// 1.9.9: Overclocking &amp; Undervolting removed (a tuning left by 1.9.6–1.9.8 put back to stock once), other versions
/// in Settings › Updates (with the settings an older version leaves out kept and put back), and the processor's cooler
/// on its health card.
/// </summary>
public class Release199Tests
{
    private static readonly UnitFormatter F = new(culture: CultureInfo.InvariantCulture);
    private readonly MetricCatalog _catalog = new();

    // ---- Overclocking & Undervolting removed ---------------------------------------------------------------------------

    [Fact]
    public void ATuningSavedBy198_IsReadOnce_AndOnlyATunedCardIsReset()
    {
        // What 1.9.8 saved for Jerry's Performance overclock with the fan curve off.
        const string json = """
            { "tuning": { "applied": { "coreOffsetMHz": 300, "memoryOffsetMHz": 2000, "powerPercent": 100, "maxClockMHz": 0 },
              "appliedName": "Performance overclock", "fanCurveEnabled": false, "stabilizer": true, "history": [ { "at": "2026-12-12T18:19:00Z", "text": "SOTTR.exe crashed" } ] } }
            """;
        var settings = SettingsStore.Deserialize(json);
        Assert.NotNull(settings.Tuning);
        Assert.True(settings.Tuning!.NeedsStockReset);
        Assert.Equal("+300 MHz core · +2000 MHz memory", settings.Tuning.Applied!.ToString());

        Assert.False(SettingsStore.Deserialize("""{ "tuning": { "applied": { "coreOffsetMHz": 0, "powerPercent": 100 } } }""").Tuning!.NeedsStockReset);
        Assert.True(SettingsStore.Deserialize("""{ "tuning": { "fanCurveEnabled": true } }""").Tuning!.NeedsStockReset);
        Assert.True(SettingsStore.Deserialize("""{ "tuning": { "applied": { "maxClockMHz": 2700, "coreOffsetMHz": 225 } } }""").Tuning!.NeedsStockReset);
        Assert.Null(SettingsStore.Deserialize("{}").Tuning);

        // Once dealt with, the section is gone from the file.
        settings.Tuning = null;
        Assert.DoesNotContain("\"tuning\"", SettingsStore.Serialize(settings));
    }

    // ---- Other versions --------------------------------------------------------------------------------------------------

    private static ReleaseInfo Release(string version, bool pre = false, bool windows = true, bool mac = true, bool sums = true)
    {
        var assets = new List<ReleaseAsset>();
        var url = new Uri("https://github.com/jerryubah/Coreloom/releases/download/x/y");
        if (windows)
        {
            assets.Add(new ReleaseAsset($"Coreloom-{version}-win-x64-Setup.exe", url, 66_000_000));
            assets.Add(new ReleaseAsset($"Coreloom-{version}-win-x64-Portable.zip", url, 91_000_000));
        }

        if (mac)
        {
            assets.Add(new ReleaseAsset($"Coreloom-{version}-macos-arm64.zip", url, 60_000_000));
        }

        if (sums)
        {
            assets.Add(new ReleaseAsset("SHA256SUMS.txt", url, 900));
        }

        return new ReleaseInfo(SemanticVersion.Parse(version), "v" + version, "Coreloom " + version, "Notes.", new Uri("https://github.com/jerryubah/Coreloom/releases/tag/v" + version),
            new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), pre, assets);
    }

    [Fact]
    public void OtherVersions_AreThePublishedOnesFrom160_ThatThisCopyCanInstall()
    {
        var releases = new[]
        {
            Release("1.9.8"), Release("1.9.9"), Release("1.5.1", mac: false), Release("1.6.0"), Release("2.0.0-beta.1", pre: true),
            Release("1.8.0", sums: false), Release("1.7.0", windows: false), Release("1.9.9"),
        };

        var windows = VersionChoices.Installable(releases, UpdatePackageKind.Installer, includePreReleases: false);
        Assert.Equal(["1.9.9", "1.9.8", "1.6.0"], windows.Select(r => r.Version.ToString()));
        var mac = VersionChoices.Installable(releases, UpdatePackageKind.MacArm64, includePreReleases: true);
        Assert.Equal(["2.0.0-beta.1", "1.9.9", "1.9.8", "1.7.0", "1.6.0"], mac.Select(r => r.Version.ToString()));

        var current = SemanticVersion.Parse("1.9.9");
        Assert.Equal(VersionDirection.Older, VersionChoices.Direction(SemanticVersion.Parse("1.9.6"), current));
        Assert.Equal(VersionDirection.Same, VersionChoices.Direction(current, current));
        Assert.Equal(VersionDirection.Newer, VersionChoices.Direction(SemanticVersion.Parse("2.0.0"), current));

        // Going back skips the newest version (an older Coreloom then stays quiet about it); the newest itself skips nothing.
        Assert.Equal("1.9.9", VersionChoices.SkipAfterInstalling(SemanticVersion.Parse("1.9.6"), windows));
        Assert.Null(VersionChoices.SkipAfterInstalling(SemanticVersion.Parse("1.9.9"), windows));
    }

    [Fact]
    public void AnOlderCoreloom_StaysQuietAboutTheSkippedNewestVersion_ButNotTheNextOne()
    {
        // The checker every version since 1.1.0 runs: the newest release only, quiet when it is the skipped one.
        var older = SemanticVersion.Parse("1.9.6");
        var quiet = new UpdateChecker(older, "jerryubah/Coreloom", (_, _) => Task.FromResult<ReleaseInfo?>(Release("1.9.9")));
        Assert.Equal(UpdateCheckStatus.UpToDate, quiet.CheckAsync(false, "1.9.9").Result.Status);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, quiet.CheckAsync(false, null).Result.Status); // Check for updates still shows it
        var next = new UpdateChecker(older, "jerryubah/Coreloom", (_, _) => Task.FromResult<ReleaseInfo?>(Release("2.0.0")));
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, next.CheckAsync(false, "1.9.9").Result.Status);
    }

    [Fact]
    public async Task TheReleaseList_ComesNewestFirst_WithoutDrafts()
    {
        const string json = """
            [ { "tag_name": "v1.9.8", "name": "Coreloom 1.9.8", "draft": false, "prerelease": false, "html_url": "https://github.com/x/y/releases/tag/v1.9.8", "body": "a", "assets": [] },
              { "tag_name": "v2.0.0", "name": "Coreloom 2.0.0", "draft": true, "prerelease": false, "html_url": "https://github.com/x/y/releases/tag/v2.0.0", "body": "b", "assets": [] },
              { "tag_name": "v1.9.9", "name": "Coreloom 1.9.9", "draft": false, "prerelease": false, "html_url": "https://github.com/x/y/releases/tag/v1.9.9", "body": "c", "assets": [] } ]
            """;
        using var http = new HttpClient(new Answer(json));
        var client = new GitHubReleaseClient(http, "jerryubah/Coreloom", "test");
        var releases = await client.GetReleasesAsync();
        Assert.Equal(["1.9.9", "1.9.8"], releases.Select(r => r.Version.ToString()));
        Assert.Contains("per_page=60", Answer.LastUri!.Query, StringComparison.Ordinal);
    }

    private sealed class Answer(string json) : HttpMessageHandler
    {
        public static Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    [Fact]
    public void SettingsAnOlderVersionLeavesOut_ComeBack_AndItsOwnChangesStay()
    {
        // 1.9.9's settings, kept before going back to 1.6.0.
        var mine = new AppSettings().Normalize();
        mine.Appearance.Accent = "#9E4DFF";
        mine.Appearance.Sidebar.Surface = SidebarSurface.LiquidGlass;
        mine.Appearance.Noise = 30;
        mine.Monitoring.CpuCooler = CoolerKind.Liquid;
        string kept = new JsonObject
        {
            ["version"] = "1.9.9",
            ["settings"] = JsonNode.Parse(SettingsStore.Serialize(mine)),
        }.ToJsonString();

        // What 1.6.0 saved after running: no sidebar, noise or cooler (it doesn't know them), and the accent changed there.
        var older = JsonNode.Parse(SettingsStore.Serialize(mine))!.AsObject();
        older["appearance"]!.AsObject().Remove("sidebar");
        older["appearance"]!.AsObject().Remove("noise");
        older["monitoring"]!.AsObject().Remove("cpuCooler");
        older["appearance"]!["accent"] = "#1AD96B";

        string? merged = KeptSettings.MergeBack(older.ToJsonString(), kept, SemanticVersion.Parse("1.9.9"));
        var back = SettingsStore.Deserialize(merged!);
        Assert.Equal(SidebarSurface.LiquidGlass, back.Appearance.Sidebar.Surface);
        Assert.Equal(30, back.Appearance.Noise);
        Assert.Equal(CoolerKind.Liquid, back.Monitoring.CpuCooler);
        Assert.Equal("#1AD96B", back.Appearance.Accent); // changed in 1.6.0: stays

        // A list the older version only shortened (it drops overlay items it doesn't know) gets them back; a list
        // changed there stays as it is.
        var list = JsonNode.Parse("""{ "overlay": { "items": ["fps", "frame-time", "input-latency", "cpu-fan", "ram"] } }""")!;
        string keptList = new JsonObject { ["version"] = "1.9.9", ["settings"] = list }.ToJsonString();
        Assert.Equal("""["fps","frame-time","input-latency","cpu-fan","ram"]""",
            JsonNode.Parse(KeptSettings.MergeBack("""{ "overlay": { "items": ["fps", "frame-time", "cpu-fan", "ram"] } }""", keptList, SemanticVersion.Parse("1.9.9"))!)!["overlay"]!["items"]!.ToJsonString());
        Assert.Equal("""["fps","gpu-load"]""",
            JsonNode.Parse(KeptSettings.MergeBack("""{ "overlay": { "items": ["fps", "gpu-load"] } }""", keptList, SemanticVersion.Parse("1.9.9"))!)!["overlay"]!["items"]!.ToJsonString());

        // Kept by a newer version than the one running: it waits for that one.
        Assert.Null(KeptSettings.MergeBack(older.ToJsonString(), kept, SemanticVersion.Parse("1.9.8")));
        Assert.Null(KeptSettings.MergeBack(older.ToJsonString(), "not json", SemanticVersion.Parse("1.9.9")));
    }

    [Fact]
    public void KeptSettings_ArePutBackWhenLoaded_AndThenDeleted()
    {
        string folder = Path.Combine(Path.GetTempPath(), "coreloom-kept-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "settings.json");
            var mine = new AppSettings().Normalize();
            mine.Appearance.Noise = 70;
            KeptSettings.Keep(file, SettingsStore.Serialize(mine), SemanticVersion.Parse("1.9.9"));
            Assert.True(File.Exists(KeptSettings.PathFor(file)));

            var older = JsonNode.Parse(SettingsStore.Serialize(mine))!.AsObject();
            older["appearance"]!.AsObject().Remove("noise");
            File.WriteAllText(file, older.ToJsonString());

            // A version without RunningVersion (as in tests and tools) leaves the copy alone.
            Assert.Equal(AppearanceSettings.StandardNoise, new SettingsStore(file).Load().Appearance.Noise);
            Assert.True(File.Exists(KeptSettings.PathFor(file)));

            var loaded = new SettingsStore(file) { RunningVersion = SemanticVersion.Parse("1.9.9") }.Load();
            Assert.Equal(70, loaded.Appearance.Noise);
            Assert.False(File.Exists(KeptSettings.PathFor(file)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- The processor's cooler ------------------------------------------------------------------------------------------

    [Fact]
    public void TheBoardsHeaders_AreSortedForTheCooler()
    {
        // LibreHardwareMonitor 0.9.6's names for an ASRock X870E Nova WiFi.
        Assert.True(CpuCooling.IsCoolerFan("CPU Fan #1"));
        Assert.True(CpuCooling.IsCoolerFan("CPU Fan #2"));
        Assert.False(CpuCooling.IsCoolerFan("AIO Pump"));
        Assert.True(CpuCooling.IsPump("AIO Pump"));
        Assert.True(CpuCooling.IsPump("Water Pump"));
        Assert.False(CpuCooling.IsCoolerFan("Chassis Fan #1"));
        Assert.False(CpuCooling.IsPump("Chassis Fan #1"));
        Assert.True(CpuCooling.IsCoolant("Water In"));
        Assert.True(CpuCooling.IsCoolant("Coolant Temperature"));
        Assert.False(CpuCooling.IsCoolant("Motherboard"));

        Assert.Equal(CoolerKind.Automatic, CpuCooling.Resolve(CoolerKind.Automatic, new CoolerReading(2140, null, null)));
        Assert.Equal(CoolerKind.Liquid, CpuCooling.Resolve(CoolerKind.Automatic, new CoolerReading(1100, 2800, null)));
        Assert.Equal(CoolerKind.Liquid, CpuCooling.Resolve(CoolerKind.Automatic, new CoolerReading(1100, 0, null))); // a pump that has run, now stopped
        Assert.Equal(CoolerKind.Air, CpuCooling.Resolve(CoolerKind.Air, new CoolerReading(1100, 2800, null)));
    }

    private TelemetryFrame Frame(double cpuTemp) =>
        new(1, 1, DateTime.Now, TimeSpan.Zero, new Dictionary<string, MetricSample>(StringComparer.Ordinal)
        {
            [MetricIds.CpuTemperature] = new(cpuTemp, _catalog.Register(new MetricDescriptor(MetricIds.CpuTemperature, "CPU", MetricCategory.Cpu, MetricKind.Temperature), "test")),
        });

    private HealthMonitor Fed(double cpuTemp, CoolerReading cooler)
    {
        var monitor = new HealthMonitor();
        for (int i = 0; i < 5; i++)
        {
            monitor.Record(Frame(cpuTemp), 0, cooler);
        }

        return monitor;
    }

    [Fact]
    public void ALiquidCoolerOnOneCable_IsTheCoolerOnTheCpuFanHeader_NotAFan()
    {
        // Jerry's Liquid Freezer III 420 on its all-in-one cable: one speed, on CPU Fan #1.
        var report = Fed(61, new CoolerReading(2140, null, null, "CPU Fan #1")).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid);
        Assert.Equal(HealthStatus.Excellent, report.Status);
        var cooler = Assert.Single(report.Checks, c => c.Id == "cpu-fan");
        Assert.Equal("Liquid cooler running", cooler.Title);
        Assert.Equal("2,140 RPM on average (CPU Fan #1)", cooler.Detail);
        Assert.DoesNotContain(report.Checks, c => c.Title.Contains("CPU fan", StringComparison.Ordinal));

        // Automatic, with nothing saying which cooler it is: the CPU cooler, never "CPU fan".
        var unknown = Fed(61, new CoolerReading(2140, null, null, "CPU Fan #1")).EvaluateCpu(F, Thresholds.CpuTemperature);
        Assert.Contains(unknown.Checks, c => c is { Title: "CPU cooler spinning", Detail: "2,140 RPM on average (CPU Fan #1)" });

        // Nothing on the header while the processor is warm is a problem; while cool it isn't.
        Assert.Equal(HealthStatus.Attention, Fed(72, new CoolerReading(0, null, null, "CPU Fan #1")).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid).Status);
        Assert.Contains(Fed(40, new CoolerReading(0, null, null, "CPU Fan #1")).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid).Checks,
            c => c is { Title: "Liquid cooler resting", State: CheckState.Ok });
    }

    [Fact]
    public void ALiquidCoolerWithItsOwnPumpHeader_ShowsThePump_TheRadiatorFans_AndTheCoolant()
    {
        var report = Fed(58, new CoolerReading(1100, 2800, 34, "CPU Fan #1")).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid);
        Assert.Contains(report.Checks, c => c is { Id: "cpu-pump", Title: "Pump running", Detail: "2,800 RPM on average" });
        Assert.Contains(report.Checks, c => c is { Id: "cpu-fan", Title: "Radiator fans spinning" });
        Assert.Contains(report.Checks, c => c is { Id: "cpu-coolant", Title: "Coolant normal", Detail: "34 °C on average" });
        Assert.Equal(HealthStatus.Excellent, report.Status);

        // A pump has no zero-RPM mode: stopped is a problem even with a cool processor.
        var stopped = Fed(40, new CoolerReading(800, 0, 30)).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid);
        Assert.Equal(HealthStatus.Attention, stopped.Status);
        Assert.Contains(stopped.Checks, c => c is { Title: "Pump stopped", State: CheckState.Problem });

        Assert.Contains(Fed(60, new CoolerReading(1500, 2800, 52)).EvaluateCpu(F, Thresholds.CpuTemperature, cooler: CoolerKind.Liquid).Checks,
            c => c is { Title: "Coolant warm", State: CheckState.Notice });
    }

    [Fact]
    public void TheCooler_IsSaved_AndTheOverlaySpeaksOfTheCooler()
    {
        var settings = SettingsStore.Deserialize("""{ "monitoring": { "cpuCooler": "Liquid" } }""");
        Assert.Equal(CoolerKind.Liquid, settings.Monitoring.CpuCooler);
        Assert.Equal(CoolerKind.Automatic, new AppSettings().Normalize().Monitoring.CpuCooler);
        Assert.Equal("Cooler speed", OverlayCatalog.All.Single(i => i.Id == OverlayCatalog.CpuFan).Name);
    }
}
