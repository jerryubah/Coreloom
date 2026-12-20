using System.Net;
using System.Security.Cryptography;
using System.Text;
using Coreloom.Core;
using Coreloom.Core.Health;
using Coreloom.Core.Settings;
using Coreloom.Core.Telemetry;
using Coreloom.Core.Updates;
using Coreloom.ViewModels.Infrastructure;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.ViewModels.Tests;

/// <summary>GitHub with several releases, each with its own installer and SHA256SUMS.txt.</summary>
internal sealed class FakeReleases : HttpMessageHandler
{
    public string[] Versions { get; set; } = ["1.9.9", "1.9.8", "1.9.6", "1.5.1"];

    public string? BadChecksumFor { get; set; }

    public List<string> Downloads { get; } = [];

    public static byte[] Package(string version) => Encoding.ASCII.GetBytes($"pretend this is Coreloom-{version}-win-x64-Setup.exe");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string url = request.RequestUri!.ToString();
        if (url.StartsWith("https://api.github.com/repos/owner/repo/releases?", StringComparison.Ordinal))
        {
            var releases = Versions.Select(v => $$"""
                { "tag_name": "v{{v}}", "name": "Coreloom {{v}}", "body": "Coreloom {{v}} makes things better. More words here.",
                  "draft": false, "prerelease": false, "html_url": "https://github.com/owner/repo/releases/tag/v{{v}}", "published_at": "2026-12-12T10:00:00Z",
                  "assets": [
                    { "name": "Coreloom-{{v}}-win-x64-Setup.exe", "size": {{Package(v).Length}}, "browser_download_url": "https://example.test/{{v}}/Coreloom-{{v}}-win-x64-Setup.exe" },
                    { "name": "SHA256SUMS.txt", "size": 100, "browser_download_url": "https://example.test/{{v}}/SHA256SUMS.txt" } ] }
                """);
            return Answer("[" + string.Join(",", releases) + "]");
        }

        foreach (string v in Versions)
        {
            if (url == $"https://example.test/{v}/SHA256SUMS.txt")
            {
                string hash = BadChecksumFor == v ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(Package(v)));
                return Answer($"{hash}  Coreloom-{v}-win-x64-Setup.exe\n");
            }

            if (url == $"https://example.test/{v}/Coreloom-{v}-win-x64-Setup.exe")
            {
                Downloads.Add(v);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Package(v)) });
            }
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static Task<HttpResponseMessage> Answer(string text) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") });
}

/// <summary>1.9.9: other versions in Settings › Updates, and the processor's cooler on its health card.</summary>
public sealed class Release199ViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "coreloom-199-" + Guid.NewGuid().ToString("N"));
    private readonly FakeReleases _github = new();
    private readonly RecordingInstaller _installer = new();
    private readonly RecordingShell _shell = new();
    private readonly List<SettingsService> _settings = [];

    private string SettingsFile => Path.Combine(_dir, "settings.json");

    private (UpdatesViewModel Updates, SettingsService Settings) Create(string version = "1.9.9")
    {
        Directory.CreateDirectory(_dir);
        var settings = new SettingsService(new SettingsStore(SettingsFile), new AppSettings().Normalize());
        _settings.Add(settings);
        var updates = new UpdatesViewModel(new AppVersionInfo(SemanticVersion.Parse(version), version, "owner/repo", null), settings, _installer, _shell,
            new HttpClient(_github), new PendingUpdateStore(Path.Combine(_dir, "Updates")), new InMemoryUpdateTrustStore());
        return (updates, settings);
    }

    public void Dispose()
    {
        foreach (var s in _settings)
        {
            s.Dispose();
        }

        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task OtherVersions_ListsWhatThisCopyCanInstall_NewestFirst()
    {
        var (updates, _) = Create();
        var versions = updates.Versions;
        Assert.False(versions.IsLoaded);
        Assert.Equal("Show versions", versions.ShowText);

        await versions.ShowCommand.ExecuteAsync(null);

        Assert.Equal(["1.9.9", "1.9.8", "1.9.6"], versions.Rows.Select(r => r.Version)); // 1.5.1 is before 1.6.0
        Assert.Equal("3 versions, 1.9.6 to 1.9.9. You have 1.9.9.", versions.ListCaption);
        Assert.Equal("Refresh", versions.ShowText);
        var current = versions.Rows[0];
        Assert.Equal("This version", current.Tag);
        Assert.Equal("Reinstall", current.InstallText);
        Assert.Equal("Install", versions.Rows[2].InstallText);
        Assert.Equal("Coreloom 1.9.6 makes things better.", versions.Rows[2].Summary);
        Assert.Equal("Dec 12, 2026", versions.Rows[2].DateText);
        Assert.StartsWith("Dec 12, 2026 · ", versions.Rows[2].MetaText, StringComparison.Ordinal);
        versions.Rows[2].NotesCommand.Execute(null);
        Assert.Equal("https://github.com/owner/repo/releases/tag/v1.9.6", Assert.Single(_shell.OpenedUrls));
    }

    [Fact]
    public async Task GoingBack_AsksFirst_ThenInstallsTheCheckedOlderVersion_SkippingTheNewest()
    {
        var (updates, settings) = Create();
        settings.Update("Appearance", s => s.Appearance.Noise = 70);
        var versions = updates.Versions;
        await versions.ShowCommand.ExecuteAsync(null);

        var older = versions.Rows.Single(r => r.Version == "1.9.6");
        older.InstallCommand.Execute(null);
        Assert.True(versions.IsConfirming);
        Assert.True(older.IsChosen);
        Assert.Equal("Go back to Coreloom 1.9.6?", versions.ConfirmTitle);
        Assert.Equal("Go back to 1.9.6", versions.ConfirmButtonText);
        Assert.Contains("Automatic updates then skip 1.9.9", versions.ConfirmText);
        Assert.Contains("the ones 1.9.6 doesn't have come back", versions.ConfirmText);
        Assert.Empty(_github.Downloads); // nothing happens until it's confirmed

        bool started = await versions.InstallChosenAsync();

        Assert.True(started);
        Assert.Equal(["1.9.6"], _github.Downloads);
        var launch = Assert.Single(_installer.Launches);
        Assert.Equal(FakeReleases.Package("1.9.6"), launch.Content);
        Assert.Equal(UpdateInstallOptions.Interactive, launch.Options);
        Assert.Equal("1.9.9", settings.Current.Updates.SkippedVersion);
        Assert.True(File.Exists(KeptSettings.PathFor(SettingsFile))); // the settings 1.9.6 leaves out come back later
        Assert.Contains("\"noise\": 70", File.ReadAllText(KeptSettings.PathFor(SettingsFile)));
    }

    [Fact]
    public async Task ReinstallingThisVersion_SkipsNothing_AndKeepsNoCopy()
    {
        var (updates, settings) = Create();
        settings.Update("Updates", s => s.Updates.SkippedVersion = "1.9.8");
        await updates.Versions.ShowCommand.ExecuteAsync(null);
        updates.Versions.Rows[0].InstallCommand.Execute(null);
        Assert.Equal("Install Coreloom 1.9.9 again?", updates.Versions.ConfirmTitle);
        Assert.DoesNotContain("skip", updates.Versions.ConfirmText, StringComparison.OrdinalIgnoreCase);

        Assert.True(await updates.Versions.InstallChosenAsync());
        Assert.Null(settings.Current.Updates.SkippedVersion);
        Assert.False(File.Exists(KeptSettings.PathFor(SettingsFile)));
    }

    [Fact]
    public async Task ADownloadThatDoesntMatchItsChecksum_IsNotInstalled()
    {
        var (updates, settings) = Create();
        _github.BadChecksumFor = "1.9.8";
        await updates.Versions.ShowCommand.ExecuteAsync(null);
        updates.Versions.Rows[1].InstallCommand.Execute(null);

        Assert.False(await updates.Versions.InstallChosenAsync());
        Assert.Empty(_installer.Launches);
        Assert.Contains("didn't match its SHA-256 checksum", updates.Versions.Problem);
        Assert.Null(settings.Current.Updates.SkippedVersion);
        Assert.False(updates.Versions.IsBusy);
    }

    [Fact]
    public async Task Cancel_LeavesTheQuestion_AndAnotherRowChangesIt()
    {
        var (updates, _) = Create();
        var versions = updates.Versions;
        await versions.ShowCommand.ExecuteAsync(null);
        versions.Rows[1].InstallCommand.Execute(null);
        versions.Rows[2].InstallCommand.Execute(null);
        Assert.False(versions.Rows[1].IsChosen);
        Assert.Equal("Go back to Coreloom 1.9.6?", versions.ConfirmTitle);
        versions.CancelCommand.Execute(null);
        Assert.False(versions.IsConfirming);
        Assert.Null(versions.Chosen);
    }

    [Fact]
    public async Task ManyVersions_ShowTheNewestSix_UntilShowAll()
    {
        _github.Versions = ["2.0.3", "2.0.2", "2.0.1", "2.0.0", "1.9.9", "1.9.8", "1.9.7", "1.9.6"];
        var (updates, _) = Create("2.0.3");
        var versions = updates.Versions;
        await versions.ShowCommand.ExecuteAsync(null);
        Assert.Equal(6, versions.VisibleRows.Count);
        Assert.True(versions.HasMore);
        Assert.Equal("Show all 8 versions", versions.MoreText);
        versions.ToggleAllCommand.Execute(null);
        Assert.Equal(8, versions.VisibleRows.Count);
        Assert.Equal("Show fewer", versions.MoreText);
    }

    // ---- The processor's cooler ----------------------------------------------------------------------------------------------

    private static (PageContext Context, ScriptedProvider Provider) Board(Func<ScriptedProvider, ScriptedProvider> sensors, HostPlatform platform = HostPlatform.Windows)
    {
        var (monitor, settings, provider) = Fixture.Create(extra: p => sensors(p.Define(MetricIds.CpuTemperature, MetricCategory.Cpu, MetricKind.Temperature, 61)));
        return (new PageContext { Monitor = monitor, Settings = settings, Timeline = new TimelineViewModel(monitor.Engine.History), Platform = platform }, provider);
    }

    private static void Run(PageContext context, int frames = 5)
    {
        for (int i = 0; i < frames; i++)
        {
            context.Monitor.Engine.PollOnce();
            context.Health.Update(context.Monitor.Engine.LatestFrame);
        }
    }

    [Fact]
    public void JerrysBoard_WithTheCoolerOnOneCable_SpeaksOfTheCooler_AndLiquidOnceChosen()
    {
        // ASRock X870E Nova WiFi: the Liquid Freezer III's all-in-one cable on CPU_FAN1, nothing on the pump headers.
        var (context, _) = Board(p => p
            .Define("board/fan/cpu-fan-1", MetricCategory.Motherboard, MetricKind.Fan, 2140)
            .Define("board/fan/cpu-fan-2", MetricCategory.Motherboard, MetricKind.Fan, 0)
            .Define("board/fan/aio-pump", MetricCategory.Motherboard, MetricKind.Fan, 0)
            .Define("board/fan/water-pump", MetricCategory.Motherboard, MetricKind.Fan, 0)
            .Define("board/fan/chassis-fan-1", MetricCategory.Motherboard, MetricKind.Fan, 900));
        Run(context);
        var health = context.Health;
        Assert.Same(health.Cooler, health.Cpu.Accessory);
        Assert.Equal(CoolerKind.Automatic, health.Cooler.Resolved);
        Assert.Contains(health.Cpu.Checks, c => c.Title == "CPU cooler spinning");
        Assert.DoesNotContain(health.Cpu.Checks, c => c.Title.StartsWith("CPU fan", StringComparison.Ordinal));
        Assert.Equal("Choose Liquid cooler for an all-in-one", health.Cooler.Note);

        health.Cooler.Selected = CoolerKind.Liquid;
        Run(context, 1);
        Assert.Equal(CoolerKind.Liquid, context.Settings.Current.Monitoring.CpuCooler);
        Assert.Contains(health.Cpu.Checks, c => c.Title == "Liquid cooler running" && c.Detail.StartsWith("2,140 RPM", StringComparison.Ordinal));
        Assert.Equal("One speed on the CPU fan header: often the pump's", health.Cooler.Note);
        Assert.Equal(HealthStatus.Excellent, health.Cpu.Status);
        context.Settings.Dispose();
    }

    [Fact]
    public void APumpHeaderThatTurns_FindsTheLiquidCooler_AndAStoppedPumpNeedsAttention()
    {
        var (context, provider) = Board(p => p
            .Define("board/fan/cpu-fan-1", MetricCategory.Motherboard, MetricKind.Fan, 1100)
            .Define("board/fan/aio-pump", MetricCategory.Motherboard, MetricKind.Fan, 2800));
        Run(context);
        var health = context.Health;
        Assert.Equal(CoolerKind.Liquid, health.Cooler.Resolved);
        Assert.Equal("Found a liquid cooler's pump", health.Cooler.Note);
        Assert.Contains(health.Cpu.Checks, c => c is { Title: "Pump running" });
        Assert.Contains(health.Cpu.Checks, c => c is { Title: "Radiator fans spinning" });

        provider.Values["board/fan/aio-pump"] = 0;
        Run(context, 70); // a minute of a stopped pump
        Assert.Equal(HealthStatus.Attention, health.Cpu.Status);
        Assert.Contains(health.Cpu.Checks, c => c is { Title: "Pump stopped" });
        context.Settings.Dispose();
    }

    [Fact]
    public void OnAMac_TheHealthCardHasNoCoolerChoice()
    {
        var (context, _) = Board(p => p, HostPlatform.MacOS);
        Assert.Null(context.Health.Cpu.Accessory);
        context.Settings.Dispose();
    }

    [Fact]
    public void TheGamingPage_HasNoOverclockingSection()
    {
        Assert.Null(typeof(GamingViewModel).GetProperty("Tuning"));
        Assert.Null(typeof(Coreloom.ViewModels.Services.ToolServices).GetProperty("Tuning"));
    }
}
