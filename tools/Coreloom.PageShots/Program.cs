using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Coreloom.App.Themes;
using Coreloom.App.Views;
using Coreloom.Core.Benchmarks;
using Coreloom.Core.Settings;
using Coreloom.ViewModels;
using Coreloom.ViewModels.Pages;
using Coreloom.ViewModels.Services;

namespace Coreloom.PageShots;

/// <summary>Draws pages with sample data into PNGs (at 125 % scaling, 1600 px of page width like a 1080p/1440p window).</summary>
internal static class Program
{
    private const double PageWidth = 1600;
    private const double Dpi = 120;

    [STAThread]
    private static int Main(string[] args)
    {
        string output = Path.GetFullPath(args.Length > 0 ? args[0] : "pageshots");
        ClipCheck.Folder = output;
        Directory.CreateDirectory(output);
        File.Delete(Path.Combine(output, "clip-check.txt"));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string name in new[] { "Icons", "Converters", "Controls", "Templates" })
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Coreloom;component/Themes/{name}.xaml") });
        }

        Coreloom.App.Services.Backdrop.Initialize(Path.Combine(Path.GetTempPath(), "coreloom-pageshots-backdrops"));
        Coreloom.App.Services.Backdrop.ScaleOverride = 2; // the pictures are drawn at 192 dpi
        new ThemeService(app.Resources).Initialize(new AppearanceSettings { ReducedMotion = true });

        int exitCode = 0;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await RunAsync(output);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                exitCode = 1;
            }
            finally
            {
                app.Shutdown();
            }
        });
        app.Run();
        return exitCode;
    }

    private static async Task RunAsync(string output)
    {
        Coreloom.ViewModels.Overlay.OverlayPanelViewModel.RunningVersion = "2.0.1"; // on the overlay's panel

        // PAGESHOTS_ONLY=overlay (the shots-overlay-* branches): only the in-game overlay check, for quicker rounds.
        // PAGESHOTS_ONLY=overlay-pictures (shots-pictures-*): only the overlay's pictures.
        if (Environment.GetEnvironmentVariable("PAGESHOTS_ONLY") == "overlay-pictures")
        {
            await OverlayPictures.RunAsync(output);
            return;
        }

        if (Environment.GetEnvironmentVariable("PAGESHOTS_ONLY") == "overlay")
        {
            await OverlayPictures.RunAsync(output);
            await OverlayCheck.RunAsync(output);
            return;
        }

        try
        {
            await ShootWindowAsync(output);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The window shot failed: {e}");
            File.WriteAllText(Path.Combine(output, "windows-overview-error.txt"), e.ToString());
        }

        try
        {
            await Shoot199WindowAsync(output);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The 1.9.9 window shots failed: {e}");
            File.WriteAllText(Path.Combine(output, "windows-199-error.txt"), e.ToString());
        }

        try
        {
            await Shoot200WindowAsync(output);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The 2.0.0 window shots failed: {e}");
            File.WriteAllText(Path.Combine(output, "windows-200-error.txt"), e.ToString());
        }

        try
        {
            await ShootSplashAsync(output);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The splash shot failed: {e}");
            File.WriteAllText(Path.Combine(output, "splash-error.txt"), e.ToString());
        }

        var data = new SampleData();

        var (settings, connect) = SampleSettings.Create(data);
        await ShootAsync(Path.Combine(output, "settings-connect.png"), new SettingsPage { DataContext = settings }, 1150, () => settings.Refresh(data));
        await ShootAsync(Path.Combine(output, "settings-connect-narrow.png"), new SettingsPage { DataContext = settings }, 1250, () => settings.Refresh(data), 1000);

        // Settings › Updates with a newer version out: the "What's new" card (its notes are CHANGELOG.md's newest section).
        data.Settings.Update("Updates", s => s.Updates.AutoInstall = false);
        await settings.Updates.CheckCommand.ExecuteAsync(null);
        settings.SelectedSection = "Updates";
        await ShootAsync(Path.Combine(output, "settings-updates.png"), new SettingsPage { DataContext = settings }, 1500, () => settings.Refresh(data));
        await connect.DisposeAsync();

        // 1.9.9: Settings › Updates › Other versions, as 1.9.9 with the published versions listed and 1.9.6 chosen.
        var (versions, versionsConnect) = SampleSettings.Create(data, "1.9.9");
        versions.SelectedSection = "Updates";
        await versions.Updates.CheckCommand.ExecuteAsync(null);
        await versions.Updates.Versions.ShowCommand.ExecuteAsync(null);
        versions.Updates.Versions.Rows.FirstOrDefault(r => r.Version == "1.9.6")?.InstallCommand.Execute(null);
        await ShootAsync(Path.Combine(output, "settings-versions.png"), new SettingsPage { DataContext = versions }, null, () => versions.Refresh(data));
        File.WriteAllText(Path.Combine(output, "versions-check.txt"),
            $"{versions.Updates.Versions.ListCaption}{Environment.NewLine}{string.Join(Environment.NewLine, versions.Updates.Versions.Rows.Select(r => $"{r.Version}  {r.Tag}  {r.MetaText}  {r.Summary}"))}{Environment.NewLine}"
            + $"{versions.Updates.Versions.ConfirmTitle}{Environment.NewLine}{versions.Updates.Versions.ConfirmText}{Environment.NewLine}");
        await versionsConnect.DisposeAsync();

        var gaming = data.Gaming();
        await ShootAsync(Path.Combine(output, "gaming.png"), new GamingPage { DataContext = gaming }, null, () => gaming.Refresh(data));

        await ShootAsync(Path.Combine(output, "gaming-narrow.png"), new GamingPage { DataContext = gaming }, null, () => gaming.Refresh(data), 1000);
        gaming.CoreScheduling.OpenDetailsCommand.Execute(null);
        await ShootAsync(Path.Combine(output, "gaming-core-scheduling.png"), new GamingPage { DataContext = gaming }, 1150, () => gaming.Refresh(data));
        gaming.CoreScheduling.CloseDetailsCommand.Execute(null);

        // 1.8.5: CPU cache optimization's details while Cyberpunk 2077 plays (the apps it moved); 1.8.4: VRAM management's games.
        gaming.CacheOptimization.Tick(new CoreTick(4242, @"D:\Steam\steamapps\common\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe", null), DateTime.UtcNow);
        gaming.CacheOptimizationBoost.DetailsCommand!.Execute(null);
        await ShootAsync(Path.Combine(output, "gaming-cache.png"), new GamingPage { DataContext = gaming }, 1000, () => gaming.Refresh(data));
        gaming.CacheOptimization.RestoreAll();
        gaming.VramBoost.DetailsCommand!.Execute(null);
        await ShootAsync(Path.Combine(output, "gaming-vram.png"), new GamingPage { DataContext = gaming }, 1000, () => gaming.Refresh(data));
        gaming.Details.CloseCommand.Execute(null);

        var memory = data.Page(c => new MemoryViewModel(c));
        await ShootAsync(Path.Combine(output, "memory.png"), new MemoryPage { DataContext = memory }, null, () => memory.Refresh(data));

        // The processor with its health card fed (1.9.9: Jerry's liquid cooler on the CPU fan header, the cooler choice).
        var cpu = data.Page(c => new CpuViewModel(c));
        var cpuHealth = HealthOf(cpu);
        await ShootAsync(Path.Combine(output, "processor.png"), new CpuPage { DataContext = cpu }, null, () =>
        {
            cpu.Refresh(data);
            cpuHealth.Update(data.Engine.LatestFrame);
        });

        var gpu = data.Page(c => new GpuViewModel(c));
        await ShootAsync(Path.Combine(output, "graphics.png"), new GpuPage { DataContext = gpu }, null, () => gpu.Refresh(data));

        // The overlay's settings (on the Gaming page since 1.9.6) with Input latency in its preview, over a game at 141 FPS
        // (sample readings; Real FPS left in 1.9.8).
        data.Settings.Update("Overlay", s =>
        {
            s.Overlay.View = OverlayView.Lines;
            s.Overlay.Items = OverlayCatalog.Normalize([.. s.Overlay.Items, OverlayCatalog.InputLatency]);
        });
        var preview = gaming.OverlaySettings.Preview;
        preview.FrameRates = new SampleFrameRates();
        preview.FrameInsights = new SampleInsights();
        preview.Tick(SampleFrameRates.GameProcess);
        gaming.OverlaySettings.OpenCommand.Execute(null);
        await ShootAsync(Path.Combine(output, "gaming-overlay.png"), new GamingPage { DataContext = gaming }, 1500, () =>
        {
            gaming.Refresh(data);
            preview.Tick(SampleFrameRates.GameProcess);
        });
        gaming.OverlaySettings.CloseCommand.Execute(null);
        data.Settings.Update("Overlay", s =>
        {
            s.Overlay.View = OverlayView.Compact;
            s.Overlay.Items = OverlayCatalog.Defaults();
        });
        preview.FrameRates = null;
        preview.FrameInsights = null;
        preview.Tick(null);

        var optimize = data.Page(c => new OptimizeViewModel(c));
        await ShootAsync(Path.Combine(output, "optimize.png"), new OptimizePage { DataContext = optimize }, null, () => optimize.Refresh(data));

        var storage = data.Page(c => new StorageViewModel(c));
        await ShootAsync(Path.Combine(output, "storage.png"), new StoragePage { DataContext = storage }, null, () => storage.Refresh(data));

        // 1.8.5: the internet speed test in the banner light, and Bluetooth's Connect in the accent again.
        var network = data.Page(c => new NetworkViewModel(c));
        await ShootAsync(Path.Combine(output, "network.png"), new NetworkPage { DataContext = network }, null, () => network.Refresh(data));
        var devices = data.Page(c => new DevicesViewModel(c));
        await ShootAsync(Path.Combine(output, "devices.png"), new DevicesPage { DataContext = devices }, null, () => devices.Refresh(data));

        // 1.8.6: the Drivers page (updates found, three picked) and the Applications page (largest first, then startup apps).
        var drivers = data.Page(c => new DriversViewModel(c));
        await ShootAsync(Path.Combine(output, "drivers.png"), new DriversPage { DataContext = drivers }, null, () => drivers.Refresh(data));
        drivers.Updates[3].IsSelected = false;
        await ShootAsync(Path.Combine(output, "drivers-narrow.png"), new DriversPage { DataContext = drivers }, null, () => drivers.Refresh(data), 1000);
        var applications = data.Page(c => new ApplicationsViewModel(c));
        await ShootAsync(Path.Combine(output, "applications.png"), new ApplicationsPage { DataContext = applications }, null, () => applications.Refresh(data));
        applications.Filter = AppFilter.Startup;
        applications.Apps.First(a => a.App is not null).UninstallCommand.Execute(null);
        await ShootAsync(Path.Combine(output, "applications-startup.png"), new ApplicationsPage { DataContext = applications }, null, () => applications.Refresh(data), 1000);

        // 2.0.1: the overlay's Compact and Expanded views over a game, and its settings for each.
        await OverlayPictures.RunAsync(output);

        await ShootBenchmarkingAsync(output, data);
        await CheckBenchmarksAsync(output);
        await CheckWindowsListsAsync(output);

        // 1.9.5: the in-game overlay over a small Direct3D game: its cost, the top, real FPS, latency and the hotkey.
        try
        {
            await OverlayCheck.RunAsync(output);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "overlay-check-error.txt"), e.ToString());
        }
    }

    /// <summary>
    /// 1.8.6: the Drivers and Applications pages' readers on this (real) Windows: the device tree's drivers, grouped as
    /// the page groups them; the Windows Update Agent's COM object (no search); the installed apps with their sizes and
    /// pictures. Written to drivers-check.txt and apps-check.txt.
    /// </summary>
    private static async Task CheckWindowsListsAsync(string output)
    {
        var lines = new List<string>();
        try
        {
            var service = new Coreloom.App.Services.WindowsDriverService(Path.Combine(Path.GetTempPath(), "coreloom-shots-drivers"), "Coreloom/pageshots");
            var drivers = await service.InstalledAsync(CancellationToken.None);
            var groups = Coreloom.Core.Drivers.DriverCatalog.Group(drivers);
            lines.Add($"{drivers.Count} devices with a driver; {groups.Sum(g => g.Count)} listed in {groups.Count} lines; {groups.Where(g => !g.IsMicrosoft).Sum(g => g.Count)} from device makers; {drivers.Count(d => d.HardwareIds.Count > 0)} with hardware ids; {drivers.Count(d => d.Date is not null)} with a date");
            foreach (var group in groups.Take(60))
            {
                lines.Add($"{Coreloom.Core.Drivers.DriverCatalog.Label(group.Category)} | {group.Name}{(group.Count > 1 ? $" ×{group.Count}" : string.Empty)} | {group.Provider} | {group.Version} | {group.Date:yyyy-MM-dd}{(group.HasProblem ? " | problem" : string.Empty)}");
            }

            var wua = Type.GetTypeFromProgID("Microsoft.Update.Session");
            lines.Add(wua is not null && Activator.CreateInstance(wua) is not null ? "Windows Update Agent: the session object is created" : "Windows Update Agent: not available");
        }
        catch (Exception e)
        {
            lines.Add("Reading drivers failed: " + e);
        }

        File.WriteAllLines(Path.Combine(output, "drivers-check.txt"), lines);
        lines.Clear();
        try
        {
            var service = new Coreloom.App.Services.WindowsAppService(Path.Combine(Path.GetTempPath(), "coreloom-shots-apps"));
            var apps = await service.InstalledAsync(CancellationToken.None);
            var measured = await service.MeasureAsync([.. apps.Where(a => a.SizeBytes is null && a.InstallLocation is not null)], CancellationToken.None);
            int icons = apps.Take(40).Count(a => service.IconFor(a) is { } file && File.Exists(file));
            lines.Add($"{apps.Count} apps ({apps.Count(a => a.Kind == Coreloom.Core.Apps.AppKind.Store)} from the Store); {apps.Count(a => a.SizeBytes is not null)} with a size from their installer, {measured.Count} measured; {icons} of the first 40 with a picture; {apps.Count(a => a.CanUninstall)} with an uninstaller");
            foreach (var app in apps.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Take(80))
            {
                long? size = app.SizeBytes ?? (measured.TryGetValue(app.Id, out long m) ? m : null);
                lines.Add($"{app.Kind} | {app.Name} | {app.Publisher} | {app.Version} | {(size is { } s ? $"{s / (1024.0 * 1024):0.#} MB" : "—")} | {app.Installed:yyyy-MM-dd} | {Path.GetFileName(Coreloom.Core.Apps.InstalledApps.SplitCommand(app.Uninstall ?? string.Empty).File)}");
            }
        }
        catch (Exception e)
        {
            lines.Add("Reading apps failed: " + e);
        }

        File.WriteAllLines(Path.Combine(output, "apps-check.txt"), lines);
    }

    private static async Task ShootBenchmarkingAsync(string output, SampleData data)
    {
        var bench = data.Page(c => new BenchmarkingViewModel(c));
        await ShootAsync(Path.Combine(output, "benchmarking.png"), new BenchmarkingPage { DataContext = bench }, null, () => bench.Refresh(data));
        await ShootAsync(Path.Combine(output, "benchmarking-narrow.png"), new BenchmarkingPage { DataContext = bench }, null, () => bench.Refresh(data), 1000);

        foreach (var (kind, name) in new[] { (BenchmarkKind.Cpu, "cpu"), (BenchmarkKind.Gpu, "gpu"), (BenchmarkKind.Stress, "stress") })
        {
            bench.OpenDetailsCommand.Execute(bench.Results.First(r => r.Result.Kind == kind && (kind == BenchmarkKind.Stress || r.IsBest)));
            await ShootAsync(Path.Combine(output, $"benchmarking-details-{name}.png"), new BenchmarkingPage { DataContext = bench }, 1150, () => bench.Refresh(data));
            var scrolled = new BenchmarkingPage { DataContext = bench };
            await ShootAsync(Path.Combine(output, $"benchmarking-details-{name}-end.png"), scrolled, 1150, () =>
            {
                bench.Refresh(data);
                (scrolled.FindName("DetailsScroll") as ScrollViewer)?.ScrollToEnd();
            });
            bench.CloseDetailsCommand.Execute(null);
        }

        bench.RunCpuCommand.Execute(null);
        await ShootAsync(Path.Combine(output, "benchmarking-running.png"), new BenchmarkingPage { DataContext = bench }, null, () => bench.Refresh(data));
        bench.CancelCommand.Execute(null);
        await Task.Delay(500);

        bench.StartStressCommand.Execute(null);
        await Task.Delay(TimeSpan.FromSeconds(32)); // three 10-second loops
        await ShootAsync(Path.Combine(output, "benchmarking-stress.png"), new BenchmarkingPage { DataContext = bench }, null, () => bench.Refresh(data));
        bench.StopStressCommand.Execute(null);
        await Task.Delay(1500);
    }

    /// <summary>
    /// Runs the real CPU benchmark on the build machine and the real GPU benchmark on WARP (Windows' software renderer),
    /// at full size, and writes what they measured to benchmark-check.txt.
    /// </summary>
    private static async Task CheckBenchmarksAsync(string output)
    {
        var lines = new List<string> { $"Processor: {Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")}, {Environment.ProcessorCount} logical processors" };
        try
        {
            var cpu = await CpuBenchmark.RunAsync(new CpuBenchmarkOptions(Seconds: 1, WarmupSeconds: 0.3), null, CancellationToken.None);
            foreach (var t in cpu.Tests)
            {
                lines.Add($"CPU {t.Name}: single {t.SingleRate:0.###} {t.Unit} = {t.SingleScore:0} · multi {t.MultiRate:0.###} {t.Unit} = {t.MultiScore:0}");
            }

            lines.Add($"CPU single-core {cpu.SingleScore:0} · multi-core {cpu.MultiScore:0} on {cpu.Threads} threads · memory {cpu.MemoryBandwidthGBs:0.0} GB/s, {cpu.MemoryLatencyNs:0.0} ns");
        }
        catch (Exception e)
        {
            lines.Add($"CPU benchmark failed: {e}");
        }

        try
        {
            foreach (var adapter in Coreloom.Hardware.Gpu.GpuBenchmark.Adapters())
            {
                lines.Add($"Adapter: {adapter.Name} ({adapter.Memory / (1L << 20):0} MB)");
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var gpu = await Coreloom.Hardware.Gpu.GpuBenchmark.RunAsync(new GpuBenchmarkOptions(Seconds: 1.5, Software: true), null, null, CancellationToken.None);
            foreach (var t in gpu.Tests)
            {
                lines.Add($"GPU {t.Name} on {gpu.Adapter.Name}: {t.Rate:0.###} {t.Unit} = {t.Score:0.#}");
            }

            lines.Add($"GPU overall {gpu.Score:0.#} · graphics {gpu.Graphics:0.#} · compute {gpu.Compute:0.#} in {clock.Elapsed.TotalSeconds:0.0} s");
        }
        catch (Exception e)
        {
            lines.Add($"GPU benchmark failed: {e}");
        }

        File.WriteAllLines(Path.Combine(output, "benchmark-check.txt"), lines);
        foreach (string line in lines)
        {
            Console.WriteLine(line);
        }
    }

    internal static void Refresh(this PageViewModel page, SampleData data)
    {
        data.Engine.PollOnce();
        page.Update(data.Engine.LatestFrame);
    }

    /// <summary>Lays the page out at its full height (or <paramref name="height"/>), lets it settle and saves a PNG.</summary>
    /// <summary>
    /// The whole window at twice its size, for the website's pictures of Coreloom on Windows: the Overview dark and light
    /// (windows-overview.png, windows-overview-light.png), Gaming and Smart Optimize.
    /// </summary>
    /// <summary>The startup splash (the ribbons look, back since 1.9.2), a second into its entrance and with its bar part way.</summary>
    private static async Task ShootSplashAsync(string output)
    {
        var splash = new SplashWindow(reducedMotion: true, status: "Reading your hardware", darkIcon: true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -3000,
            Top = 0,
        };
        splash.Show();
        splash.ShowProgress(0.62);
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(100);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        var root = (FrameworkElement)splash.Content;
        root.UpdateLayout();
        const double dpi = 192;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi / 96), (int)Math.Ceiling(root.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(output, "windows-splash.png")))
        {
            encoder.Save(stream);
        }

        splash.Close();
    }

    private static async Task ShootWindowAsync(string output)
    {
        var data = new SampleData(sampleClock: true);
        for (int i = 0; i < 120; i++)
        {
            data.Poll(); // two minutes of readings, so the charts are full
        }

        var releases = new SampleReleases(none: true);
        var shell = SampleSettings.Shell(data, releases);
        var window = new MainWindow(shell)
        {
            Width = 1440,
            Height = 960,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -3000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();

        // The build machine's screen is smaller than the window: the window's content goes on a canvas inside it, where
        // it takes its own size (1440 × 960), as on a bigger screen.
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Width = 1440;
        root.Height = 960;
        var canvas = new Canvas();
        canvas.Children.Add(root);
        window.Content = canvas;
        window.IsCompactSidebar = false;
        // Re-parenting the content re-binds the sidebar's list, which drops the selection the window made before its
        // first layout; the app itself keeps it. Put it back so the first page shows as selected in its picture.
        window.NavList.SelectedItem = shell.CurrentPage;

        // The build machine isn't an administrator: the note about it isn't part of the picture.
        shell.DismissBannerCommand.Execute(null);
        static BackdropSettings Picture(string id) => new() { Kind = BackdropKind.Image, Image = id };
        static SidebarSettings Sidebar(SidebarSurface surface, int shadow = SidebarSettings.Standard, int blur = SidebarSettings.Standard) =>
            new() { Surface = surface, Shadow = shadow, Blur = blur };
        var bright = new BackdropSettings { Kind = BackdropKind.Image, Image = "bloom", ImageOpacity = 100, Blur = 0 };
        var shots = new (string Name, ThemePreference Theme, PageViewModel Page, BackdropSettings Backdrop, SidebarSettings Sidebar)[]
        {
            ("windows-overview", ThemePreference.Dark, shell.Overview, new BackdropSettings(), new SidebarSettings()),
            ("windows-overview-light", ThemePreference.Light, shell.Overview, new BackdropSettings(), new SidebarSettings()),
            ("windows-gaming", ThemePreference.Dark, shell.Gaming, new BackdropSettings(), new SidebarSettings()),
            ("windows-optimize", ThemePreference.Dark, shell.Optimize, new BackdropSettings(), new SidebarSettings()),
            ("windows-drivers", ThemePreference.Dark, shell.Drivers, new BackdropSettings(), new SidebarSettings()), // 1.8.6
            ("windows-applications", ThemePreference.Dark, shell.Applications, new BackdropSettings(), new SidebarSettings()),
            ("windows-overview-aurora", ThemePreference.Dark, shell.Overview, Picture("aurora"), new SidebarSettings()),
            ("windows-overview-dunes", ThemePreference.Dark, shell.Overview, Picture("dunes"), new SidebarSettings()),
            ("windows-overview-midnight", ThemePreference.Dark, shell.Overview, new BackdropSettings { Gradient = "midnight" }, new SidebarSettings()),
            ("windows-settings-appearance", ThemePreference.Dark, shell.Settings, Picture("bloom"), new SidebarSettings()),
            // The sidebar's four looks over a bright picture, and its shadow and blur turned up and down (1.9.2).
            ("windows-sidebar-frosted", ThemePreference.Dark, shell.Memory, bright, new SidebarSettings()),
            ("windows-sidebar-liquid", ThemePreference.Dark, shell.Memory, bright, Sidebar(SidebarSurface.LiquidGlass)),
            ("windows-sidebar-solid", ThemePreference.Dark, shell.Memory, bright, Sidebar(SidebarSurface.Solid)),
            ("windows-sidebar-translucent", ThemePreference.Dark, shell.Memory, bright, Sidebar(SidebarSurface.Translucent)),
            ("windows-sidebar-strong", ThemePreference.Dark, shell.Storage, bright, Sidebar(SidebarSurface.FrostedGlass, 100, 100)),
            ("windows-sidebar-light-liquid", ThemePreference.Light, shell.Memory, bright, Sidebar(SidebarSurface.LiquidGlass, 0, 0)),
            ("windows-settings-sidebar", ThemePreference.Dark, shell.Settings, bright, Sidebar(SidebarSurface.LiquidGlass, 70, 30)),
        };
        foreach (var (name, preference, page, backdrop, sidebar) in shots)
        {
            ThemeService.Instance?.Apply(new AppearanceSettings { Theme = preference, ReducedMotion = true, Backdrop = backdrop, Sidebar = sidebar });
            data.Settings.Current.Appearance.Backdrop = backdrop; // what Settings › Appearance shows
            data.Settings.Current.Appearance.Sidebar = sidebar;
            shell.Settings.Backdrop.Refresh();
            shell.Settings.Sidebar.Refresh();
            shell.Settings.SelectedSection = "Appearance";
            shell.Navigate(page);
            for (int i = 0; i < 40; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(120);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            if (name == "windows-settings-sidebar" && Descendants(root).OfType<SettingsPage>().FirstOrDefault() is { } settingsPage
                && Descendants(settingsPage).OfType<TextBlock>().FirstOrDefault(b => b.Text == "Sidebar") is { } sidebarTitle
                && Descendants(settingsPage).OfType<ScrollViewer>().FirstOrDefault(v => sidebarTitle.IsDescendantOf(v)) is { } settingsScroller
                && settingsScroller.Content is UIElement settingsContent)
            {
                settingsScroller.ScrollToVerticalOffset(Math.Max(0, sidebarTitle.TranslatePoint(new Point(0, 0), settingsContent).Y - 260));
                for (int i = 0; i < 6; i++)
                {
                    await Task.Delay(120);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
            }

            Save(root, Path.Combine(output, name + ".png"));
        }

        // The Gaming banner with the grain off and at full strength (Settings › Appearance › Gradient noise, 1.9.3).
        foreach (var (name, noise) in new[] { ("windows-noise-off", 0), ("windows-noise-strong", 100) })
        {
            ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true, Noise = noise });
            data.Settings.Current.Appearance.Backdrop = new BackdropSettings();
            data.Settings.Current.Appearance.Sidebar = new SidebarSettings();
            shell.Navigate(shell.Gaming);
            for (int i = 0; i < 20; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(120);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            Save(root, Path.Combine(output, name + ".png"));
        }

        // The Gaming page scrolled to its boosts (the website's "New in 1.8.4" picture for Windows visitors).
        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });
        data.Settings.Current.Appearance.Backdrop = new BackdropSettings();
        data.Settings.Current.Appearance.Sidebar = new SidebarSettings();
        shell.Navigate(shell.Gaming);
        for (int i = 0; i < 20; i++)
        {
            shell.OnFrame(data.Poll());
            await Task.Delay(120);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        if (Descendants(root).OfType<GamingPage>().FirstOrDefault() is { } gamingPage
            && Descendants(gamingPage).OfType<ScrollViewer>().FirstOrDefault() is { } pageScroller
            && Descendants(gamingPage).OfType<TextBlock>().FirstOrDefault(b => b.Text == "Performance boosts") is { } boostsTitle
            && pageScroller.Content is UIElement scrolled)
        {
            double y = boostsTitle.TranslatePoint(new Point(0, 0), scrolled).Y;
            pageScroller.ScrollToVerticalOffset(Math.Max(0, y - 18));
            for (int i = 0; i < 8; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(120);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            Save(root, Path.Combine(output, "windows-gaming-boosts.png"));
            pageScroller.ScrollToVerticalOffset(0);
        }

        // The overlay's settings over the Gaming page (since 1.9.6), its preview over a game at 141 FPS, with Input latency on.
        data.Settings.Update("Overlay", s =>
        {
            s.Overlay.View = OverlayView.Lines;
            s.Overlay.Items = OverlayCatalog.Normalize([.. s.Overlay.Items, OverlayCatalog.InputLatency]);
        });
        shell.Overlay.FrameRates = new SampleFrameRates();
        shell.Overlay.FrameInsights = new SampleInsights();
        shell.Navigate(shell.Gaming);
        shell.Gaming.OverlaySettings.OpenCommand.Execute(null);
        for (int i = 0; i < 20; i++)
        {
            shell.OnFrame(data.Poll());
            shell.Overlay.Tick(SampleFrameRates.GameProcess);
            await Task.Delay(120);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        Save(root, Path.Combine(output, "windows-overlay-settings-lines.png"));

        // 1.9.6: the frame-time graph under the FPS line is as wide as the overlay's widest line.
        if (Descendants(root).OfType<Coreloom.App.Controls.FrameGraph>().FirstOrDefault(g => g.IsVisible) is { } previewGraph
            && Ancestors(previewGraph).OfType<ItemsControl>().FirstOrDefault(Grid.GetIsSharedSizeScope) is { } lines)
        {
            double widest = Descendants(lines).OfType<ContentPresenter>()
                .Where(p => VisualTreeHelper.GetParent(p) is Panel panel && panel.IsItemsHost && ReferenceEquals(ItemsControl.GetItemsOwner(panel), lines))
                .Select(p => p.ActualWidth).DefaultIfEmpty(0).Max();
            File.WriteAllText(Path.Combine(output, "overlay-graph-width.txt"),
                $"Frame-time graph {previewGraph.ActualWidth:0.#} px wide (at least {previewGraph.MinWidth:0.#}); the overlay's lines {widest:0.#} px; graph spans the width: {Math.Abs(previewGraph.ActualWidth - widest) < 1.5}{Environment.NewLine}");
        }

        // 2.0.1: the Expanded view, with its sample game.
        data.Settings.Update("Overlay", s => s.Overlay.View = OverlayView.Expanded);
        for (int i = 0; i < 12; i++)
        {
            shell.OnFrame(data.Poll());
            shell.Overlay.Tick(SampleFrameRates.GameProcess);
            await Task.Delay(120);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        Save(root, Path.Combine(output, "windows-overlay-settings.png"));

        shell.Gaming.OverlaySettings.CloseCommand.Execute(null);
        data.Settings.Update("Overlay", s =>
        {
            s.Overlay.View = OverlayView.Compact;
            s.Overlay.Items = OverlayCatalog.Defaults();
        });
        shell.Overlay.FrameRates = null;
        shell.Overlay.FrameInsights = null;
        shell.Overlay.Tick(null);

        // A newer version out: the sidebar's update button, the red dot on Settings and Settings › Updates.
        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });
        releases.None = false;
        data.Settings.Update("Updates", u => u.Updates.AutoInstall = false);
        await shell.Updates.CheckCommand.ExecuteAsync(null);
        shell.Settings.SelectedSection = "Updates";
        shell.Navigate(shell.Settings);
        for (int i = 0; i < 20; i++)
        {
            shell.OnFrame(data.Poll());
            await Task.Delay(120);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        Save(root, Path.Combine(output, "windows-settings-update.png"));

        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });
        try
        {
            await ShootOverlayOnScreenAsync(output, shell, data);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "overlay-on-screen-error.txt"), e.ToString());
        }

        window.AllowClose = true;
        window.Close();
    }

    /// <summary>
    /// 1.9.9 in the whole window, as 1.9.9: the Processor page with its health card speaking of Jerry's liquid cooler
    /// (windows-processor.png), and Settings › Updates scrolled to Other versions with 1.9.6 chosen (windows-versions.png).
    /// </summary>
    private static async Task Shoot199WindowAsync(string output)
    {
        var data = new SampleData(sampleClock: true);
        for (int i = 0; i < 120; i++)
        {
            data.Poll();
        }

        var shell = SampleSettings.Shell(data, new SampleReleases(), "1.9.9");
        var window = new MainWindow(shell)
        {
            Width = 1440,
            Height = 960,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -3000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Width = 1440;
        root.Height = 960;
        var canvas = new Canvas();
        canvas.Children.Add(root);
        window.Content = canvas;
        window.IsCompactSidebar = false;
        shell.DismissBannerCommand.Execute(null);
        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });

        async Task Settle(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(120);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
        }

        shell.Navigate(shell.Cpu);
        window.NavList.SelectedItem = shell.Cpu;
        await Settle(40);
        Save(root, Path.Combine(output, "windows-processor.png"));
        File.WriteAllText(Path.Combine(output, "processor-health.txt"),
            $"{shell.Health.Cpu.StatusText}: {shell.Health.Cpu.Summary}{Environment.NewLine}"
            + string.Join(Environment.NewLine, shell.Health.Cpu.Checks.Select(c => $"{c.Title} · {c.Detail}"))
            + $"{Environment.NewLine}Cooler: {shell.Health.Cooler.Selected} ({shell.Health.Cooler.Note}){Environment.NewLine}");

        await shell.Updates.CheckCommand.ExecuteAsync(null);
        await shell.Updates.Versions.ShowCommand.ExecuteAsync(null);
        shell.Updates.Versions.Rows.FirstOrDefault(r => r.Version == "1.9.6")?.InstallCommand.Execute(null);
        shell.Settings.SelectedSection = "Updates";
        shell.Navigate(shell.Settings);
        window.NavList.SelectedItem = shell.Settings;
        await Settle(20);
        if (Descendants(root).OfType<SettingsPage>().FirstOrDefault() is { } settingsPage
            && Descendants(settingsPage).OfType<TextBlock>().FirstOrDefault(b => b.Text == "Other versions" && b.IsVisible) is { } title
            && Descendants(settingsPage).OfType<ScrollViewer>().FirstOrDefault(v => title.IsDescendantOf(v)) is { } scroller
            && scroller.Content is UIElement content)
        {
            scroller.ScrollToVerticalOffset(Math.Max(0, title.TranslatePoint(new Point(0, 0), content).Y - 40));
            await Settle(6);
        }

        Save(root, Path.Combine(output, "windows-versions.png"));
        window.AllowClose = true;
        window.Close();
    }

    /// <summary>
    /// 2.0.0: the Gaming page's Overclocking &amp; Undervolting in the whole window, on the sample RTX 5090: a score target
    /// search in its long test (windows-tuning-running.png), proven at 400,000 with a crash marked as not the overclock
    /// (windows-tuning.png), the activity log after a driver reset stepped it back one notch (windows-tuning-log.png),
    /// and a preset that isn't proven yet (windows-tuning-unproven.png); the texts in tuning-check.txt.
    /// </summary>
    private static async Task Shoot200WindowAsync(string output)
    {
        var data = new SampleData(sampleClock: true);
        for (int i = 0; i < 120; i++)
        {
            data.Poll();
        }

        var shell = SampleSettings.Shell(data, new SampleReleases(), "2.0.0-beta.1");
        var window = new MainWindow(shell)
        {
            Width = 1440,
            Height = 960,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -3000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Width = 1440;
        root.Height = 960;
        var canvas = new Canvas();
        canvas.Children.Add(root);
        window.Content = canvas;
        window.IsCompactSidebar = false;
        shell.DismissBannerCommand.Execute(null);
        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });

        async Task Settle(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.OnFrame(data.Poll());
                await Task.Delay(120);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
        }

        async Task ScrollToSection(double above = 18)
        {
            if (Descendants(root).OfType<GamingPage>().FirstOrDefault() is { } page
                && Descendants(page).OfType<ScrollViewer>().FirstOrDefault() is { } scroller
                && Descendants(page).OfType<TextBlock>().FirstOrDefault(b => b.Text == "Overclocking & Undervolting" && b.IsVisible) is { } title
                && scroller.Content is UIElement scrolled)
            {
                scroller.ScrollToVerticalOffset(Math.Max(0, title.TranslatePoint(new Point(0, 0), scrolled).Y - above));
                await Settle(6);
            }
        }

        var tuning = shell.Gaming.Tuning;
        TuningViewModel.CrashSettle = TimeSpan.Zero; // judge a crash at once (the app waits 15 s for a driver reset logged with it)
        shell.Navigate(shell.Gaming);
        window.NavList.SelectedItem = shell.Gaming;
        await Settle(20);
        tuning.Refresh();
        tuning.TargetText = "400,000";

        // The search in its long test.
        data.Tuning.HoldLongTests = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var search = tuning.FindCommand.ExecuteAsync(null);
        for (int i = 0; i < 300 && !tuning.RunStep.StartsWith("Stability test", StringComparison.Ordinal); i++)
        {
            await Task.Delay(20);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        await Settle(10);
        await ScrollToSection();
        Save(root, Path.Combine(output, "windows-tuning-running.png"));
        List<string> check = ["RUNNING", tuning.RunTitle, tuning.RunStep, $"progress {tuning.RunProgress:0.00}", .. tuning.RunLog];

        // Proven, then three hours of games and one crash that wasn't the card (as the app judges it).
        data.Tuning.HoldLongTests.SetResult();
        await search;
        var proven = DateTimeOffset.Now;
        data.Settings.Update("Tuning", s => s.Tuning.GameMinutes = 196);
        data.Tuning.Raise(new Coreloom.Core.Tuning.FaultEvent
        {
            Source = Coreloom.Core.Tuning.FaultSource.ProgramCrash,
            At = proven.AddHours(2).AddMinutes(10),
            Program = "SOTTR.exe",
            Module = "dxgi.dll",
            ExceptionCode = 0xC0000005,
            IsGame = true,
            Origin = "Application Error 1000",
        });
        await Settle(4);
        tuning.Reload();
        tuning.Refresh();
        await Settle(12);
        await ScrollToSection();
        Save(root, Path.Combine(output, "windows-tuning.png"));
        if (Descendants(root).OfType<TextBox>().FirstOrDefault(b => b.Name == "TargetBox") is { } box)
        {
            var host = Descendants(box).OfType<ScrollViewer>().FirstOrDefault();
            check.Add($"TargetBox: text \"{box.Text}\", {box.ActualWidth:0}×{box.ActualHeight:0}, visible {box.IsVisible}, viewport {host?.ViewportHeight:0.#} of {host?.ExtentHeight:0.#}, offset {host?.VerticalOffset:0.#}");
        }

        await ShootAsync(Path.Combine(output, "gaming-tuning.png"), new GamingPage { DataContext = shell.Gaming }, null, () => shell.Gaming.Refresh(data));
        check.AddRange(["", "PROVEN", tuning.AppliedName, tuning.AppliedDetail, tuning.ProofBadge, tuning.ProofText, tuning.GameTimeText, tuning.RunOutcome ?? "", tuning.TargetHint, tuning.FindNote, .. tuning.RunLog]);

        // A driver reset in a game: one notch back, which can be undone.
        data.Tuning.Raise(new Coreloom.Core.Tuning.FaultEvent
        {
            Source = Coreloom.Core.Tuning.FaultSource.DriverReset,
            At = proven.AddHours(3).AddMinutes(20),
            Program = "AlanWake2.exe",
            Origin = "Display 4101",
        });
        await Settle(6);
        tuning.IsActivityLogOpen = true;
        await Settle(8);
        Save(root, Path.Combine(output, "windows-tuning-log.png"));
        tuning.IsActivityLogOpen = false;
        check.AddRange(["", "LOG", tuning.Message ?? "", .. tuning.History.Select(e => $"{e.When} | {e.Tag} | {e.Text}{(e.CanUndo ? " [Undo]" : "")}")]);

        // A preset that isn't proven yet.
        if (tuning.Presets.FirstOrDefault(p => p.Id == "overclock") is { } balanced)
        {
            await balanced.ApplyCommand.ExecuteAsync(null);
        }

        await Settle(10);
        await ScrollToSection();
        Save(root, Path.Combine(output, "windows-tuning-unproven.png"));
        check.AddRange(["", "UNPROVEN", tuning.AppliedName, tuning.ProofBadge, tuning.ProofText, tuning.Message ?? "", $"CanProve {tuning.CanProve}"]);
        File.WriteAllLines(Path.Combine(output, "tuning-check.txt"), check);
        window.AllowClose = true;
        window.Close();
    }

    /// <summary>The health of a page's context (pages keep it in their protected context; the app's shell feeds it).</summary>
    private static SystemHealthViewModel HealthOf(PageViewModel page) =>
        ((PageContext)typeof(PageViewModel).GetProperty("Context", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(page)!).Health;

    /// <summary>
    /// The in-game overlay on the real screen (since 1.8.3), over a black window, after the theme has been applied again
    /// (as when the background or accent changes, which used to ask Windows for round corners on every window and gave
    /// the overlay a grey border on Windows 11): overlay-on-screen.png and the pixels at its window's edge in
    /// overlay-on-screen.txt. Then once more with round corners asked for, as before, for comparison
    /// (overlay-on-screen-rounded.png).
    /// </summary>
    private static async Task ShootOverlayOnScreenAsync(string output, ShellViewModel shell, SampleData data)
    {
        var black = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Black,
            Left = 0,
            Top = 0,
            Width = 640,
            Height = 400,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        black.Show();
        data.Settings.Update("Overlay", s => s.Overlay.Enabled = true);
        var overlay = new OverlayWindow(shell.Overlay) { Left = 80, Top = 60 };
        overlay.Show();
        for (int i = 0; i < 12; i++)
        {
            shell.OnFrame(data.Poll());
            await Task.Delay(120);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        ThemeService.Instance?.Apply(new AppearanceSettings { Theme = ThemePreference.Dark, ReducedMotion = true });
        await Task.Delay(800);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var report = new System.Text.StringBuilder();
        IntPtr hwnd = overlay.Handle;
        ScreenCapture.Save(new Int32Rect(0, 0, 640, 400), Path.Combine(output, "overlay-on-screen.png"));
        report.AppendLine("After the theme was applied again (1.8.3: the overlay is left out, and asks for no border or round corners):");
        report.AppendLine(ScreenCapture.DescribeEdge(hwnd));

        // The old behaviour for comparison: round corners asked for, as the theme did before 1.8.3.
        ScreenCapture.AskForRoundCorners(hwnd);
        await Task.Delay(800);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        ScreenCapture.Save(new Int32Rect(0, 0, 640, 400), Path.Combine(output, "overlay-on-screen-rounded.png"));
        report.AppendLine("With round corners asked for (before 1.8.3):");
        report.AppendLine(ScreenCapture.DescribeEdge(hwnd));
        File.WriteAllText(Path.Combine(output, "overlay-on-screen.txt"), report.ToString());

        overlay.Close();
        black.Close();
        data.Settings.Update("Overlay", s => s.Overlay.Enabled = false);
    }

    /// <summary>Draws an element at twice its size over the window's background into a PNG.</summary>
    private static IEnumerable<DependencyObject> Ancestors(DependencyObject node)
    {
        for (var parent = VisualTreeHelper.GetParent(node); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    private static void Save(FrameworkElement root, string file)
    {
        root.UpdateLayout();
        const double dpi = 192;
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            dc.DrawRectangle(Application.Current.TryFindResource("Brush.WindowBackground") as Brush ?? Brushes.Black, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi / 96), (int)Math.Ceiling(root.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(background);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file))
        {
            encoder.Save(stream);
        }

        Console.WriteLine($"{Path.GetFileName(file)}: {root.ActualWidth:0} × {root.ActualHeight:0}");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    internal static async Task ShootAsync(string file, FrameworkElement page, double? height, Action tick, double width = PageWidth, double dpi = Dpi)
    {
        page.Width = width;
        if (height is { } h)
        {
            page.Height = h;
        }

        // A canvas gives the page all the height it wants, so its scroll viewer shows everything.
        var canvas = new Canvas();
        canvas.Children.Add(page);
        var window = new Window
        {
            Width = 800,
            Height = 600,
            Left = -2000,
            Top = 0,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Content = canvas,
            Background = Application.Current.TryFindResource("Brush.WindowBackground") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)),
        };

        // As the main window sets them (Views/MainWindow.xaml), so text measures the same.
        window.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        window.FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        window.FontSize = 13;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(window, TextHintingMode.Fixed);
        window.Show();
        for (int i = 0; i < 12; i++)
        {
            tick();
            await Task.Delay(250);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        page.UpdateLayout();
        ClipCheck.Run(page, Path.GetFileName(file));
        width = page.ActualWidth;
        double pageHeight = page.ActualHeight;
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            dc.DrawRectangle(window.Background, null, new Rect(0, 0, width, pageHeight));
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * dpi / 96), (int)Math.Ceiling(pageHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(background);
        bitmap.Render(page);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file))
        {
            encoder.Save(stream);
        }

        Console.WriteLine($"{Path.GetFileName(file)}: {width:0} × {pageHeight:0}");
        window.Close();
    }
}
