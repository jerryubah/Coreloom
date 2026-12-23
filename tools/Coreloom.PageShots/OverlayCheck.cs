using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Coreloom.App.Overlay;
using Coreloom.Core.Overlay;
using Coreloom.Core.Settings;
using Coreloom.ViewModels;
using static Coreloom.App.Overlay.EtwNative;

namespace Coreloom.PageShots;

/// <summary>
/// 1.9.5: the in-game overlay checked on this (real) Windows with a small Direct3D game (tools/Coreloom.FrameProbe,
/// path in the FRAMEPROBE variable): what the frame counter costs the game with 1.9.4's event selection and with
/// 1.9.5's, then the whole overlay (Coreloom's own overlay service, frame counter, PresentMon and hotkey) over a game
/// with 2× frame generation that keeps putting its window on top. 1.9.6: the overlay drawn inside the game (Direct3D
/// 11 and 12) through Coreloom's overlay DLL, with screen pictures, and what each way of showing it costs the game.
/// Written to overlay-check.md.
/// </summary>
internal static partial class OverlayCheck
{
    private const int Rounds = 3;
    private const double CostSeconds = 6;

    public static async Task RunAsync(string output)
    {
        string? probe = Environment.GetEnvironmentVariable("FRAMEPROBE");
        var md = new StringBuilder();
        md.AppendLine("# In-game overlay check (2.1.0)");
        md.AppendLine();
        if (probe is null || !File.Exists(probe))
        {
            md.AppendLine($"The frame probe wasn't found (FRAMEPROBE={probe ?? "unset"}); nothing was checked.");
            File.WriteAllText(Path.Combine(output, "overlay-check.md"), md.ToString());
            return;
        }

        md.AppendLine($"Windows {Environment.OSVersion.Version}, {Environment.ProcessorCount} logical processors, elevated: {IsElevated()}. "
            + "The game is tools/Coreloom.FrameProbe: Direct3D 11 on WARP (this machine has no graphics card), a flip-model swap chain.");
        md.AppendLine();
        var log = new Coreloom.Core.Diagnostics.MemoryLogSink(600);
        Coreloom.Core.Diagnostics.Log.AddSink(log);
        try
        {
            await ViewsAsync(probe, output, md);
        }
        catch (Exception e)
        {
            md.AppendLine($"The Compact and Expanded check failed: {e}");
        }

        try
        {
            await CostAsync(probe, output, md);
        }
        catch (Exception e)
        {
            md.AppendLine($"The cost check failed: {e.Message}");
        }

        try
        {
            await PresentMonAloneAsync(probe, output, md);
        }
        catch (Exception e)
        {
            md.AppendLine($"The PresentMon check failed: {e}");
        }

        try
        {
            await InsideAsync(probe, output, md);
        }
        catch (Exception e)
        {
            md.AppendLine($"The in-game drawing check failed: {e}");
        }

        try
        {
            await OverlayAsync(probe, output, md);
        }
        catch (Exception e)
        {
            md.AppendLine($"The overlay check failed: {e}");
        }
        finally
        {
            Coreloom.Core.Diagnostics.Log.RemoveSink(log);
        }

        // What the overlay service and PresentMon logged during the overlay check (PresentMon's own messages included).
        var lines = log.Snapshot().Where(e => e.Category is "PresentMon" or "Overlay" or "Hotkey" or "FrameRate").Select(e => e.Format()).ToList();
        md.AppendLine("## The log during the overlay check");
        md.AppendLine();
        md.AppendLine("```");
        foreach (string line in lines.Take(140))
        {
            md.AppendLine(line.Length > 400 ? line[..400] + "…" : line);
        }

        md.AppendLine(lines.Count == 0 ? "(nothing from the overlay, the hotkey, the frame counter or PresentMon)" : $"({lines.Count} lines)");
        md.AppendLine("```");
        md.AppendLine();

        File.WriteAllText(Path.Combine(output, "overlay-check.md"), md.ToString());
    }

    // ---- 2. PresentMon by itself, its output as it comes --------------------------------------------------------

    /// <summary>
    /// PresentMon run directly on the game for a few seconds with Coreloom's command line (and two variations), its
    /// standard output and errors saved as they come (presentmon-raw-N.txt): what Coreloom gets to read.
    /// </summary>
    private static async Task PresentMonAloneAsync(string probe, string output, StringBuilder md)
    {
        md.AppendLine("## PresentMon by itself");
        md.AppendLine();
        string exe = PresentMonSource.ExecutablePath;
        if (!File.Exists(exe))
        {
            md.AppendLine($"- PresentMon isn't at {exe}.");
            md.AppendLine();
            return;
        }

        string report = Path.Combine(output, "probe-presentmon.txt");
        var run = RunProbeAsync(probe, "--seconds 36 --vsync --pcl fg", report);
        await Task.Delay(2500);
        int pid = FindProbe();
        md.AppendLine($"- The game: process {pid}, 2× frame generation markers, vsync.");
        string id = pid.ToString(CultureInfo.InvariantCulture);
        var variants = new (string Name, string[] Arguments)[]
        {
            ("Coreloom's command line", [.. PresentMonSource.Arguments(pid)]),
            ("Coreloom's command line with --no_track_display", [.. PresentMonSource.Arguments(pid), "--no_track_display"]),
            ("only the game and standard output", ["--process_id", id, "--output_stdout", "--session_name", "Coreloom-PresentMon", "--stop_existing_session"]),
        };
        for (int n = 0; n < variants.Length; n++)
        {
            var (name, arguments) = variants[n];
            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            foreach (string argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info)!;
            var bytes = new MemoryStream();
            var copy = process.StandardOutput.BaseStream.CopyToAsync(bytes);
            var errors = process.StandardError.ReadToEndAsync();
            bool exited = process.WaitForExit(8000);
            int? code = exited ? process.ExitCode : null;
            if (!exited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }

            await Task.WhenAny(Task.WhenAll(copy, errors), Task.Delay(3000));
            StopSessionNamed("Coreloom-PresentMon");
            byte[] raw = bytes.ToArray();
            string text = Encoding.UTF8.GetString(raw);
            var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            string stderr = errors.IsCompletedSuccessfully ? errors.Result : "(not read)";
            int nul = raw.Count(b => b == 0);
            File.WriteAllText(Path.Combine(output, $"presentmon-raw-{n}.txt"),
                $"arguments: {string.Join(' ', arguments)}\nexit: {(code is int c ? c.ToString(CultureInfo.InvariantCulture) : "still running after 8 s, stopped")}\n"
                + $"stdout bytes: {raw.Length} (NUL bytes {nul})\n--- stderr\n{stderr}\n--- stdout (first 24 KB)\n{(text.Length > 24576 ? text[..24576] : text)}");
            var csv = new PresentMonCsv();
            int parsed = rows.Count(r => csv.Read(r.TrimEnd('\r')) is not null);
            md.AppendLine($"- {name}: {(code is int e ? $"ended by itself (exit code {e})" : "ran 8 s")}, {raw.Length} bytes on standard output ({nul} NUL), {rows.Length} lines, {parsed} frames Coreloom could read"
                + (stderr.Trim().Length > 0 ? $"; errors: `{Shorten(stderr)}`" : "") + ".");
            if (rows.Length > 0)
            {
                md.AppendLine($"  - first line: `{Shorten(rows[0])}`");
                if (rows.Length > 1)
                {
                    md.AppendLine($"  - a frame: `{Shorten(rows[Math.Min(rows.Length - 1, 5)])}`");
                }
            }

            await Task.Delay(500);
        }

        await run;
        md.AppendLine();
    }

    private static string Shorten(string text)
    {
        string flat = text.Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ⏎ ", StringComparison.Ordinal).Replace("`", "'", StringComparison.Ordinal).Trim();
        return flat.Length > 600 ? flat[..600] + "…" : flat;
    }

    // ---- 1. What the frame counter costs the game ---------------------------------------------------------------

    private static async Task CostAsync(string probe, string output, StringBuilder md)
    {
        md.AppendLine("## What counting frames costs the game");
        md.AppendLine();
        md.AppendLine($"The game presents as fast as it can for {CostSeconds} s, {Rounds} rounds of each, taken in turn: no frame counter; the 1.9.4 session "
            + "(DXGI and Direct3D 9 asked for every keyword); the 1.9.5 session (Coreloom's own EtwFrameRateSource: present events only, keyword and "
            + "event-id filter). The game counts its own frames.");
        md.AppendLine();
        var results = new Dictionary<string, List<double>> { ["none"] = [], ["1.9.4"] = [], ["1.9.5"] = [] };
        var events = new Dictionary<string, List<double>> { ["1.9.4"] = [], ["1.9.5"] = [] };
        var presents = new Dictionary<string, List<double>> { ["1.9.4"] = [], ["1.9.5"] = [] };
        string? problem = null;
        for (int round = 0; round < Rounds; round++)
        {
            foreach (string config in new[] { "none", "1.9.4", "1.9.5" })
            {
                LegacyCounter? legacy = null;
                EtwFrameRateSource? current = null;
                if (config == "1.9.4")
                {
                    legacy = new LegacyCounter();
                    problem ??= legacy.Problem;
                }
                else if (config == "1.9.5")
                {
                    current = new EtwFrameRateSource();
                    if (!current.Acquire("check"))
                    {
                        problem ??= current.Problem;
                    }
                }

                var watch = Stopwatch.StartNew();
                var report = await RunProbeAsync(probe, $"--seconds {CostSeconds.ToString(CultureInfo.InvariantCulture)}", Path.Combine(output, $"probe-cost-{config}-{round}.txt"));
                double elapsed = watch.Elapsed.TotalSeconds;
                if (report.TryGetValue("fps_mean", out string? fps))
                {
                    results[config].Add(double.Parse(fps, CultureInfo.InvariantCulture));
                }

                if (legacy is not null)
                {
                    events[config].Add(legacy.Events / elapsed);
                    presents[config].Add(legacy.Presents / elapsed);
                    legacy.Dispose();
                }

                if (current is not null)
                {
                    events[config].Add(current.EventsSeen / elapsed);
                    presents[config].Add(current.EventsSeen / elapsed);
                    current.Dispose();
                }

                await Task.Delay(500);
            }
        }

        if (problem is not null)
        {
            md.AppendLine($"Event tracing reported: {problem}");
            md.AppendLine();
        }

        double baseline = Median(results["none"]);
        md.AppendLine("| Frame counter | Game FPS (median) | Each round | Change | Events delivered per second | Of them presents |");
        md.AppendLine("|---|---|---|---|---|---|");
        foreach (var (config, list) in results)
        {
            double median = Median(list);
            string change = config == "none" || baseline <= 0 ? "—" : $"{(median - baseline) / baseline * 100:+0.0;-0.0} %";
            string ev = events.TryGetValue(config, out var e) && e.Count > 0 ? Median(e).ToString("0", CultureInfo.InvariantCulture) : "—";
            string pr = presents.TryGetValue(config, out var p) && p.Count > 0 ? Median(p).ToString("0", CultureInfo.InvariantCulture) : "—";
            md.AppendLine($"| {config} | {median:0.0} | {string.Join(", ", list.Select(v => v.ToString("0", CultureInfo.InvariantCulture)))} | {change} | {ev} | {pr} |");
        }

        md.AppendLine();
    }

    /// <summary>1.9.4's frame-rate session: DXGI and Direct3D 9 enabled with every keyword, counting what arrives.</summary>
    private sealed unsafe class LegacyCounter : IDisposable
    {
        private const string Name = "Coreloom-Check-1.9.4";
        private readonly EventRecordCallback _callback;
        private readonly Thread? _thread;
        private ulong _session;
        private ulong _trace = InvalidProcessTraceHandle;
        private IntPtr _name;
        private long _events;
        private long _presents;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void EventRecordCallback(EventRecord* record);

        public LegacyCounter()
        {
            _callback = OnEvent;
            StopSessionNamed(Name);
            const int size = 120 + 1024;
            byte* buffer = stackalloc byte[size];
            new Span<byte>(buffer, size).Clear();
            var properties = (EventTraceProperties*)buffer;
            properties->Wnode.BufferSize = size;
            properties->Wnode.Flags = WnodeFlagTracedGuid;
            properties->Wnode.ClientContext = 1;
            properties->Wnode.Guid = Guid.NewGuid();
            properties->BufferSize = 64;
            properties->MinimumBuffers = 4;
            properties->MaximumBuffers = 32;
            properties->LogFileMode = EventTraceRealTimeMode | EventTraceNoPerProcessorBuffering | EventTraceUseMsFlushTimer;
            properties->FlushTimer = 50;
            properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
            uint status = StartTrace(out _session, Name, properties);
            if (status != ErrorSuccess)
            {
                Problem = $"the 1.9.4 session couldn't start ({status})";
                return;
            }

            foreach (var provider in PresentEvents.Providers)
            {
                var id = provider.Provider;
                EnableTraceEx2(_session, &id, EventControlCodeEnableProvider, TraceLevelInformation, ulong.MaxValue, 0, 0, IntPtr.Zero);
            }

            _name = Marshal.StringToHGlobalUni(Name);
            var logfile = new EventTraceLogfile
            {
                LoggerName = _name,
                ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord | ProcessTraceModeRawTimestamp,
                EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_callback),
            };
            _trace = OpenTrace(&logfile);
            _thread = new Thread(() =>
            {
                ulong handle = _trace;
                ProcessTrace(&handle, 1, IntPtr.Zero, IntPtr.Zero);
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        public string? Problem { get; }

        public long Events => Interlocked.Read(ref _events);

        public long Presents => Interlocked.Read(ref _presents);

        private void OnEvent(EventRecord* record)
        {
            Interlocked.Increment(ref _events);
            if (PresentEvents.IsPresent(record->EventHeader.ProviderId, record->EventHeader.EventDescriptor.Id))
            {
                Interlocked.Increment(ref _presents);
            }
        }

        public void Dispose()
        {
            if (_trace != InvalidProcessTraceHandle)
            {
                CloseTrace(_trace);
            }

            StopSessionNamed(Name);
            _thread?.Join(2000);
            if (_name != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_name);
            }
        }
    }

    // ---- 4. Drawn inside the game (1.9.6) -------------------------------------------------------------------

    /// <summary>
    /// The overlay drawn inside the game through Coreloom's overlay DLL: the probe is copied under a "steamapps\common"
    /// folder (so Coreloom takes it for a game), then run with Direct3D 11 and with Direct3D 12; what the DLL reports,
    /// what the overlay's window does, and a picture of the game's window on screen. Then what the game measures with
    /// no overlay, the overlay's window over it, and the overlay drawn inside it.
    /// </summary>
    private static async Task InsideAsync(string probe, string output, StringBuilder md)
    {
        Coreloom.App.Overlay.InGameDrawer.SettleTime = TimeSpan.FromSeconds(3); // 60 s in the app; the probe runs only ~10 s
        md.AppendLine("## Drawn inside the game (1.9.6)");
        md.AppendLine();
        string dll = Path.Combine(AppContext.BaseDirectory, "CoreloomOverlay64.dll");
        md.AppendLine($"- The overlay DLL next to the app: {(File.Exists(dll) ? $"{new FileInfo(dll).Length / 1024} KB" : "**missing**")}.");
        string game = CopyAsGame(probe);
        md.AppendLine($"- The probe, copied as a game: `{game}`.");

        var data = new SampleData();
        var shell = SampleSettings.Shell(data, new SampleReleases(none: true));
        var settings = data.Settings;
        settings.Update("Overlay", s =>
        {
            s.Overlay.Enabled = true;
            s.Overlay.HasBeenEnabled = true;
            s.Overlay.Hotkey = OverlayHotkey.Default;
            s.Overlay.Revision = OverlaySettings.CurrentRevision; // (an older revision turns drawing inside off, 1.9.7)
            s.Overlay.DrawInsideGames = true;
            s.Overlay.Position = OverlayPosition.TopLeft;
            s.Overlay.View = OverlayView.Lines; // what this check reads; the panels have their own (ViewsAsync)
            s.Overlay.Items = OverlayCatalog.Normalize([OverlayCatalog.Fps, OverlayCatalog.InputLatency, OverlayCatalog.FrameGraph, OverlayCatalog.GpuLoad, OverlayCatalog.GpuTemperature]);
        });
        using var frameRates = new EtwFrameRateSource();
        using var insights = new PresentMonSource();
        var service = new OverlayService(shell, settings, Dispatcher.CurrentDispatcher, frameRates, insights);
        service.Start();
        await Pump(shell, data, 1);
        AllowSetForegroundWindow(-1);

        foreach (string api in new[] { "11", "12" })
        {
            string report = Path.Combine(output, $"probe-inside-d3d{api}.txt");
            var run = RunProbeAsync(game, $"--seconds 26 --vsync --pcl fg{(api == "12" ? " --d3d12" : "")}", report);
            var watch = Stopwatch.StartNew();
            int pid = 0;
            while (watch.Elapsed.TotalSeconds < 14 && !(service.DrawingInside && watch.Elapsed.TotalSeconds > 8))
            {
                await Pump(shell, data, 0.5);
                pid = pid == 0 ? FindProbe() : pid;
            }

            await Pump(shell, data, 2);
            var state = pid > 0 ? service.InGame?.Report(pid) : null;
            md.AppendLine($"- **Direct3D {api}**, after {watch.Elapsed.TotalSeconds:0} s: drawn inside **{service.DrawingInside}**; the DLL reports "
                + (state is { } r ? $"state {r.State} (2 = drawing), Direct3D {r.Api}, {r.BackWidth}×{r.BackHeight}, {r.FramesDrawn} frames drawn, error 0x{r.Error:X8}" : "nothing (not loaded)")
                + $"; overlay line **{Line(shell)}**; on the Gaming page: \"{shell.Gaming.OverlaySettings.DrawStatus}\".");
            ScreenCapture.Save(new System.Windows.Int32Rect(100, 100, 1000, 580), Path.Combine(output, $"overlay-inside-d3d{api}.png"));
            var result = await run;
            md.AppendLine($"  - The game: {Get(result, "fps_mean")} FPS, {Get(result, "presents")} presents{(result.TryGetValue("error", out string? error) ? $", error: {error}" : "")}; picture overlay-inside-d3d{api}.png.");
            await Pump(shell, data, 1);
        }

        // What it costs: the game presents as fast as it can with no overlay, with the overlay's window over it, and with
        // the overlay drawn inside it, in turn.
        md.AppendLine();
        md.AppendLine("What each way costs the game (Direct3D 11, presenting as fast as it can, 7 s a round, 3 rounds in turn):");
        md.AppendLine();
        var fps = new Dictionary<string, List<double>> { ["no overlay"] = [], ["its window over the game"] = [], ["drawn inside the game"] = [] };
        var inside = new List<bool>();
        for (int round = 0; round < Rounds; round++)
        {
            foreach (string way in fps.Keys)
            {
                settings.Update("Overlay", s =>
                {
                    s.Overlay.Enabled = way != "no overlay";
                    s.Overlay.DrawInsideGames = way == "drawn inside the game";
                });
                await Pump(shell, data, 0.5);
                var run = RunProbeAsync(game, "--seconds 7", Path.Combine(output, $"probe-inside-cost-{fps.Keys.ToList().IndexOf(way)}-{round}.txt"));
                bool sawInside = false;
                for (int i = 0; i < 14; i++)
                {
                    await Pump(shell, data, 0.5);
                    sawInside |= service.DrawingInside;
                }

                var result = await run;
                if (result.TryGetValue("fps_mean", out string? value))
                {
                    fps[way].Add(double.Parse(value, CultureInfo.InvariantCulture));
                }

                if (way == "drawn inside the game")
                {
                    inside.Add(sawInside);
                }
            }
        }

        double baseline = Median(fps["no overlay"]);
        md.AppendLine("| The overlay | Game FPS (median) | Each round | Change | Time it adds to each frame |");
        md.AppendLine("|---|---|---|---|---|");
        foreach (var (way, list) in fps)
        {
            double median = Median(list);
            string change = way == "no overlay" || baseline <= 0 ? "—" : $"{(median - baseline) / baseline * 100:+0.0;-0.0} %";
            string added = way == "no overlay" || baseline <= 0 || median <= 0 ? "—" : $"{(1e6 / median) - (1e6 / baseline):0} µs";
            md.AppendLine($"| {way} | {median:0.0} | {string.Join(", ", list.Select(v => v.ToString("0", CultureInfo.InvariantCulture)))} | {change} | {added} |");
        }

        md.AppendLine();
        md.AppendLine($"Drawn inside in each \"inside\" round: {string.Join(", ", inside)}. This machine draws with WARP (the processor), in a 960×540 "
            + "window, so Windows composes the game either way: the frames a window costs on a real graphics card (it stops the game being shown "
            + "directly) can't happen here. Drawn inside, the processor also draws the overlay's pixels into every frame here, which a graphics "
            + "card does in a few microseconds; the time per frame is what matters (at 120 FPS a frame has 8,333 µs).");
        md.AppendLine();
        service.Dispose();
    }

    /// <summary>The probe's folder copied under a "steamapps\common" folder in the temp folder; returns the copied program.</summary>
    private static string CopyAsGame(string probe)
    {
        string source = Path.GetDirectoryName(probe)!;
        string target = Path.Combine(Path.GetTempPath(), "coreloom-check", "steamapps", "common", "Frame Probe");
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        return Path.Combine(target, Path.GetFileName(probe));
    }

    // ---- 3. The whole overlay over a game ------------------------------------------------------------------

    private static async Task OverlayAsync(string probe, string output, StringBuilder md)
    {
        md.AppendLine("## The overlay over a game with 2× frame generation that keeps itself on top");
        md.AppendLine();
        var data = new SampleData();
        var shell = SampleSettings.Shell(data, new SampleReleases(none: true));
        var settings = data.Settings;
        settings.Update("Overlay", s =>
        {
            s.Overlay.Enabled = true;
            s.Overlay.HasBeenEnabled = true;
            s.Overlay.Hotkey = OverlayHotkey.Default;
            s.Overlay.View = OverlayView.Lines;
            s.Overlay.Items = OverlayCatalog.Normalize([OverlayCatalog.Fps, OverlayCatalog.FrameTime, OverlayCatalog.InputLatency, OverlayCatalog.FrameGraph, OverlayCatalog.GpuLoad]);
        });
        using var frameRates = new EtwFrameRateSource();
        using var insights = new PresentMonSource();
        var service = new OverlayService(shell, settings, Dispatcher.CurrentDispatcher, frameRates, insights);
        service.Start();
        await Pump(shell, data, 1);
        md.AppendLine($"- Hotkey listens with: **{service.HotkeyMethod ?? "nothing"}**; PresentMon: {(insights.IsAvailable ? "found next to the app" : insights.Problem)}");

        AllowSetForegroundWindow(-1);
        string fgReport = Path.Combine(output, "probe-overlay-fg.txt");
        var run = RunProbeAsync(probe, "--seconds 40 --vsync --pcl fg --topmost", fgReport);
        await Pump(shell, data, 12);
        int pid = FindProbe();
        int quns = SHQueryUserNotificationState(out int state) == 0 ? state : -1;
        md.AppendLine($"- The game (process {pid}) in front; Windows' notification state: {quns} (3 would be exclusive fullscreen, when the overlay steps aside).");
        md.AppendLine($"- After 12 s: overlay FPS line **{Line(shell)}**; PresentMon following process {insights.FollowedProcessId}{(insights.WithoutDisplayTracking ? ", without display tracking (no display events here)" : ", with display tracking")}.");
        if (pid > 0 && insights.Get(pid) is { } fg)
        {
            md.AppendLine($"- PresentMon's sums: shown {fg.DisplayedFps:0.0} FPS, rendered {fg.RenderedFps:0.0} FPS ({fg.Source}), frame generation {(fg.FrameGenerationFactor is int f ? f + "×" : "not seen")}, PC latency {Ms(fg.PcLatency)}, input to photon {Ms(fg.InputLatency)}.");
        }
        else
        {
            md.AppendLine("- PresentMon's sums: none yet.");
        }

        // Keyboard and mouse input into the game, then the latency reading.
        for (int i = 0; i < 12; i++)
        {
            SendClick();
            SendKey(0x41);
            await Pump(shell, data, 0.4);
        }

        await Pump(shell, data, 2);
        md.AppendLine($"- After 12 clicks and key presses: overlay FPS line **{Line(shell)}**" + (pid > 0 && insights.Get(pid) is { } after ? $"; input to photon {Ms(after.InputLatency)}, PC latency {Ms(after.PcLatency)}." : "."));

        // The hotkey (End): off, then on again, from inside the game.
        SendKey(0x23);
        await Pump(shell, data, 1.5);
        bool offByHotkey = !settings.Current.Overlay.Enabled;
        SendKey(0x23);
        await Pump(shell, data, 1.5);
        bool onByHotkey = settings.Current.Overlay.Enabled;
        md.AppendLine($"- End pressed in the game: overlay off **{offByHotkey}**, pressed again: on **{onByHotkey}**.");

        await run;
        var report = ReadReport(fgReport);
        md.AppendLine($"- The game put its window back on top {Get(report, "reasserts")} times in 40 s (it checks every 100 ms); the overlay claimed the top **{service.Claims}** times "
            + $"and stayed under it {service.Yields} times (1.9.4 claimed it at every half-second check it found itself covered). The game measured {Get(report, "fps_mean")} FPS.");

        // 1.9.8: a game that makes a test present (DXGI_PRESENT_TEST) before every frame, as some engines do to see whether
        // their window can still be shown: FPS must be the game's own count, not twice it.
        string testReport = Path.Combine(output, "probe-overlay-present-test.txt");
        long calls0 = frameRates.StartsSeen, frames0 = frameRates.EventsSeen, tests0 = frameRates.LeftOut.Tests;
        var testRun = RunProbeAsync(probe, "--seconds 14 --vsync --present-test", testReport);
        await Pump(shell, data, 11);
        string testLine = Line(shell);
        await testRun;
        var tested = ReadReport(testReport);
        var (testsLeft, nestedLeft, seesStops) = frameRates.LeftOut;
        md.AppendLine($"- A game making a test present before every frame, after 11 s: overlay FPS line **{testLine}**; the game measured {Get(tested, "fps_mean")} FPS "
            + $"and made {Get(tested, "test_presents")} test presents. Since it started (all programs): {frameRates.StartsSeen - calls0} present calls, {frameRates.EventsSeen - frames0} counted as frames, "
            + $"{testsLeft - tests0} test presents left out, {nestedLeft} presents inside other presents left out in this session; present stops {(seesStops ? "seen" : "not seen")}.");

        // Turning the readings off stops PresentMon and its trace session.
        settings.Update("Overlay", s => s.Overlay.Items = [OverlayCatalog.Fps]);
        await Pump(shell, data, 2);
        int left = Process.GetProcessesByName("PresentMon").Length;
        uint session = StopSessionNamed("Coreloom-PresentMon"); // 4201: no such session
        md.AppendLine($"- Input latency turned off: PresentMon processes left {left}; its trace session {(session == 4201 ? "gone" : $"still there (stopping it returned {session})")}.");
        service.Dispose();
        md.AppendLine();
    }

    private static string Line(ShellViewModel shell) =>
        shell.Overlay.Groups.FirstOrDefault() is { } g ? string.Join("  ", g.Values.Select(v => v.HasUnit ? $"{v.Number} {v.Unit}" : v.Number)) : "(no lines)";

    private static string Ms(double? value) => value is double v ? $"{v:0.0} ms" : "none";

    private static async Task Pump(ShellViewModel shell, SampleData data, double seconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            shell.OnFrame(data.Poll());
            await Task.Delay(100);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    private static int FindProbe() => Process.GetProcessesByName("Coreloom.FrameProbe").FirstOrDefault()?.Id ?? 0;

    private static async Task<Dictionary<string, string>> RunProbeAsync(string probe, string arguments, string report)
    {
        File.Delete(report);
        using var process = Process.Start(new ProcessStartInfo(probe, $"{arguments} --out \"{report}\"") { UseShellExecute = false })!;
        await process.WaitForExitAsync();
        return ReadReport(report);
    }

    private static Dictionary<string, string> ReadReport(string path) =>
        File.Exists(path)
            ? File.ReadAllLines(path).Where(l => l.Contains('=')).ToDictionary(l => l[..l.IndexOf('=')], l => l[(l.IndexOf('=') + 1)..])
            : [];

    private static string Get(Dictionary<string, string> report, string key) => report.TryGetValue(key, out string? value) ? value : "?";

    private static double Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2;
    }

    private static bool IsElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    // SendInput: INPUT is 40 bytes on x64 (type, then the union at offset 8).
    private static unsafe void SendKey(ushort key)
    {
        byte* inputs = stackalloc byte[80];
        new Span<byte>(inputs, 80).Clear();
        *(uint*)inputs = 1; // INPUT_KEYBOARD
        *(ushort*)(inputs + 8) = key;
        *(uint*)(inputs + 40) = 1;
        *(ushort*)(inputs + 48) = key;
        *(uint*)(inputs + 52) = 2; // KEYEVENTF_KEYUP
        SendInput(2, inputs, 40);
    }

    private static unsafe void SendClick()
    {
        byte* inputs = stackalloc byte[120];
        new Span<byte>(inputs, 120).Clear();
        // a small move, then left button down and up (MOUSEINPUT: dx, dy, mouseData, dwFlags at +8, +12, +16, +20)
        *(uint*)inputs = 0;
        *(int*)(inputs + 8) = 3;
        *(int*)(inputs + 12) = 2;
        *(uint*)(inputs + 20) = 0x0001; // MOUSEEVENTF_MOVE
        *(uint*)(inputs + 40) = 0;
        *(uint*)(inputs + 60) = 0x0002; // LEFTDOWN
        *(uint*)(inputs + 80) = 0;
        *(uint*)(inputs + 100) = 0x0004; // LEFTUP
        SendInput(3, inputs, 40);
    }

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, byte* inputs, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}
