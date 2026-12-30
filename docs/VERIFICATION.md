# Verification report

This file states plainly what has been verified about Coreloom and what hasn't. Update it as on-device testing
results come in.

## Build environment

Coreloom was developed in a Linux container with these properties:

- .NET SDK 10.0.112, runtime 10.0.12
- No Windows, no GPU
- **No access to nuget.org** (blocked by the environment's network policy)

That last point had consequences:

- The real NuGet packages couldn't be restored: CommunityToolkit.Mvvm, LibreHardwareMonitorLib, xunit.v3
  and the Windows Desktop (WPF) reference pack.
- To compile and test anyway, a local harness replaced them with stand-ins:
  - a minimal xUnit-compatible runner (Fact/Theory/InlineData/Assert subset);
  - a minimal MVVM shim (ObservableObject, RelayCommand, AsyncRelayCommand);
  - an API stub of LibreHardwareMonitorLib.
- The stand-ins are not part of the repository. The repository references the real packages, pinned in
  `Directory.Packages.props`. Their versions were checked to exist on nuget.org.

## Verified here

| What | How | Result |
|---|---|---|
| `Coreloom.Core` compiles | `dotnet build` (net10.0) | ✅ |
| Core unit tests: telemetry engine, history ring buffers, M4 downsampling, axis/curve math, alerts, settings persistence, formatting, semantic versions, release selection, checksum parsing, resumable download, SMBIOS parsing, diagnostic report incl. redaction | Real test code run through the shim runner | ✅ 160 passed, 0 failed (includes the settings-import, vendor-detection and splash-policy tests) |
| `Coreloom.Hardware` compiles | `dotnet build` targeting net10.0-windows from Linux. LibreHardwareMonitor adapter compiled against an API stub whose signatures were checked against the v0.9.6 sources (`Computer`, `IHardware`, `ISensor`, `SensorType`, `HardwareType`). | ✅ |
| Hardware mapping tests: LibreHardwareMonitor sensor name → canonical metric, GPU directory, disk matching, NVML return codes | shim runner | ✅ 47 passed. The 8 Windows integration tests were skipped, as designed, on Linux. |
| `Coreloom.ViewModels` compiles | `dotnet build` (net10.0) with the MVVM shim | ✅ |
| View-model tests: metric formatting and unavailable reasons, °F conversion, dashboard layout, overview cards, CSV export, settings service, shell navigation, section disabling, tray text, polling interval, sign-in task sync, custom accent, alert rule editing, history selection, vendor marks on the GPU and CPU pages | shim runner | ✅ 23 passed |
| `CoreloomDiag` compiles | `dotnet build` | ✅ |
| `Coreloom.App` C# is syntactically valid | Roslyn parse of all source files (97 files under `src`, 14 under `tests`), language version `preview` | ✅ 0 errors |
| `Coreloom.App` C# uses the Core/Hardware/ViewModels APIs correctly | Roslyn semantic compile **without** WPF references, keeping method-body errors. Every remaining error was checked to come only from missing WPF/WinForms types or members, XAML-generated members (`InitializeComponent`, `x:Name` fields) or source-generated P/Invokes. A probe file confirmed that this setup does catch wrong member names on Coreloom's own types. | ✅ No errors in Coreloom's own APIs |
| XAML consistency (15 files, 149 resource keys) | `python3 build/check-xaml.py`, which checks: well-formed XML; x:Class ↔ code-behind; StaticResource defined before use; DynamicResource keys exist (including the brushes ThemeService creates at runtime); event handlers exist; `ElementName` targets exist; 396 binding paths resolve to known properties; icon keys; pack URIs (including linked resources and every embedded font family); settings sections. A mutation test confirmed it catches typos. | ✅ |

## Reported by the owner (not independently verified here)

The first Windows build (as Vigil, before the rename) went through three rounds of fixes on GitHub Actions and
on the owner's PC: the CI build is green, and after the last fix the owner reported that the app starts and
runs without errors. That settles that the XAML compiles and the app launches. It does **not** settle sensor
accuracy, overhead, or the details below, and none of it was observed by the author.

The first CI run with the vendor-mark, tuning and splash changes (run #6) failed in the Windows job's XAML compile:
"Tags of type 'PropertyArrayStart' are not supported in template sections" at `Templates.xaml` line 522. The tuning
chart's `Points` property was array-typed, which WPF can't set inside a template. It is now `IReadOnlyList<T>`, and
`check-xaml.py` flags array-typed dependency properties. With that fix the Windows build went green and the owner
ran the app, including the GPU tuning panel. The owner then asked for the tuning feature (overclock indicator,
*Tuning* button and panel) to be removed; it was, and the vendor marks stayed.

## Changes in this version and what backs them

| Change | What was done here | Not verified here |
|---|---|---|
| Inter + JetBrains Mono, sharper text | Fonts embedded as `Resource`s; Display text formatting, fixed hinting, ClearType hints; `check-xaml.py` confirms every referenced family exists in the embedded files | How the text actually looks and renders at your DPI |
| Animation rate up to the display's refresh rate | Frame-rate override from `EnumDisplaySettings`; page views cached | Real smoothness on a 240 Hz panel (WPF treats the rate as a request, and the DWM decides what is shown) |
| Leak hygiene | Chart/donut/sparkline handlers detach on `Unloaded`; bound immutable items are weak-event safe; per-frame arrays reused; managed heap and handle count are shown in Settings › Diagnostics | That memory stays flat over hours: no leak profiler was run. Use the checklist in TESTING-ON-YOUR-PC.md |
| Always runs as administrator | `requireAdministrator` manifest; sign-in task replaces the Run key; old UI and commands removed; unit tests for the task sync | The UAC prompt, the elevated task actually starting at sign-in, the uninstaller's task removal |
| Renamed Coreloom + supplied icon | Whole-repo rename; the supplied `coreloom.ico` and PNGs are used byte-for-byte (`cmp` identical) for the exe, window, tray (PNG sizes), installer and shortcuts; settings import is unit-tested | That the compiled exe, installer and shortcuts show the icon (needs a Windows build); Windows may show a cached old icon until the icon cache refreshes |

### Vendor marks

| Change | What was done here | Not verified here |
|---|---|---|
| Vendor mark next to the CPU and GPU names | `HardwareVendors` (vendor string first, device name second) is unit-tested with GeForce/RTX/Quadro, Radeon/Ryzen/EPYC, Intel/Arc/Xeon names and ambiguous input; `BrandMark` shows a supplied file or a text badge; `check-xaml.py` confirms the resource pack URI and the wildcard `Resource` item | That a real logo file loads and looks right at your DPI and on both themes. No third-party logos are bundled, so the badge is what you see until you add files |

### Startup splash

| Change | What was done here | Not verified here |
|---|---|---|
| Splash window (native XAML port of the supplied kit) | Layout numbers taken from the kit's `splash.css` measured at 700 × 370 in Chromium with the embedded Inter (the measured layout matches the supplied preview PNG); icon is the approved `png/coreloom-512.png`, byte-identical to the kit's `coreloom-app-icon.png`; `check-xaml.py` confirms the pack URIs, the embedded font, and that the splash uses no App.xaml resources | How it actually renders on Windows (letter spacing, gradients, sharpness at 125–200 %), and that `CenterScreen` puts it on the monitor with the mouse |
| Splash on its own UI thread | Code review; Roslyn checks show only the expected "WPF types missing" errors; `InheritanceBehavior` isolation enforced by `check-xaml.py` | That the line keeps moving while the dashboard is built, and that nothing cross-thread throws at runtime |
| Readiness and handoff (cloak → first frame → minimum 850 ms → raise splash → uncloak → crossfade) | Timing rules unit-tested in `SplashPolicyTests` (start-hidden rule, minimum time, reduced motion, timing ranges from the brief) | That `DWMWA_CLOAK` hides the first frames as intended, the crossfade looks smooth, focus lands on the dashboard, and no extra taskbar/Alt+Tab entry appears |
| Failure and exit paths | Error state plus the existing dialogs (a splash not yet on screen is cancelled so it can't cover the dialog); every exit path closes the splash; background thread; 10 s watchdog for a window that never paints | Behaviour of a real failed start |
| Independent read-through | A separate review pass over the splash code looked for compile errors, cross-thread access and lifecycle bugs. It found no compile or threading problems; its lifecycle findings (late splash over the error dialog, minimum time counted before the splash appeared, a blocking cross-thread call, watchdog priority, double close, live-region announcements) were fixed | Still not a substitute for compiling and running on Windows |

### Automatic updates

How this change was checked in the Linux container (no Windows, no nuget.org):

- **Core tests: 199 passed** (160 before, plus 39 new for the release-notes summary, the pending-update store,
  installer verification and link refusal, clean-up of old installers, the install policy and installer arguments, launch tracking and the
  downloader's link hardening, and reading one release by tag), through the stand-in xUnit runner.
- **View-model tests: 44 passed** (23 before, plus 21 new for the update state machine against a fake GitHub:
  automatic download → verify → ready → install, automatic updates off, portable copies, checksum mismatch,
  restoring a download after a restart, startup install and its attempt cap, `--update-failed`, untrusted or
  changed installers, idle-time installs, the "Updated to" banner, skip, a newer release replacing a download,
  failed checks, the shell badge, and What's new after updating from 1.0.0, which left no notes behind).
- **`Coreloom.App` compiles against the real WPF API surface.** WPF's reference-assembly sources (dotnet/wpf
  `src/*/ref/*.cs`) were compiled into a reference assembly and the whole app (`App.xaml.cs`, services, views'
  code-behind, the new trust store and idle detection, the source-generated P/Invokes) was compiled against it,
  with the XAML compiler's generated members (`InitializeComponent`, `x:Name` fields) produced from the XAML.
  Only the WinForms `NotifyIcon`, a few `System.Drawing` members and `SystemEvents` were stubbed. 0 errors,
  0 warnings, and a probe with wrong member names on WPF and Coreloom types was rejected as expected. This is
  stronger than the earlier Roslyn-without-WPF check, but the XAML itself is still only checked by
  `check-xaml.py` (passed: 15 files, 151 resource keys, 435 bindings; a mutation test caught typos in the new
  bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Background download + verification | Unit tests against a fake GitHub (listing, `SHA256SUMS.txt`, installer bytes) | Real downloads from GitHub, proxies, a 70 MB installer |
| Install at next start / while idle / *Restart to update* | Policy and state machine unit-tested; idle detection uses `GetLastInputInfo` and the CPU/GPU load already measured | That the installer runs, closes Coreloom and relaunches it (`/UPDATE=1`, `/MINIMIZED=1`) |
| Installer rollback relaunch (`--update-failed`) | Pascal code reviewed; the arguments the app passes are tested against the script's parameter names | Inno Setup compiling the new `[Code]` and the rollback path on a real failure |
| HKLM trust store | Code review; the view model's trust logic is tested with an in-memory store | Writing/reading `HKLM\SOFTWARE\Coreloom\Updates` on Windows |
| Settings › Updates, badge, banner, tray item | XAML checks; bindings resolve; app compiles | How it all looks and behaves on screen |
| Release workflow: existing release, re-run by tag | YAML parses; PowerShell reviewed | A real run. (The likely reason `v1.0.0` was published without its files: its release already existed when the workflow tried to create it, and that step failed.) |

### Overview header and page layout (after 1.1.0)

- **Core tests: 241 passed** (199 before, plus 42 for `SystemDescriptions`: board vendor names and placeholder
  values, GPU badges and card sizes for NVIDIA/AMD/Intel names, memory, cores and Windows lines).
- **View-model tests: 50 passed** (44 before, plus 6: the Overview header from the fixture's summary and GPU list,
  the header following the selected GPU, and the two-column sensor split).
- **`Coreloom.App` compiles** against the WPF reference assembly as above, including `PcIllustration`, `PcImages`,
  `ScrollChain` and the new `AdaptiveGrid.RowSpacing`: 0 errors, 0 warnings.
- **XAML checks passed** (16 files, 153 resource keys, 456 bindings). A mutation test caught a misspelt header
  binding, a misspelt illustration binding and an undefined style. The checker now also resolves `Resource` items
  whose `Link` uses `%(Filename)%(Extension)`.
- `build/pc-illustration.py` regenerates `PcIllustration.xaml` byte-for-byte, and its SVG output was rendered in
  Chromium for two hardware variants and accents to check the drawing.

| Change | What was done here | Not verified here |
|---|---|---|
| Overview header and PC drawing | Unit tests for the text; bindings checked; SVG renders of the same shapes | How the XAML drawing renders in WPF (gradients, the accent mask, sharpness at your scaling) |
| Optional `pc.png` | Code review; loader decodes once, size-capped, errors fall back to the drawing | Loading a real file on Windows |
| GPU specifications beside VRAM, sensors in two columns | Split logic unit-tested; XAML checks | The final look at your window size, and the wheel hand-off from the inner list to the page |

### Install update for every copy (after 1.1.0)

- **Core tests: 269 passed** (241 before, plus 28: `FolderUpdate` staging, applying and cleaning up, keeping `Data`
  and `portable.txt`, zips with a top folder, unsafe paths and non-Coreloom zips refused with nothing left behind,
  a failed copy undone file by file, links planted in the work folder, the helper's location and arguments, and
  picking the installer or the zip per kind of copy).
- **View-model tests: 53 passed** (50 before, plus 3, and the update tests rewritten for *Install update*: one click
  downloads, verifies and installs; portable copies download the zip and install in place; a download for the
  other kind of copy is discarded; an update that can't be unpacked stays ready and explains; a release without
  the needed package explains).
- **`Coreloom.App` compiles** against the WPF reference assembly with the helper mode, the per-copy registry key and
  the new Settings card: 0 errors, 0 warnings. **XAML checks passed** (16 files, 153 keys, 453 bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| *Install update* (download if needed → install → reopen) | View-model tests against a fake GitHub | The whole round trip on Windows |
| In-place update of portable copies | File operations unit-tested on Linux (staging, copy, rollback, cleanup) | Windows specifics: the elevated helper starting without a prompt, locked files and antivirus timing, the hidden `.coreloom-update` folder, the splash while copying, `Compress-Archive` zips from the real release |
| Per-copy trust key `HKLM\SOFTWARE\Coreloom\Updates\Copies\<id>` | Code review | Registry writes and clean-up on Windows |

### 1.5.1: the cards show the latest run, GPU scores on a 10,000-point scale

- **Tests.** Core tests: 681 passed (new: GPU tests score 10,000 at the reference rate, 1.5.0 GPU results multiplied by
  ten once with rates untouched and the CPU and stress results left alone, the scale saved in `benchmarks.json` and a
  file written by 1.5.0 read on the new scale; the one- and two-thread timing test no longer compares the two rates,
  which failed once on a busy build machine). View-model tests: 177 passed (the cards show the latest run and its
  parts, a run below the best is what the card shows while the Best badge stays on the best, a 1.5.0 GPU result of
  37,000 reads 370,000 on the card and in its details).
- **Seen as rendered on Windows.** Page shots of the Benchmarking page: the cards with the latest run and "Latest run ·
  date, time", no badge on them, the Best badges in the list, and GPU scores in the hundreds of thousands fitting the
  cards, the list and the details table at 1600 and 1000 DIP.
- **GitHub Actions.** Branch CI on `release-1.5.1` and `release-1.5.1-b` passed: 941 tests on Windows (Core 681, view
  models 177, Hardware 83; on `-b` the timer check skipped itself on a slow runner timer, as it's designed to), and
  the Linux tests.
- **Release build.** The first release run failed in one view-model test: its fake stress load described an error
  before counting it, so the page sometimes took it for a stopped load. Real loads count first; the page now reads a
  load's failure before its count (so it can't mix the two up whatever the order), the fake counts first, and branch
  CI passed again on both branches before releasing.
- **Not verified:** a GPU run on your RTX 5090 on the new scale (it's the old scale × 10, so your ~37,000 should read
  ~370,000).

### 1.5.0: the Benchmarking page (CPU and GPU benchmarks, saved results with a Best badge, details, stress tests)

- **CPU benchmark, measured.** All eight tests ran in the Linux sandbox (2.8 GHz Xeon, 2 threads) and on GitHub's
  Windows runner (Ice Lake Xeon, 4 threads): every test gives the same answer for the same seed, the references are
  the sandbox's single-thread rates (so it scores 1,000 per test), and the runner scored about 1,700 single-core and
  4,000–4,300 multi-core on two runs. Memory bandwidth and latency were measured on both. **Not measured on your PC:**
  what a Ryzen 9 9950X3D scores, how steady its scores are run to run, and how Windows' scheduler spreads 32 threads.
- **GPU benchmark, on WARP only.** The Direct3D 11 code (adapter listing, device, run-time HLSL compilation, buffers,
  render target, event query, read-backs) and all five shaders ran on WARP, Windows' software renderer, on the build
  machine: at full size from the page-shot tool (Lighting 0.4 fps, Ray marching 2.3 fps, Compute 60 GFLOPS, Memory
  bandwidth 17.5 GB/s, Physics 1.0 billion pairs/s on four CPU threads), and at small size in the Hardware tests, which
  also check that every answer is the same on every run, that a broken shader reports the compiler's message, that
  cancelling works and that the GPU stress load runs without errors. **Not verified:** any real graphics card (the
  runner has none), so the RTX 5090's scores, how long each test takes on it, and the reference rates (estimates from
  each shader's arithmetic for a ~2.5 TFLOPS, ~110 GB/s card) are unchecked.
- **Stress test.** The processor load ran 40 s at full size on every sandbox thread with no calculation errors (the
  answers stay the same as the code is recompiled by .NET's tiered JIT). Loops, stability, the pass rule, the
  temperature guard and stopping on an error or a driver reset are unit- and view-model-tested with fake loads. **Not
  verified:** a real overclock caught by it, real thermals, or whether background activity on a desktop pushes
  stability under 97 %.
- **Readings and tuning notes.** Unit-tested from recorded readings: PBO likely on / off / not reached against the stock
  PPT, a raised, default and lowered GPU power limit, clocks past the rated maximum, the clock-limit reasons. On your PC
  they depend on LibreHardwareMonitor's and NVML's readings, which weren't available here.
- **Seen as rendered on Windows.** The page-shot tool drew the Benchmarking page over sample results (a 9950X3D and an
  RTX 5090) at 1600 and 1000 DIP: idle with saved results and badges, a CPU benchmark running, a stress test running
  with its loops, and the CPU, GPU and stress details (top and scrolled to the end). The pictures were looked at, and
  the spacing of the comma in scores, the stress tiles (only the tested parts), the group labels and the system rows
  were fixed from them.
- **Tests.** Core tests: 678 passed (new: the CPU tests' answers, scoring, the run and cancelling, results history and
  file, readings, tuning notes, stress scoring, loops, guard and the processor load). View-model tests: 175 passed
  (new: the Benchmarking page's results and badges, both benchmarks with readings and tuning, cancelling, no Direct3D,
  details and deleting, filters, and stress tests passing, throttling, erroring, overheating, both parts and stopping
  early). Hardware tests: 83 passed (6 new, the GPU benchmark on WARP).
- **GitHub Actions.** Branch CI on `release-1.5.0` passed: 936 tests on Windows (Core 678, view models 175, Hardware
  83), none skipped, and the Linux tests.

### 1.4.9: the boost count matches the switches, a grey power plan note

- **Tests.** Core tests: 653 passed (the power plan check is now informational). View-model tests: 162 passed, with a
  new one turning switches on and off and checking the ring (2/9, 3/9, 4/9, 3/9, then 9/9 after *Boost now*, which
  now turns on Ultimate Performance too) and that the power plan pill is grey.
- **GitHub Actions.** Branch CI on `release-1.4.9` and `release-1.4.9-b` passed: 892 tests on Windows each time (Core
  653, view models 162, Hardware 77), none skipped, and the Linux tests.

### 1.4.8: a Gaming page in clean rows, core scheduling details in its boost, cards in a row ending on one line

- **Seen as rendered on Windows.** A new tool, `tools/Coreloom.PageShots`, builds the Gaming (at 1600 and 1000 DIP),
  Memory, Processor, Graphics, Smart Optimize and Storage pages over sample data with the app's own resources, theme and
  window text settings, and renders them to PNG on GitHub's Windows runner (*Page shots* workflow). The pictures were
  looked at before release: the boosts in three rows ending on one line (and the ninth spanning the row in two
  columns); the frame limiter and shader cache cards ending together with the pacing row and the cache list at the
  bottom; the core scheduling details card over the page; Memory, Processor, Storage, Smart Optimize and sensor cards
  ending on one line. The sample data isn't his PC: real text lengths, his window size and scaling, and his startup
  apps and modules will differ, so the rows can stretch by a different amount there.
- **Tests.** View-model tests: 161 passed (the core scheduling tests now also check the Details command, the boost's
  test and result note, and the Ultimate Performance advice as a tooltip instead of a line). `Coreloom.App` compiles
  and the XAML checks pass (20 files, 242 shared keys, 1,329 bindings).
- **GitHub Actions.** Branch CI on `release-1.4.8` and `release-1.4.8-b` passed: 891 tests on Windows each time (Core
  653, view models 161, Hardware 77), none skipped, and the Linux tests.

### 1.4.7: intelligent CPU core scheduling, a movable and sizable overlay, cards that fit their content, a compact AMD card

- **Core tests: 653 passed** (52 new: `OverlayPlacementTests`, `CoreLayoutTests` with Windows topology buffers built
  for a Ryzen 9 9950X3D, 9950X, 9800X3D, Core i9-14900K and Ryzen AI 9 HX 370, `CorePlacementTests`,
  `CoreSchedulingChecksTests`, `AffinityTrialTests`, `CoreProfileTests`, `MemoryModuleNamesTests`, and updated AMD
  tuning tests). **View-model tests: 161 passed** (16 new: overlay placement and sizing, and core scheduling against
  a simulated 9950X3D, AMD driver and game process: the checks, *Boost now* leaving Ultimate Performance off, load
  shares, a kept profile applied after AMD's driver had its moment, each case where a profile is left out, the A/B
  test switching cores and offering a profile only for a clear gain, a refused change, and turning off giving the
  cores back). `Coreloom.App` compiles and the XAML checks pass (20 files, 242 shared keys, 1,320 bindings).
- **GitHub Actions.** Branch CI passed on the first run and again on `release-1.4.7` and `release-1.4.7-b` with the
  docs: 891 tests on Windows each time (Core 653, view models 161, Hardware 77), none skipped, and the Linux tests.
- **Not run on the hardware it's for.** There's no Ryzen 9 9950X3D here and no game to play. Not verified: that
  Windows reports the two CCDs' L3 caches as 96 MB and 32 MB (as `coreinfo` shows on X3D processors), the service
  manager's view of `amd3dvcache`/`amd3dvcacheSvc` and the registry preferences on a real chipset driver install,
  `SetProcessAffinityMask` on real games (and anti-cheat refusing it), the load shares against Task Manager, and what
  the A/B test finds in real games. The registry and service names come from the open-source vcache-tray tool's
  source, not from AMD documentation.
- **Overlay dragging and resizing** (the window leaving click-through while moving, `DragMove`, the corner grip in
  per-monitor DPI, per-game places) haven't been tried on Windows.

| Change | What was done here | Not verified here |
|---|---|---|
| Intelligent CPU core scheduling | Unit tests of the topology parser, grouping, load shares, verdicts, checks, A/B rules and profiles; view-model tests with a simulated driver and game | A real 9950X3D and AMD chipset driver; affinity on real games; real gains |
| Movable, sizable overlay | Unit tests of placing, dropping, per-game places, screen scale and sizes; view-model tests | Dragging, the grip and DPI on Windows; how the sizes look in games |
| Cards fit their content | XAML reviewed page by page; `StackedColumns.CanFill` | How each page looks at your window sizes |
| Compact AMD card, leaner frame limiter | View-model tests of the shorter texts; XAML checks | The look on his PC |
| Memory slot names with the channel | Unit tests | His board's SMBIOS strings |

### 1.4.6: process-level memory logs, a log viewer, games added by hand, lighter monitoring, AMD details, adaptive frame pacing

- **Core tests: 601 passed** (99 new: `LogAndMemoryTrimTests`, `CustomGameTests`, the lighter-monitoring cases in
  `TelemetryEngineTests`, `CpuIdTests`, `AmdProcessorTests`, `AmdTuningTests`, `PacingSecondTests`,
  `PacingLimitsTests`, `AdaptivePacingSessionTests`). **View-model tests: 145 passed** (19 new: the log viewer, the
  memory card's process list, adding and editing games, gaming in front making monitoring lighter, the AMD card and
  adaptive pacing against a fake driver). The sensor-mapping tests (64, including the new AMD SMU and SVI2 names,
  taken from LibreHardwareMonitor 0.9.6's own source) also pass here, built against the release's
  LibreHardwareMonitor assembly. `Coreloom.App` and `Coreloom.Hardware` compile (0 errors, 0 warnings) and the XAML
  checks pass (20 files, 242 shared keys, 1,243 bindings).
- **Overhead was not measured on a game PC.** There is no Windows PC with a GPU here, let alone a Ryzen 4000 / GTX
  1650 one, so no "with and without Coreloom" frame rates were taken. What was done: the gaming-in-front path is
  unit-tested (slower polling without resizing history, below-normal thread priority, no page updates while a game
  covers the window), and *Settings › Diagnostics* now shows what each part of Coreloom costs (from each thread's
  processor time), so the comparison in TESTING-ON-YOUR-PC.md can be made on that PC, the overlay on its own included.
- **AMD readings depend on the processor.** Which SMU readings exist comes from LibreHardwareMonitor 0.9.6's tables
  (read from its source): one firmware version each of the Ryzen 2000 APU, Ryzen 3000, Ryzen 5000 and Ryzen
  7000/9000 desktop tables, so TDC/EDC/PPT depend on the processor and its BIOS; none of the SMU table on Ryzen 4000
  (Renoir) processors, which still get package power, clocks and temperatures. The
  CPUID decoding is tested with register values, not on AMD hardware.
- **Adaptive pacing and the driver.** Whether the NVIDIA driver applies a changed per-program limit to a game that is
  already running isn't known here; the engine checks the frames after each change and, if they don't show it,
  waits for the game's next start rather than changing again.
- **GitHub Actions.** The first branch runs failed on Windows only: the WPF markup compiler rejected a TextBlock in
  *Settings › Logs* whose Style was set twice (as an attribute and as a property element), which the XAML checks here
  didn't look for; `check-xaml.py` now does. After the fix, branch CI on `release-1.4.6` and `release-1.4.6-b` passed:
  823 tests on Windows (Core 601, view models 145, Hardware 77), none skipped, and the Linux tests.

| Change | What was done here | Not verified here |
|---|---|---|
| Memory clean-up per process | Unit tests (outcomes, reasons, totals, log lines); view-model test of the list and filter | `K32EmptyWorkingSet` and `K32GetProcessMemoryInfo` on his PC; protected processes failing as expected |
| Log viewer | Parsing and filtering unit-tested; view-model tests | Reading a log that is being written on Windows |
| Games added by hand | Unit tests (ids, paths, names, broad folders, matching the running program); view-model tests | The open-file dialogs, icons, launching and per-program limits on Windows |
| Lighter monitoring while gaming | Unit tests; Diagnostics parts compile | Frame rates with and without Coreloom on the Ryzen 4000 / GTX 1650 PC |
| AMD card | Unit tests (CPUID, models, stock PPT, PBO inference, controls); view-model tests | Readings on real Ryzen processors with PawnIO |
| Adaptive frame pacing | Unit tests of the engine (learning, set, lower, raise, hysteresis, verify, frame generation); view-model tests with a fake driver | Real games: ETW frame times, the driver taking the limit live or at the next start |

### 1.4.5: the frame-time graph on screen, no frame limiter mark

- **Why the graph didn't show (1.4.3–1.4.4).** A new Windows test (`OverlayVisibilityTests`) puts a WPF window set up
  like the overlay on screen (see-through, topmost, click-through, drawn in software, moved with `SetWindowPos`),
  places the graph's layered window over it, presents opaque red pixels from another thread and reads the screen. On
  the first run the graph's window was visible, in place and above the overlay, `UpdateLayeredWindow` returned success,
  yet the screen showed the overlay's blue where the red should be. Two variants were run side by side: giving the
  position and size only when placing (on the window's thread) showed the pixels after a move but not the first ones
  presented from the drawing thread; giving the position and size in every update (the ones the window already has)
  showed them every time. That is the fix. The existing test that the drawing thread never waits on the window's thread
  (the window's thread not pumping messages meanwhile) passes with it.
- **GitHub Actions on two branch runs before release: all 688 tests passed in both, none skipped, the on-screen
  check included (Core 502, view models 126, hardware 60).**
- **Core tests: 502 passed** (the empty-graph test now expects the clearer flat line, and a faint baseline under a
  trace). View-model tests: 126 passed. Here, `Coreloom.App` compiles (0 errors, 0 warnings) and the XAML checks pass
  (20 files, 242 shared keys, 1,121 bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Graph on screen | Pixels read back on the Windows runner over an overlay-like WPF window, before and after a move | Over a real game on his PC; at his scaling and refresh rate |
| Flat line when idle | Raster unit-tested | How it looks to him |
| No frame limiter mark | Removed from the overlay template; XAML checks | — |

### 1.4.4: automatic game pictures, no G-SYNC warning, quieter search box

- **Core tests: 502 passed** (23 new, `SteamStoreTests`: Steam's real search answer for "Assassin's Creed Shadows"
  (curly apostrophe) picks the game and not its DLC; names that must and mustn't match (editions, GOTY, ™/®, accents,
  "Tetris Ultimate" ≠ "Tetris", a soundtrack, another game of a series); error pages; the store item's hashed picture
  addresses and the order tried; the requests carry only the name or the app number). **View-model tests: 126 passed**
  (the old offer test replaced by two: every game without a picture is looked up after the scan without asking, and a
  slow look-up shows its indicator while a quick one doesn't).
- The answers' shapes were checked against Steam itself: the store search and app details were fetched for Assassin's
  Creed Shadows (app 3159330; its capsule pictures sit under a hashed folder, its header at the plain address), and the
  `IStoreBrowseService/GetItems` asset format (`asset_url_format` with `${FILENAME}`, `library_capsule_2x` with a hash
  folder) from a public bug report of another app that switched to it because the plain library addresses fail for
  newer games. The pictures themselves couldn't be downloaded from here (this environment's web access doesn't fetch
  images), so the first real download is on Jerry's PC.
- The G-SYNC warning came from NVAPI's per-display VRR "requested" flag, which read off on Jerry's PC with G-SYNC on;
  the warning is removed and the card only uses the flag that says whether the display can do variable refresh.
- **GitHub Actions on two branch runs before release: the Windows job compiled the app with the real WPF XAML compiler
  and passed all 687 tests in both (Core 502, view models 126, hardware 59, none skipped), and the Linux job passed.**
  Here, `Coreloom.App` compiles (0 errors, 0 warnings) and the XAML checks pass (20 files, 242 shared keys, 1,126
  bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Automatic pictures | Matching and parsing unit-tested against Steam's real answers; the flow tested with a fake service | Real downloads on his PC; which of his games Steam has (Ubisoft/EA/Battle.net/Riot names vs Steam's) |
| No G-SYNC warning | Code path removed; compiled | — |
| Search box hint on one line | Compiled; XAML checks | The look |

### 1.4.3: smooth overlay graph, overlay performance, G-SYNC, shader cache size, Auto HDR

- **Core tests: 479 passed** (27 new: the graph's timing (frames placed at the moment they were shown, the delay
  following ETW's batches and easing back, nothing drawn past the left edge), its scale, stutter classes and redraw
  rate; the raster (line, fill, stutter marks, dashed target, opacity, premultiplied blending, nothing drawn outside
  the bitmap); shader cache sizes, G-SYNC on/off states and the recommendation text, the DirectX settings names, and
  repairing a stored size that isn't offered). **View-model tests: 125 passed** (4 new, and the boost tests updated
  for 9 boosts of which 8 count: categories, recommendations, the G-SYNC recommendation from the frame limit and
  refresh rate, the shader cache size flow, a hint shown under a card).
- **New Windows tests** (`OverlaySurfaceTests`, Windows runner): the high-resolution timer averages close to its
  4 ms interval (an ordinary timer would average 15.6 ms), stops and wakes on request, and a real layered window takes
  pixels from a second thread without waiting on the window's thread, and again after being resized.
- **GitHub Actions:** the first push to main failed in the Windows tests while the branch run had passed. The build
  script now turns each test run into a summary and every failed test into an annotation (readable without the
  log), which showed the timer test: on one runner the "high-resolution" timer averaged 20 ms for 4 ms waits. The timer
  now notices late wakes and uses a 1 ms system timer while doing short waits; the test warms up first and skips
  itself only when the machine stays slow even then. 1.4.3 was published from that state (its release build passed
  every test). CI on main then hit one 200 ms pause of the runner in the same test, so the test now judges the middle
  wait length instead of the average and the worst; with that, two runs passed all 663 tests, the timer test and the
  layered-window test included (neither skipped). The Linux job now reports its tests the same way, which caught an
  older flaky test (`StorageBenchmarkViewModelTests.Run_FillsTheGaugesAndTable`, seen failing once before in 1.4.0):
  without a UI context, `Progress<T>` queued the last live report to the thread pool, where it could overwrite the
  finished results. `ContextProgress` handles it in order; the app's behaviour is unchanged. Here, `Coreloom.App` compiles (0 errors, 0 warnings) and the XAML checks pass (20 files, 242 shared
  keys, 1,129 bindings).
- The choppy graph was traced in WPF's own source (`MediaContext`): a window drawn in software isn't paced by the
  display, so WPF schedules its frames with a 10 ms `DispatcherTimer`, which fires on the 15.6 ms system tick: at most
  64 uneven frames a second. That is why the graph now draws itself, on a precise timer, into its own window.
- The NVIDIA setting IDs, values and units (G-SYNC's three global settings, the shader cache size in MB with 0x4000 as
  the default, `NV_GET_VRR_INFO_V1`) were checked against NVIDIA's public NVAPI headers; the HDR query structures
  against the Windows SDK. The graph's pixels were rendered here from the real raster code and looked at.

| Change | What was done here | Not verified here |
|---|---|---|
| Smooth, responsive graph | Model and raster unit-tested; timer and window tested on Windows CI; compiled | How smooth it looks over a running game; that it sits exactly over its place at his scaling |
| No overlay impact on games | Software-only drawing, low-priority threads, below-normal process priority while a game is in front, top re-asserted only when covered | **Not measured**: no game, GPU or frame-time capture here. Needs the before/after check in TESTING |
| No overlay outline | Rim removed from the template; compiled | The look over a game |
| G-SYNC boost | IDs from NVIDIA's headers; state logic unit-tested | That the NVIDIA Control Panel shows the change on his display; the VRR query on his monitor |
| Shader cache size | Sizes and states unit-tested | The control panel showing the chosen size |
| Auto HDR | Setting name unit-tested; HDR query compiled | Detection on his OLED with HDR on and off |
| Frame limiter rename, no Ctrl K badge | Text search over the app and docs; XAML checks | — |

### 1.4.2: design fixes

- **Core tests: 452 passed** (10 new: which shortcut files are Coreloom's, a shortcut starting this exe (case, quotes),
  the dark icon over the usual one, the exe's icon back in the light theme, nothing changed when a shortcut already
  matches, a custom icon left alone). **View-model tests: 121 passed** (6 new: a temperature's glow key following its
  level as it is read and as thresholds change, other metrics keeping their series color, the four temperature keys).
- **New Windows test** (`ShellLinkTests`): creates a real shortcut through the Windows Shell, switches its icon to the
  dark one and back as the app does, and reads it back each time. It runs on the Windows runner (skipped only off
  Windows).
- **GitHub Actions on the branch, before release: the Windows job compiled the app with the real WPF XAML compiler (no
  warnings reported) and passed all tests, including the shortcut test**, and the Linux job passed too. Here,
  `Coreloom.App` compiles (0 errors, 0 warnings) and the XAML checks pass (20 files, 238 shared keys, 1,119 bindings).
- The causes were found from Jerry's screenshots: collapsed nav items are 40 px wide but their icon row needed 42
  (14 + 18 + 10), so WPF clipped the icon about 2 px short of its right edge; the search list sat 18 screen pixels (12
  DIPs) left of the box, which is the popup's −12 offset, because WPF's Bottom placement lines up the panel itself
  (not its shadow margin) and, with right-handed menus, the right edges; and the page scrolled under the open
  dropdown because the list was too short to scroll, so the smooth-scroll handler passed the wheel to the page. The
  popup placement maths was checked against WPF's own `Popup.cs` (custom placement sizes are screen pixels; the
  returned point moves the popup window from the target's top-left).
- The new edge glow and the temperature gradients were drawn with the same maths in an HTML mock-up (cards at 38, 62,
  78 and 86 °C, hovered cards, the collapsed sidebar, the centered search list and the attached dropdown). The WPF
  windows themselves were not rendered here.

| Change | What was done here | Not verified here |
|---|---|---|
| Collapsed sidebar icons | Layout arithmetic; compiled | The look at his scaling |
| Edge glow in the card's color, outside the edge | Mock-up; compiled | Smoothness in WPF; neighbouring cards drawn over a glow |
| Temperature colors | Glow keys unit-tested; gradients in the mock-up | Colors on his panel as temperatures change |
| Dropdowns kept attached, search list centered | Placement checked against WPF's source; compiled | Behaviour with his mouse/touchpad and handedness setting |
| Dark icon on shortcuts | Policy unit-tested; shortcut round trip tested on Windows CI | His Start menu, desktop and pinned taskbar button redrawing (Explorer's icon cache) |

### 1.4.1: design overhaul, per-game frame pacer, overlay graph

- **Core tests: 442 passed** (13 new: picking a game's programs (running program, store program, Unreal shipping
  build, largest non-helper, launchers last); program names from paths and icon references; the limit pacing a program
  (its game's own, else the all-games one); repairing per-game limits; the overlay's frame-time graph offered once to
  existing setups; recent frame times from the tracker; the splash bar's per-stage progress, creep and ceiling, and its
  easing). **View-model tests: 115 passed** (5 new: search suggestions on the Devices and Gaming pages and their
  ranking, the typed text kept as typed; a game's own frame limit set, shown as a chip, changed and removed without
  touching other games; the all-games limit remembered for the overlay; the overlay's pacing mark and graph feed for
  the game in front).
- **GitHub Actions on the branch, before release: the Windows job compiled the app with the real WPF XAML compiler
  (no warnings reported) and passed all tests with the real xUnit and MVVM Toolkit**, and the Linux job passed too.
  Here, `Coreloom.App` compiles (0 errors, 0 warnings) and the XAML checks pass (20 files, 226 shared keys, 1,114
  bindings).
- The squircle path is a port of figma-squircle's math; the same function, ported to JavaScript, drew the HTML mock-ups
  of the Overview (glass sidebar, glow cards with the pointer light, tick gauges, toggles), the frame pacer card, quick
  search, gauges with orbs, the overlay with its graph and pacing mark, and the splash with both icons. The WPF windows
  themselves were not rendered here.
- The dark-mode icon was generated from the approved 1024 px icon by `build/dark-icon.py` and checked at 1024 and at
  16–128 px; the mark itself is unchanged.
- NVAPI per-program functions (`FindApplicationByName`, `CreateProfile`, `CreateApplication`, `DeleteProfileSetting`,
  `GetProfileInfo`, `DeleteProfile`) and the `NVDRS_PROFILE`/`NVDRS_APPLICATION` layouts were taken from NVIDIA's
  public headers; none of these calls has run here.

| Change | What was done here | Not verified here |
|---|---|---|
| Squircles, glow cards, edge light | Geometry ported and rendered in mock-ups; compiled | WPF rendering at his scaling, hover smoothness, CPU cost with many cards |
| Darker palette, glass sidebar, Mica | Reviewed; mock-up | How Mica looks through the sidebar on his wallpaper; text smoothing there |
| Tick gauges, liquid toggle, quick search, smooth scrolling | Compiled; mock-ups; suggestion logic unit-tested | Feel of the toggle and scrolling; the search panel's focus handling in WPF |
| Splash and dark icon | Progress logic unit-tested; mock-up | The layered splash animating smoothly; icons in the taskbar and tray |
| Per-game frame pacer | Program picking and settings unit-tested; NVAPI calls reviewed against the headers | Driver profiles created and applied to his games |
| Overlay redesign and graph | Tracker and view model unit-tested | The graph in games, the layered overlay redrawing at 30 Hz |

### 1.4.0: Gaming tab

- **Core tests: 429 passed** (36 new: KeyValues parsing with escapes, comments and conditions; Steam library folders in
  old and new formats, app manifests, tools and unfinished installs left out, library art in both cache layouts; Epic
  manifests with DLC, engines and unfinished installs left out, catalog covers; GOG play tasks; Xbox config and the
  package family name, checked against Microsoft's known publisher id `8wekyb3d8bbwe`; Ubisoft, Riot, Battle.net and
  EA games from installed-app entries; merging, sorting, search, initials, finding the running game; `powercfg`
  output in English and German; HAGS state with a pending restart; DirectX user settings; the automatic frame limit
  for 60–360 Hz; pacing grades; shader-cache locations and driver-change text; Gaming settings repair).
  **View-model tests: 110 passed** (11 new: the library in order with store, size and last played; sort, search and
  list/grid remembered; Play and Open folder; covers offered and downloaded only when asked; boosts, *Boost now* and
  the restart notice; a switch turned off; a refused change flips back with its reason; the frame pacer's automatic
  and chosen limits; no NVIDIA driver; the running game marked with its pacing; shader caches and a driver change;
  Gaming above Graphics and Updates last in Settings).
- **GitHub Actions on the branch, before release: the Windows job compiled the app with the real WPF XAML compiler
  and passed all tests with the real xUnit and MVVM Toolkit**, and the Linux job passed too. Here, `Coreloom.App`
  compiles (0 errors, 0 warnings) and the XAML checks pass (20 files, 215 shared keys, 1,072 bindings).
- NVAPI function ids, setting ids and the `NVDRS_SETTING` layout were taken from NVIDIA's public NVAPI headers; the
  D3DKMT query type and structures from the Windows headers (cross-checked with Wine's). None of these calls has run
  here.
- HTML mock-ups of the Gaming page (list and grid) were rendered with invented game titles and artwork; the WPF page
  itself was not rendered here.

| Change | What was done here | Not verified here |
|---|---|---|
| Game library | Parsers unit-tested with sample files | His real libraries (missing or doubled games), Xbox packages, launch as non-administrator |
| Boosts | State logic unit-tested; registry and `powercfg` calls reviewed | Each switch on his PC; HAGS after a restart; Ultimate Performance on his edition |
| Frame pacer | Limit math unit-tested; NVAPI calls reviewed against the headers | The driver limit applying to games; NVAPI on driver 58x |
| Shader cache | Locations and notice unit-tested | The unlimited setting in the NVIDIA Control Panel; the sizes |
| Covers | Download only on request; unit-tested | Steam's and Epic's servers answering; picture quality in the grid |

### 1.3.5: Smart Optimize card layout, sidebar order, search hint, Devices headings

- **Core tests: 393 passed** (1 new: in-order stacking keeps cards in their columns, and filling grows only the last
  card of the shorter column). **View-model tests: 99 passed** (Smart Optimize is now second to last, above
  Performance History). **`Coreloom.App` compiles** (0 errors, 0 warnings); **XAML checks passed** (19 files, 212
  shared keys, 914 bindings).
- HTML mock-ups at the owner's width rendered: the Smart Optimize cards with the startup list capped at 300 px as in the
  app (columns end level, no large empty areas), and the Devices headings with the focused search box. The WPF pages
  themselves were not rendered here.

### 1.3.4: aligned device groups, grouping fixes, search, Smart Optimize banner

- **Core tests: 392 passed** (5 new: `CardColumns.Fit` capped and uncapped, every width 600–3,000 px within range,
  `CardColumns.Stack` into the shortest column; wired grouping of an LED controller, a desk light, a monitor's USB
  link, a USB controller card without a driver, an audio interface, a garbled product string and a real gamepad).
  **View-model tests: 99 passed.** **`Coreloom.App` compiles** (0 errors, 0 warnings); **XAML checks passed** (19
  files, 211 shared keys, 913 bindings).
- HTML mock-ups at the owner's page width (≈1,540 DIP) were rendered of the Devices page (wired columns line up with
  the Bluetooth cards) and the Smart Optimize banner (idle, scanning, result), using the same hue-shift math as
  `ThemePalette.Shift`. The WPF pages themselves were not rendered here.

| Change | What was done here | Not verified here |
|---|---|---|
| Wired groups on the Bluetooth grid | Column and stacking math unit-tested | The look in WPF at his size and scaling |
| Grouping fixes | Unit-tested with device trees modelled on his list | His real device tree (names, classes) |
| Leaving text boxes | Compiles; logic reviewed (clicks in pop-ups and in the box ignored) | Behaviour in the app, Esc in Customize |
| Banner gradient and ring | Mock-up rendered | WPF rendering of the sweep (seams), blur glow, light theme |


- `AdaptiveGrid` gained `MaxColumnWidth`: with it set, the grid uses the fewest columns that keep each one between the
  minimum and maximum width (as many as fit at the minimum, otherwise capped and left-aligned), and keeps that column
  count when there are fewer items, so cards don't stretch. The column math was checked for content widths from 520 to
  2,400 px: Bluetooth cards land between 270 and 330 px wide (about 314 px on a 1,943 px page, six to a row, where they
  were 635 px, three to a row).
- The Bluetooth card's status pill moved from the header into the status row, replacing the line that repeated it.
- **`Coreloom.App` compiles** (0 errors, 0 warnings), **XAML checks passed** (19 files, 204 shared keys, 907
  bindings), core tests 387 and view-model tests 99 passed (no logic changed). An HTML mock-up of the new card at the
  owner's window width was rendered to check proportions; the WPF page itself was not rendered here.

### 1.3.2: Devices page

- **Core tests: 387 passed** (23 new: device types from the Bluetooth Class of Device, LE Appearance and names; labels,
  icons and groups; address formatting; battery colors; dual-mode devices merged and connected first; wired devices
  built from a device tree (internal, Bluetooth and network-only containers left out, names from USB product strings
  and disks, a mouse that also exposes a keyboard, monitors with driver problems, drives with eject, hubs left out)).
- **View-model tests: 99 passed** (6 new: listing and ordering, card texts, battery warning, connect/disconnect updating
  the same card, failed connect, search, the Bluetooth switch (also refused), eject, refreshing on Windows' events; nine
  pages with Devices below Storage).
- **`Coreloom.App` compiles** against the WPF reference assembly and stand-ins for the Windows SDK projection types it
  uses (0 errors, 0 warnings); the real projection is first used by GitHub Actions. **Struct sizes** measured on .NET 10:
  BLUETOOTH_DEVICE_INFO 560 (address at 8, last used at 48, name at 64), KSPROPERTY 24, DEVPROPKEY 20. **XAML checks
  passed** (19 files, 204 shared keys, 905 bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Bluetooth list and status | Merging and typing unit-tested; WinRT calls compiled against stand-ins | Real enumeration, events, names and types on Windows 11 |
| Connect / Disconnect | View model unit-tested; KS and IOCTL codes from the SDK headers | That headphones come back from a phone, other devices' behavior |
| Battery | Colors unit-tested | The device-tree property and the GATT read on real devices |
| Wired devices and Eject | Grouping unit-tested; configuration manager calls reviewed | Names and groups on a real PC, eject with and without files open |

### 1.3.1: gauge colors, memory and storage health, speed tests and Smart Optimize

- **Core tests: 364 passed** (44 new: the cool threshold level and the gauge color scale (pure bands, blends that
  never go backwards, stops from thresholds); memory health (use, commit charge, module speed) and storage health
  (space, wear, temperature, no SMART readings); the drive benchmark on a real temporary file (every test measured,
  progress only forward, the file and its folder gone afterwards, cancelling, too little space); speed ratings; the
  internet speed test against a fake server (latency, download, upload, phases, offline error, ramp-up and live
  windows, `Server-Timing`); the junk cleaner on real files (age limit, links never followed, read-only skipped,
  patterns, missing folders), the Windows junk categories; StartupApproved values and command parsing; Defender status
  JSON (single threat, other antivirus, errors)).
- **View-model tests: 93 passed** (10 new: the drive benchmark (drives, run, ratings, errors), the speed test (ratings,
  offline), Smart Scan and the clean-up run on real files, threats flagged and removed, the Recycle Bin, startup
  switches that Windows refuses, the page without Windows features; health split into four parts; eight pages).
- **`Coreloom.App` compiles** against the WPF reference assembly (0 errors, 0 warnings). **XAML checks passed** (18
  files, 182 shared keys, 826 bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Gauge color scale | Scale math unit-tested; gauge drawing reviewed | How the colors look and glide on screen, both themes |
| Drive benchmark | Engine run on Linux with buffered I/O | Unbuffered I/O on Windows (alignment), numbers against CrystalDiskMark, the folder on non-system drives |
| Internet speed test | Engine run against a fake server | Cloudflare's real endpoints, numbers against a browser test, Wi-Fi |
| Cleanup | Cleaner unit-tested on real files | Sizes on a real PC, browser caches while browsers run, the Recycle Bin calls |
| Protection | Status parsing unit-tested | The PowerShell script and MpCmdRun on Windows 11, another antivirus, EICAR |
| Free up RAM, startup apps, maintenance | View models unit-tested; P/Invoke signatures reviewed | EmptyWorkingSet and the standby purge, StartupApproved against Task Manager, DNS flush, defrag |

### 1.3.0: in-game overlay and health cards

- **Core tests: 320 passed** (25 new: overlay settings defaults, repairs and JSON round trip, hotkey names and
  modifier-only keys; frame rates for steady frames, stutters pulling the 1% low down, out-of-order frames and a
  process that stops drawing; health of the graphics card (cool, warm, hot, near the driver's slowdown temperature,
  brief spikes, thermal and hardware slowdowns, stopped fans, hot spot gap), processor (missing temperature, fan) and
  system (memory, full drive, worn drive); the worst report; the health card's place and size, and its insertion into
  older layouts).
- **View-model tests: 83 passed** (9 new: health shared by the pages and rated per part; checks updated in place,
  problems first; overlay lines grouped by part leaving out missing readings; frame rates of the program in front;
  appearance and warning colors from settings; the settings card's switch, items, position, layout and look; hotkey
  capture (Esc, modifier on its own, combination, none, End); hex colors; reset; the frame-rate note).
- **ETW struct layouts** compiled and measured on .NET 10: `EVENT_TRACE_PROPERTIES` 120 bytes, `EVENT_TRACE_LOGFILEW`
  448 (callback at 424), `TRACE_LOGFILE_HEADER` 280, `EVENT_HEADER` 80 (provider id at 24), matching the Windows SDK
  for x64; the app checks the same sizes before starting a session.
- **`Coreloom.App` compiles** against the WPF reference assembly (0 errors, 0 warnings). **XAML checks passed** (17
  files, 166 keys, 612 bindings).

| Change | What was done here | Not verified here |
|---|---|---|
| Frame rates from ETW | Tracker math unit-tested; struct sizes checked; provider and event ids from the DXGI and D3D9 manifests | A real session on Windows: that events arrive, the 100 ms flush, FPS against a game's own counter, Vulkan/OpenGL games, the stale-session cleanup |
| Overlay window | Code review | Click-through, no focus, topmost over borderless and fullscreen games, placement on each monitor and DPI, flicker, CPU/GPU cost |
| Hotkey (low-level keyboard hook) | Capture and arming logic unit-tested | The hook in games (raw input, anti-cheat), that keys still reach the game, modifier matching |
| Health cards | Rules and view models unit-tested | The real readings on your PC and how the cards look |

### 1.2.7: moving and resizing dashboard cards, the page scroll bar and the picture switch

- **Core tests: 295 passed** (25 new: column counts for widths, placement of the default dashboard at six and four
  columns, narrowing cards wider than the grid, keeping the order rather than back-filling gaps, tall cards with
  others beside them, where a dragged card lands and the hysteresis that keeps it from flickering, resize snapping,
  row height, card size limits and defaults, and sizes and the picture switch in the settings JSON).
- **View-model tests: 74 passed** (7 new: tiles for every visible card in order and size, moving a card saves the
  order without rebuilding the others, hidden cards keep their place, resizing within limits and storing nothing for
  the default, the right-click menu's one-step commands and when they're greyed out, Customize keeping sizes and
  *Reset layout* clearing them, and the picture switch).
- **`Coreloom.App` compiles** against the WPF reference assembly (0 errors, 0 warnings). **XAML checks passed** (16
  files, 157 keys, 488 bindings); the checker now knows theme brushes looked up from code and `VerticalOffset` in a
  scroll viewer template.

| Change | What was done here | Not verified here |
|---|---|---|
| One grid for cards and panels, moved and resized | Layout, drop target and snapping unit-tested in Core; saving and commands in the view model | The drag itself on Windows: mouse capture, the glide animation, the dashed outline, auto-scroll, Esc, and that clicks in cards (legend toggles, the storage list) still work |
| Row height from the cards' contents | Rule unit-tested | The real heights: that the default looks as before (cards about 200 px, panels about 300 px) |
| Wider page scroll bar clear of the resize border | Styles compile and pass the XAML checks | That the pointer no longer turns into the resize arrow, the hover widening and wheel narrowing, and maximized windows |
| *Show the PC picture* switch | View-model test | The header without the picture |

### 1.2.6: Customize as a card on the Overview

- **View-model tests: 67 passed** (2 new: the card opens and closes on the Overview and shares the lighting colors;
  hiding, reordering, the min/max/avg switch and *Reset layout* apply to the dashboard immediately and are saved).
  Core tests: 270 passed.
- **`Coreloom.App` compiles** against the WPF reference assembly (0 errors, 0 warnings); **XAML checks passed** (16
  files, 154 keys, 468 bindings).
- Not verified here: the card's look and its fade-in on Windows, focus and Esc handling, and the drop shadow's cost.

### 1.2.5: the rendered PC, glow colors and turning fans

- **Core tests: 270 passed** (one new: the glow setting's default, repair of unknown values and its JSON round trip).
- **View-model tests: 65 passed** (12 new: the glow loaded from and saved to settings, Reduce motion stopping the fans,
  fan speeds from board fan readings through the Overview, idling without readings, `PcFans` speed mapping, CPU/case
  classification with pumps dropped, unnamed fans following the average).
- **`Coreloom.App` compiles** against the WPF reference assembly (0 errors, 0 warnings). **XAML checks passed** (16
  files, 153 keys, 461 bindings); a mutation test caught a misspelt binding and a misspelt layer file (the checker now
  verifies files referenced from XAML even when they're embedded with a wildcard).
- The layers were recomposed in Python the way WPF blends them: Blue matches the render (text aside), Purple, Red,
  Green and a Rainbow cycle relight it plausibly, and turning the blade layers looked right at several angles and with
  the blurred copy. A 7-second clip of the turning fans and the rainbow was rendered from the shipped layers.

| Change | What was done here | Not verified here |
|---|---|---|
| Rendered PC with relightable glow | Layer split checked by recomposition; XAML generated from the same numbers | How WPF renders the opacity mask and scales the 552 × 660 layers down to 196 × 234 DIP (moiré on the mesh, sharpness at your scaling) |
| Turning fans | Speed mapping and fan classification unit-tested; animation code compiles | The real motion: smoothness at 60 fps, `SpeedRatio` changes without jumps, pausing when hidden, CPU/GPU cost |
| Fan sensors | Classification by LibreHardwareMonitor's names (CPU/AIO/Radiator; pumps dropped; empty headers ignored) | Which names your board reports, so which fans the picture follows (the tooltip shows it) |

## Not verified yet (needs Windows and the real hardware)

None of the following has been confirmed by the author. Don't treat any of it as working until the checklist in
[TESTING-ON-YOUR-PC.md](TESTING-ON-YOUR-PC.md) has been completed.

- **This version has not been compiled on Windows.** Its changes (fonts, `PageHost`, `DisplayInfo`, tray icon
  from PNG, startup task, linked icon resources) are checked only by the Roslyn and XAML checks above; GitHub
  Actions is the first real compile.
- **Visual details**: the startup splash and its handoff, the vendor badge/logo, layout, theming, Mica, chart rendering and smooth scrolling, animations, tray,
  notifications, single instance, startup registration and the elevated task.
- **Sensors on real hardware**, by any provider:
  - NVML calls, struct layouts and per-metric support on the RTX 5090;
  - PDH counters;
  - storage IOCTLs;
  - SMBIOS on the ASRock X870E;
  - LibreHardwareMonitor sensor names on the 9950X3D;
  - PawnIO detection.
- **Overhead is unmeasured.** The CPU and memory budgets in the docs are design targets, not measurements.
- **The installer script (including the new `shellexec` launch and uninstall task removal), `build.ps1` and the
  release workflow have never been run.**
- **The update flow has not been exercised end to end** against real GitHub releases. Its logic
  (version selection, checksums, resume, automatic download and install, the what's-new summary) is
  unit-tested; section 6 of TESTING-ON-YOUR-PC.md walks through it with two releases.
- **No comparison with established tools** (HWiNFO64, the NVIDIA app, Task Manager) has been made.

## Highest-risk areas

These are the places most likely to need fixes on the first Windows build, in rough order.

1. **XAML compile errors** the static check can't see: property value types, style `TargetType`
   mismatches, template details. These are usually quick to fix from the compiler's message.
2. **Window chrome.** This covers `WindowChrome` combined with DWM attributes:
   - the Mica backdrop (DWMWA 38) and dark mode (DWMWA 20);
   - `GlassFrameThickness` switching;
   - the maximized-window inset;
   - the `WM_NCHITTEST` hook that makes the custom maximize button show the Snap Layouts flyout.
3. **Custom chart controls** (`LiveLineChart`, `Sparkline`, `RadialGauge`, `DonutChart`). They are written
   against WPF's `DrawingVisual` APIs but have never rendered a frame.
4. **LibreHardwareMonitor mapping** on the 9950X3D. It expects "Core (Tctl/Tdie)" and "CCD1 (Tdie)" style
   names, with fallbacks. If the names differ, temperatures will show as unavailable rather than wrong.
   CoreloomDiag's `--lhm-report` shows the real names.
5. **P/Invoke marshalling.** NVML (function-pointer calls and structs), PDH, storage IOCTL structs, and
   `NtQuerySystemInformation` for processes.
6. **Tray context menu.** It is a WPF `ContextMenu` opened from WinForms' `NotifyIcon`, using the
   foreground-window workaround.
7. **Inno Setup script.** Preprocessor expressions, the `/UPDATE=1` relaunch with `--updated`/`--minimized`, and
   the new `[Code]` that restarts the old version after a failed update.

## Coreloom for Mac (1.6.0)

The Mac app was developed in the same Linux container (no Mac, no nuget.org: Avalonia's packages were restored from
a local copy fetched by a GitHub Actions job). Everything that needs macOS was checked on **GitHub's macOS runners**:
`macos-15` (Apple silicon, an Apple M1 virtual machine) and `macos-15-intel` (an Intel Core i7-8700B Mac mini, also
virtualized), both on macOS 15.7.

| What | How | Result |
|---|---|---|
| The macOS back-end (`Coreloom.Hardware.Mac`): CPU, memory, storage, network, GPU memory and load, Metal device, Metal benchmark and stress test, SMC on Intel, process sampling, command-line and decoding helpers | `dotnet test tests/Coreloom.Hardware.Mac.Tests` on both Macs (`mac-verify.yml`, and the CI and release workflows) | ✅ 143 passed on Apple silicon (1 Intel-only test skipped), 144 on Intel |
| The app bundle | `build/mac/bundle.sh`: self-contained single-file publish, Contents/MacOS holds only Mach-O code, Info.plist passes `plutil -lint`, `lipo` shows the right architecture | ✅ both |
| Code signature | `codesign --verify --deep --strict` on the built app, on the app inside the mounted disk image and on the app unpacked from the update zip with `ditto` (what the updater runs) | ✅ all three, both Macs. Gatekeeper (`spctl`) rejects the ad hoc signature, as expected: people confirm the first opening once |
| Disk image | Mounted read-only: Coreloom.app, a link to Applications, the window layout and background | ✅ |
| The app runs | Installed in /Applications and opened: telemetry starts (7 providers), every page opened through a second launch (`--page`, handed to the running copy) and photographed, no warnings or errors in the log, no crash report, quits cleanly on SIGTERM | ✅ both Macs (about 350 MB resident on Apple silicon, 240 MB on Intel, after visiting every page) |
| Layout of every page and dialog | `tools/Coreloom.MacShots` (headless Avalonia, sample Apple silicon readings) with zero binding errors; the screenshots from the runners above | ✅ |
| Shared code | Core 693 and view-model 178 tests (the Windows app's tests too) on Linux | ✅ |

**Not verified on real Mac hardware yet.** The runners are virtual machines: they have no temperature, power,
fan or battery sensors on Apple silicon (the Intel VM passes some SMC readings through), no Bluetooth, no
displays beyond a virtual one, and no games. So these parts are written to Apple's documented and observed
interfaces but haven't been seen working on a physical Mac:

1. IOReport readings on Apple silicon: the performance and efficiency clusters' clocks, CPU, GPU and Neural Engine
   power, and the whole Mac's power.
2. The HID temperature sensors and the SMC on Apple silicon (fans, temperatures), and the battery.
3. Bluetooth: the permission request, listing, connecting and disconnecting accessories, battery levels, the
   switch.
4. The Gaming page's switches: the power mode (with macOS's password dialog), Keep awake with a real game, the Metal
   HUD in a real Metal game; the game library with real Steam and Epic installs.
5. The in-game overlay over a full-screen game, and its global hotkey.
6. Updating on a physical Mac. On the runners it works end to end (below), but a real Mac adds things a fresh
   virtual machine doesn't have: Gatekeeper's quarantine on a copy that was downloaded with a browser, and an app
   that isn't in /Applications.
7. The translucent sidebar's vibrancy, *Open at login*, notifications and *Move to Applications*.

### In-app updates on a Mac, end to end (after 1.6.0)

`build/mac/update-test.sh`, run by `.github/workflows/mac-update-test.yml` on both Macs after a release is
published (push a branch named `macupdatetest-…`): an older Coreloom is installed in /Applications and opened; it
finds the latest release, downloads its `-macos-<arch>.zip`, checks it against `SHA256SUMS.txt` and its code
signature, and installs it when it's opened again; the test then checks the version in /Applications, the update
helper's log (`update.log`: "updated"), the new copy's signature and that it started with `--updated`. Since 1.6.1
it also does this with the previous release's own app downloaded from GitHub (so the updater as shipped is the one
tested), not only with an old version built from the current code.

| Run | Result |
|---|---|
| 0.9.0 (built from 1.6.0's code) → the published 1.6.0, run 40194296972 | ✅ Apple silicon: found and verified in 24 s, replaced in under a second after quitting, 1.6.0 running with "Coreloom was updated to 1.6.0". ✅ Intel: the same, in 27 s |
| The published 1.6.0 app (downloaded from its release) → the published 1.6.1, run 40197580106 | ✅ Apple silicon: found and verified in 23 s, 1.6.1 running after reopening with "Coreloom was updated to 1.6.1" and the Overview's card showing all its specs. ✅ Intel: the same |
| 0.9.0 (built from 1.6.1's code) → the published 1.6.1, same run | ✅ both Macs |

### 1.6.1: the Overview's top card fits its specs on a Mac

The update test's screenshot showed the Overview's top card cut off its last specs on the Apple silicon runner
(a 1024 × 768 screen, so the window is 942 points wide and the specs fit in one column). It was there in 1.6.0's
verification shots too and was missed. A temporary probe on a test branch (never merged) logged the header's
layout 15 s after the page opened: every element reported a valid layout, the card *wanted* 265 points but had
206, the grid holding the specs wanted 160 and had 0. So the specs, which come in after the page is first laid out
(Storage last, once the drives are known), were measured but the card was never placed again at its new size.
The headless MacShots tool couldn't reproduce it (new `--width`, `--from-width`, `--collapsed` and
`--late-specs` options), so the fix was checked on the runners:

| Try | Result on the Apple silicon runner |
|---|---|
| The header as a dock panel (name and Customize on top, the specs under them), rows that size themselves, the header's own elements measured again when the specs change | ❌ still 206 of 265: the parent never placed the card again |
| As above, plus everything the header sits in, up to the page, laid out again once the specs have changed | ✅ the card 249 points tall (265 with its margin), every element's size matching what it asked for; all specs visible at 942 points, and on Intel at 1,600 |

Both Macs passed the rest of the verification (packages, signatures, every page, clean quit). Windows is
unchanged.

## Coreloom on your phone: Connect (1.7.0)

### Verified

| What | How | Result |
|---|---|---|
| The cryptography agrees on both sides | Known-answer tests: the pairing and session keys, the proof and a request MAC computed by the phone app's own bundle (`vendor/crypto.js`, run in Node) are pinned in `ConnectTests.cs` and checked by the C# code | ✅ in the container, on Windows (CI) and on both Macs |
| Pairing, sessions and readings end to end, C# phone | `ConnectServerTests`: a phone written from the protocol pairs by code and by link over loopback, opens a session, reads live readings with history, gets a Home Screen setup link and pairs with it; a used link, a wrong code, a closed window, a bad key, a replayed counter, a forged MAC, an unknown device and a forgotten phone are refused; another Host name gets 421 | ✅ 43 Connect tests on Windows (CI runs 40461634859 and, for the release commit, 40489516887: Core 736, view models 186, Hardware 83 passed), Linux, and the Apple silicon and Intel Macs (runs 40460769693 and 40489520359) |
| Pairing, sessions and readings end to end, the real phone app | `connect.js` itself, run in Node against the demo server (`tools/Coreloom.ConnectDemo`): link and code pairing, wrong code, session hello, first reading with history, the next reading, forged and replayed requests, setup link, unpaired device, foreign Host | ✅ 16 of 16 |
| The phone app's pages | Playwright with Chromium at iPhone size (390 × 844, 3×) against the demo server, dark and light, PC and Mac profiles: pairing screen, wrong code, every tab, the Add to Home Screen sheet, link pairing from the URL, the Home Screen copy pairing itself, reload resuming | ✅ the only console errors are the deliberate wrong code's 403 and requests cut off by reloads |
| The QR code | `QrCodeTests` (finder and timing patterns, format bits, versions 1–40, path data) and, earlier, decoding with ZXing | ✅ |
| Settings › Connect on Windows | Page shots of the WPF page (run 40460766370) at 1,600 and 1,000 px: switch, the Public-network note, QR code, address, code, paired phones; the XAML checker passes | ✅ |
| Settings › Connect on a Mac | MacShots (dark, light, off) with 0 binding errors; and in the real app on both Macs (below) | ✅ |
| The real Mac app serves Connect | Mac verify runs 40460769693 and 40489520359 (the release commit): Connect turned on in the saved settings, Coreloom reopened: `/api/info`, the page (with its Content-Security-Policy), every script, the manifest, an icon and a font answer 200 on port 47101, also from the Mac's own network address (192.168.64.x); `Host: evil.example.com` gets 421; pairing is closed until Settings › Connect shows, then open (and photographed); Coreloom quits cleanly on SIGTERM and stops answering. The first run's picture said "Phones on en0": the network is now named as the Network page names it ("Ethernet" on the runners) | ✅ Apple silicon and Intel |
| Windows: an off-curve key | Windows' CNG reports it with `PlatformNotSupportedException`, which the first CI run caught; `SharedSecret` now refuses it on every platform | ✅ |

### Updating to 1.7.0 on a Mac

| Run | Result |
|---|---|
| The published 1.6.1 app (downloaded from its release) → the published 1.7.0, runs 40492628869 and the re-run on `macupdatetest-170-b` | ✅ Apple silicon and Intel, both times: found and verified in about 20 s, replaced after quitting, 1.7.0 running with "Coreloom was updated to 1.7.0" |
| 0.9.0 (built from 1.7.0's code) → the published 1.7.0, same runs | ✅ Intel, both times. ❌ Apple silicon, both times: GitHub answered the update check with its rate limit ("GitHub rate limit reached", the 60 requests an hour GitHub allows a shared runner address without signing in), so nothing was downloaded within the test's 10 minutes; after reopening, the first run did download and verify 1.7.0. The same Mac updated the 1.6.1 app minutes later. On a home connection the limit is per household, and Coreloom says "try again later" when it's hit |

### Not verified yet

- **A real phone on a real home network.** No iPhone or Android phone has opened Coreloom yet: Safari's and
  Chrome's behaviour on a device (the camera's QR link, *Add to Home Screen* and its separate storage on iOS,
  locking and unlocking, Wi-Fi changes) is untested. Chromium at phone size is the closest check so far.
- **Windows Defender Firewall on a real PC.** The rule is added and removed with `netsh` (Coreloom runs as
  administrator), but GitHub's Windows machine only ran the tests over loopback, which the firewall doesn't
  filter; nothing confirmed a phone gets through on a Private network, or that the Public-network note appears
  on a real Public network. The uninstaller's removal of the rule is untested.
- **The macOS firewall prompt.** GitHub's Macs have the firewall off. With it on, macOS should ask once whether
  Coreloom may accept incoming connections, and because Coreloom is signed ad hoc it may ask again after updates.
- Other firewalls and security suites, VPNs that capture the whole network, and routers that keep Wi-Fi clients
  apart (guest networks, "AP isolation") will block phones; Coreloom can't detect those.
- What the encryption protects against: someone listening on the network. The page itself comes from the
  computer over plain HTTP, so someone able to tamper with the network's traffic could serve a changed page;
  phones can only read, so the readings are what's at stake.

## 1.8.0: the phone's Overlay tab, messages that leave, the Mac sidebar

### Verified

| What | How | Result |
|---|---|---|
| The overlay channel | `ConnectServerTests.APhoneShowingItsOverlay_IsWatchedUntilItStopsAsking`: a live request with `"overlay":true` makes the server watched (told once), another without it ends that; `RemoteOverlayTests`: the readings on offer (more than the in-game overlay shows, none this computer lacks, none for frame rates on a computer that can't measure them), the in-game overlay's items and look, frame times sent once each on the computer's clock and afresh for another game | ✅ in the container and on GitHub's Windows machine (CI run 40582329983: Core 737, view models 199, Hardware 83, all passed) and Linux |
| The Overlay tab, the real phone app | Playwright with Chromium at iPhone size against the demo server, which pretends a game runs at about 141 FPS with stutters: the game, FPS and frame time, the graph moving with stutters marked, readings added and removed (kept on the phone), *Same as my computer*, the switch off, full screen upright and sideways, dark and light; `connect.js` in Node 16 of 16 | ✅ the only console errors are the deliberate wrong code's 403 and requests cut off by reloads |
| The update notice on the phone | The demo server told to offer 1.8.1: the bar says *Coreloom 1.8.1 is available*, × keeps it closed for that version | ✅ |
| Messages leave after five seconds | View-model tests with a stand-in timer: a refused switch (the note comes back, the "Restart to finish" status stays), *Boost now*'s result, a failed update check (back to "You have Coreloom …"), Bluetooth and radio errors, the low-battery banner (once per charge), maintenance and Defender outcomes (not while working), Connect's firewall note and why it couldn't start, the message that replaced the *Export failed* dialog; the timer itself runs the dismissal on the UI thread and never after being cancelled. The phone: the wrong-code message is gone after 5 s | ✅ in the container, on Windows and Linux (run 40582329983); the Mac tests passed on both Macs (187 + 1 skipped on Apple silicon, 188 on Intel) |
| Windows pages | Page shots (run 40582333493: Gaming, Benchmarking, Graphics, Processor, Memory, Storage, Smart Optimize, Settings › Connect) and the XAML checker; the WPF window with the new message over the page compiled in CI | ✅ |
| The Mac sidebar below the traffic lights | MacShots (0 binding errors) and the real app on GitHub's Macs (Mac verify run 40582339670): on the Intel Mac's 1920 × 1080 screen with the sidebar wide, and the Apple silicon Mac's 1024 × 768 screen with it narrow, the close, minimize and zoom buttons sit on the backdrop above the sidebar; every page, Connect on port 47101 and a clean quit passed on both | ✅ Apple silicon and Intel |

### Updating to 1.8.0 on a Mac

| Run | Result |
|---|---|
| The published 1.7.0 app (downloaded from its release) → the published 1.8.0, runs 40586214778 and 40589066122 (`macupdatetest-180`, `-180-b`) | ✅ Apple silicon both times: found and verified in about 20 s, replaced after quitting, 1.8.0 running with "Coreloom was updated to 1.8.0" and the sidebar below the window's buttons. Intel: ❌ the first time (GitHub answered the update check with its rate limit for the shared runner, so nothing was downloaded in 10 minutes), ✅ on the re-run |
| 0.9.0 (built from 1.8.0's code) → the published 1.8.0, same runs | ✅ Apple silicon both times. Intel: the first run couldn't build the 0.9.0 disk image ("hdiutil: create failed - Resource busy", a runner hiccup), ✅ on the re-run |

### Not verified yet

- **A real game's frame rate on a real phone.** The phone's overlay has only been fed by the demo server's pretend
  game. On a real PC it measures the program in front from Windows' graphics events, as the in-game overlay does,
  under its own name ("phone overlay"), so it works with the in-game overlay off; that hasn't run with a real game.
- **Keeping the screen on.** Full screen asks for a wake lock where the browser offers one (HTTPS pages only, so not
  Coreloom's) and otherwise plays a 3 KB silent video in a loop, which is how iPhones and Android phones are usually
  kept awake from a web page. Not tried on a real phone; the phone's own Auto-Lock wins if it doesn't take.
- Full screen on an iPhone: Safari only offers full screen for videos, so on an iPhone the button fills the page
  instead (open from the Home Screen icon for the most room).
- The five-second messages on real Windows and Mac windows: the timer is tested, and each page's view model, but
  nobody has watched them leave in the apps yet.

## 1.8.1: menu bar readings, the MacBook with your wallpaper, the window buttons in the glass, renaming, the update button

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release181Tests`: Bluetooth names kept, trimmed and capped; menu bar modules in order, none shown at first, repaired when edited; the Mac's compute scores ×10 with older results converted once) and view models (`Release181ViewModelTests`: rename, Enter/Esc/empty/reset, re-sorting and search by either name, the low-battery line with the given name; menu bar readings in Settings' order with bars and names as chosen, the fastest fan, only new readings published; the desktop picture choice; *What's new* chips and "Released … · N changes"; `UpdatesViewModelTests` for *New update available*) | ✅ in the container and on GitHub (CI run 40793590164: Windows Core 741, view models 205, Hardware 82 + 1 skipped timer test; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The window buttons inside the sidebar's glass | The real app on GitHub's Macs (Mac verify run 40793593475): the log line two seconds after launch gives the buttons' frames and what a click near the top reaches. Narrow sidebar (Apple silicon, 1024 × 768): glass at 10,10, close/minimize/zoom at 21/41/61, 22 from the top (centred across the glass, 30 below the window's top); wide (Intel, 1920 × 1080): 26/46/66, 22, with the collapse button's centre at (220, 31) on their line. The collapse button, the first page, the range picker and Freeze all reach Coreloom's view (AvnView), and so does the glass's top edge. Screenshots show the lights inside the glass, left-aligned, in light mode | ✅ Apple silicon and Intel |
| Menu bar readings | Mac verify run 40793593475 turns on Processor, Memory and Network in the saved settings and reopens Coreloom: the log says "Readings in the menu bar: cpu, memory, network", and the screenshot shows three items of their own beside Spotlight and the clock (CPU with its bar, MEM with its bar, NET with ↓/↑ on two lines), drawn black on the light menu bar as template images | ✅ Apple silicon and Intel |
| Settings › Menu bar, the Overview's MacBook, rename, *What's new*, Customize | MacShots (0 binding errors): the module list with live values and "Not on this Mac", the preview strip; the MacBook at 204 points centred in its column with a sample desktop picture (`--wallpaper`) and with Coreloom's picture (Blue and Rainbow), dark and light; the Customize toggle and the conic rainbow swatch; a Bluetooth card being renamed and one with a given name; Settings › Updates with 1.8.1's notes as the update | ✅ |
| Windows window | Page shots run 40794081756 now draw the whole WPF window (sidebar and page, 1440 × 960 at 2×): Overview dark and light, Gaming, Smart Optimize, and Settings › Updates with an update waiting: the red dot on Settings, the gradient *New update available · Coreloom 1.8.1* button with its glow, and the new *What's new* card | ✅ |
| Website | Playwright (Chromium) against the page served locally, as a Mac and a Windows visitor (user agent), dark and light, 1440 and 390 px wide: the right hero picture, download, wording and install steps for each; "See it on…" switches; no horizontal scrolling at 390 px; the phones in their mockups; no console errors | ✅ |

### Updating to 1.8.1 on a Mac

| Run | Result |
|---|---|
| The published 1.8.0 app (downloaded from its release) → the published 1.8.1, runs 40797004700 and 40803975371 (`macupdatetest-181`, `-181-b`) | ✅ Apple silicon and Intel both times: found and verified in about 25 s, replaced after quitting, 1.8.1 running with "Coreloom was updated to 1.8.1" |
| 0.9.0 (built from 1.8.1's code) → the published 1.8.1, same runs | Intel ✅ both times. Apple silicon: ❌ the first time (its update check failed twice, ten minutes apart, so nothing was downloaded; the same shared-runner trouble with GitHub's API as 1.8.0's first Intel run), ✅ on the re-run |

### Not verified yet

- **Liquid Glass.** Not used: Apple's `NSGlassEffectView` needs macOS 26, and GitHub's Macs run macOS 15, so it couldn't be tried. The sidebar stays Coreloom's own glass (with the desktop's vibrancy through it when translucent).
- **Your desktop picture on a real Mac.** The runners' default picture isn't photographed (GitHub's Macs show a black desktop), so the MacBook's screen has only shown a sample picture in MacShots. Dynamic and Aerial wallpapers, a picture in Downloads (*Show it* and macOS's question) and changing the picture while Coreloom runs haven't been tried.
- **The window buttons over time.** Placed again every 250 ms when AppKit moves them back; resizing, full screen and switching Spaces on a real Mac haven't been watched.
- **Menu bar readings on a dark menu bar, ⌘-drag ordering and the items' menu** (the menu's actions are wired to *Open Coreloom*, *Menu Bar Settings…* and *Quit*; not clicked on a runner).
- **Bluetooth renaming on real devices** (the names are Coreloom's; the system's Bluetooth settings keep theirs) and clicking out of search boxes in the real apps.
- **The Mac's GPU compute scores** on real Apple silicon: ten times what 1.8.0 showed; how they compare with the graphics scores on a real M-series GPU isn't known yet.

## 1.8.2: your background behind frosted glass, System health that fits, a softer shadow

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release182Tests`: background settings default to Coreloom's gradient and repair bad values, round trip through the settings file; the presets dark, unique and complete; the gradient dithered and lit where its lights are; a picture covering the frame from its middle; the blur keeping the average; each kind making the background and a smaller frost; System health fitting its content on rows of its own and taking a taller neighbour's height) and view models (`Release182ViewModelTests`: Mica/Translucent only where the system has it; choosing a color, gradient or picture switches and saves; custom colors take valid hex only; the sliders clamped and described; your own picture copied and the previous copy removed, none offered without a folder; only the health tile fits its content; the Storage card's read/write chart) | ✅ in the container (Core 750, view models 213, Mac tests 180 + 8 skipped) and on GitHub (CI run 40810174991: Windows Core 750, view models 213, Hardware 83; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| One background, frosted glass on both apps | MacShots (0 binding errors) of every page over Coreloom's gradient and over each of the six pictures, dark and light; page shots of the WPF window (runs 40808456208 and 40809589418) over the gradient, Midnight, Aurora and Dunes, and Settings › Appearance: the sidebar and every card show the blurred part of the background right behind them, with no separate color behind the sidebar | ✅ |
| The real app on GitHub's Macs | Mac verify runs 40808456542 and 40809591267: a new step saves the Aurora picture as the background and reopens Coreloom ("Background: Image aurora drawn at 943×634 (frost 158×106) in 85–146 ms" on Apple silicon, 1360×880 in about 400 ms on Intel, off the screen's work), then *Translucent* ("Background: See-through"); screenshots of both, every page, Connect, menu bar readings and a clean quit | ✅ Apple silicon and Intel |
| System health fits its content | MacShots and the runners' Overview: on its own row the card ends under its last line (no empty space); beside a taller card the tests above check it takes that height | ✅ |
| A softer shadow | MacShots before and after: the band beside the sidebar went from about 35 % darker than the background to under 15 %, and nothing is drawn inside the glass | ✅ |
| Storage fills its card | MacShots of the whole Overview: the read/write chart under the drives ends level with the Network card's chart | ✅ on the Mac; Windows compiled and drew the window (page shots), but the shots don't scroll down to that card |
| Website and README | The website's Mac and Windows pictures and the README's two pictures redrawn from these shots; Playwright against the page as a Mac and a Windows visitor, 1440 and 390 px: the new "New in 1.8.2" section switches the window between backgrounds, no horizontal scrolling | ✅ |

### Updating to 1.8.2 on a Mac

| Run | Result |
|---|---|
| The published 1.8.1 app (downloaded from its release) → the published 1.8.2, run 40812435039 (`macupdatetest-182`) | ✅ Apple silicon and Intel: found and verified in about 25 s, replaced after quitting, 1.8.2 running with "Coreloom was updated to 1.8.2" over the new glass |
| 0.9.0 (built from 1.8.2's code) → the published 1.8.2, same run | ✅ Apple silicon and Intel |

### Not verified yet

- **Your own picture on a real computer**: the file dialogs, a HEIC picture converted by macOS's `sips`, very large pictures. The tests choose a picture through a stand-in for the dialog.
- **Mica on Windows for the whole window** (page shots can't show Mica) and *Translucent* on a Mac with a real desktop picture behind it (GitHub's Macs show a black desktop).
- **Cost on a real high-resolution screen**: the background is drawn once per window size off the screen's work and each card copies its part; scrolling and resizing on a 4K or Retina display haven't been timed.
- The light theme's pale version of each background has only been seen in MacShots and on the runners' light menu bar setting.

## 1.8.3: banners lit from above, new dials, dark glass buttons, fills without edges, the overlays

### Verified

| What | How | Result |
|---|---|---|
| Tests | View models (`Release183ViewModelTests`: Smart Optimize's dial is full before the first scan, follows the scan's progress and takes the result's color, and its properties are raised when the stage, progress or color change) plus every earlier test | ✅ in the container (Core 750, view models 214) and on GitHub (CI run 40820701467: Windows Core 750, view models 214, Hardware 82 + 1 skipped timer test; Linux Core 750, view models 214, Mac tests 180 + 8 skipped; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| Banners, dials and glass buttons on the Mac | MacShots (0 binding errors) of Gaming, Smart Optimize and *Settings › Updates* with an update waiting, dark and light, over Coreloom's gradient and the pictures: the light comes from the banner's top edge and is gone before the text; the dial is centred in its tile (measured on Smart Optimize's full dial at 3×: 289 pixels from each wall on the Mac, 284 and 285 on Windows); the buttons are charcoal with white text; the *What's new* card and the sidebar's update button use the same glass | ✅ |
| The same on Windows | Page shots runs 40818078880 and 40819652807 (the WPF window at 1440 × 960, 2×): Gaming, Smart Optimize, Overview dark and light, *Settings › Updates* with an update waiting. They match the Mac's | ✅ |
| The real Mac app | Mac verify run 40820703638: every page, Connect, menu bar readings, the background picture and a clean quit on Apple silicon and Intel; the new banners and dials in the screenshots (the Intel shot of Gaming caught the page while it was still fading in, as 1.8.2's did once) | ✅ Apple silicon and Intel |
| Graph fills | MacShots and page shots of the Overview: each card's fill eases to nothing below the line and fades in and out at its ends, with no hard top or side edge against the card's glow | ✅ |
| Mac readings window keeps its shape | Probe runs 40818384906 and 40819647738 turned readings on and off while it was shown and photographed it each time from the script (not from inside the app, which made macOS ask for Screen Recording). Before the fix the window followed every change in size; after it, the window stayed 192 × 128 points while its readings went from 94 × 43 to 116 × 60 to 112 × 77, and all 20 pictures show crisp text at its normal size. Mac verify now has a permanent *Readings window* step: it turns the window on, opens Coreloom, photographs the top-left corner and checks the log for "Readings window shown" | ✅ Apple silicon and Intel, at the runners' 1× scale |
| No outline around the overlay on Windows | The cause, found in the code: whenever the theme, accent or background changed, `ThemeService.Apply` asked Windows for round corners (and Mica) on every Coreloom window, the overlay and splash included, and Windows 11 draws a 1-pixel grey border with round corners. The overlay and splash are now left out, and both overlays (the WPF window and the layered window) tell Windows: no non-client drawing, no round corners, border color "none". Page shots photograph the overlay on the screen both ways | ⚠️ The code path is fixed, but GitHub's Windows Server machines draw no border either way (`overlay-on-screen.txt`: the same pixels with and without round corners asked for), so the outline itself couldn't be seen there |
| Website and README | The website's Mac and Windows pictures and the README's two pictures redrawn from these shots; Playwright as a Mac, a Windows and a phone visitor: the right pictures, the background swatches switch, no horizontal scrolling at 390 px, no console errors | ✅ |

### Updating to 1.8.3 on a Mac

| Run | Result |
|---|---|
| The published 1.8.2 app (downloaded from its release) → the published 1.8.3, run 40823399051 (`macupdatetest-183`) | Intel ✅ (found and verified in about 25 s, replaced after quitting, 1.8.3 running with "Coreloom was updated to 1.8.3"). Apple silicon: ❌ the first time (its update check got GitHub's "rate limit reached" twice, ten minutes apart, on the shared runner, so nothing was downloaded; the same runner trouble as 1.8.1's first run), ✅ on the re-run |
| 0.9.0 (built from 1.8.3's code) → the published 1.8.3, same run | ✅ Apple silicon and Intel both times |

### Not verified yet

- **The overlay's outline on a real Windows 11 PC.** See above: the fix removes what asked Windows for the border, but only a Windows 11 desktop can show that it's gone.
- **The Mac readings window on a Retina screen and while a game is full screen.** GitHub's Macs run at 1×; at 2× the picture macOS keeps while the window grows should still be pinned to the top-left corner.
- **The banners' light and the grain at other scales** (125 %, 150 %, 175 % on Windows) and on a real 4K or Retina display; the shots are at 2×.

## 1.8.4: twelve Gaming boosts without the frame limiter, a VRR tile, plain speed tests, one glass button

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release184Tests`: keeping shader caches from the cleanup handler's `Autorun` in both registry views; G-SYNC's recommendation without the frame limiter; DirectStorage ready, partly ready (SATA, hard drive, BypassIO blocked with the driver and Windows' reason) and not available, Windows 10 without BypassIO; finding `dstorage.dll` three folders deep in temporary game folders, the drives to check; VRAM sessions' peaks and time nearly full, records merged per card; *Fits*/*Tight*/*Too full* with their advice; records kept newest first, 40 at most, through the settings file), view models (`Release184ViewModelTests`: the twelve boosts in order with no frame limiter left; the NVIDIA shader cache's size under its boost; *Keep shader caches* switching; DirectStorage as a check counted when ready, left alone by *Boost now*, its Details; VRAM management watching only a library game, ending after 30 s away, keeping the record and recommendation, its note on the recommendation line; the VRR tile from G-SYNC (On, Off, *display can't*, a dash on AMD); adaptive pacing's limits removed once and the user's own kept) and Windows hardware tests (`GameStorageTests`: the BypassIO answer's layout, the system drive's kind and BypassIO, a Direct3D 12 shader model on the runner, the GPU Process Memory counters opened and read) | ✅ in the container (Core 758, view models 210) and on GitHub (CI runs 40996180548 and 40998580096: Windows Core 758, view models 210, Hardware 88, none skipped; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The Gaming page on Windows | Page shots runs 40996182595 and 40997417627: twelve boosts in four rows of three, the NVIDIA shader cache's size picker, *Keep shader caches* with 63.4 GB in 7 caches, DirectStorage *Ready* with its Details (graphics card, Windows 11, drive D: NVMe, BypassIO, one game), VRAM management with Cyberpunk 2077's result and its Details, the banner's tiles Games / Display / **VRR On** / Driver, and the window scrolled to the boosts (the website's picture) | ✅ |
| Buttons and speed tests | Page shots (Windows, dark and light) and MacShots of every page (0 binding errors): every text button is the charcoal glass button with white text, icon buttons unchanged; the drive and internet speed tests are plain glass with no colored glow or orb | ✅ |
| The real Mac app | Mac verify runs 40996185113 and 40998582252 (the release's code): every page, Connect, menu bar readings, backgrounds, the readings window and a clean quit on Apple silicon and Intel | ✅ Apple silicon and Intel |
| Website and README | Every app picture on the website and in the README redrawn from this version, a new link preview (`og.png`); Playwright as a Mac, a Windows and a phone-sized visitor: *New in 1.8.4* shows the Mac or Windows picture, title and three points for each, the hero badge says what's new, the background swatches still switch, no horizontal scrolling, no failed requests or console errors | ✅ |

### Updating to 1.8.4 on a Mac

| Run | Result |
|---|---|
| The published 1.8.3 app (downloaded from its release) → the published 1.8.4, run 41000675771 (`macupdatetest-184`) | ✅ Apple silicon and Intel both times: found and verified in about 25 s, replaced after quitting, 1.8.4 running with "Coreloom was updated to 1.8.4" |
| 0.9.0 (built from 1.8.4's code) → the published 1.8.4, same run | Intel ✅. Apple silicon: ❌ the first time (GitHub's "rate limit reached" on the shared runner; after ten minutes it found and verified 1.8.4, too late for the test), ✅ on the re-run |

### Not verified yet

- **DirectStorage on a real gaming PC.** The runner has no graphics card (Direct3D 12 answered on Windows' software adapter) and a virtual disk, so a real card's shader model, an NVMe drive's bus type, BypassIO on it (and what a filter driver like an antivirus does to it) and finding real games' `dstorage.dll` haven't been seen. `fsutil bypassio state D:\` should agree with the Details.
- **VRAM management in a real game.** The counters opened and read on the runner, for Coreloom's own process; a game's dedicated and shared memory while it plays, against Task Manager, hasn't been watched, and the thresholds are a first judgement to tune with real games.
- **Keep shader caches** writes a documented Disk Cleanup value; whether Windows' maintenance then leaves the cache alone over weeks, and what Storage Sense does, can't be seen on a runner.
- **Adaptive pacing's leftover limits** being removed from a real NVIDIA driver on the first visit (only the fake driver in the tests).

## 1.8.5: CPU cache optimization, a switch on every boost and no yellow, the banner light on the speed tests, accent main buttons

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release185Tests`: L3 caches counted on a Ryzen X3D, two equal CCDs, one CCD and a parsed 9950X3D; cache optimization offered only with two or more L3s, not on a hybrid Intel sharing one; the game's cores from its profile, else left to AMD while its driver parks, else the 3D V-Cache, else the busiest CCD once there are readings; the background mask; which apps move: listed ones on every core, not the game, not one whose cores were chosen, an inherited moved mask picked up, ended processes skipped; the setting through JSON), view models (`Release185ViewModelTests`: on a 9950X3D without AMD's driver, Chrome and Discord moved to the frequency cores, never the game, Notepad or a Chrome with chosen cores, a new tab's inherited cores picked up, looked again only every 5 s, the Details' rows, every core back 30 s after the game leaves; turning it off and closing give the cores back; left to AMD while its driver parks with the Balanced plan; two equal CCDs: waits for readings, then keeps the busiest one; one L3: *Not available* with the reason, neutral; no boost yellow, even with a restart to come; every boost a switch) and the 1.8.4 and core scheduling tests with the new counts | ✅ in the container (Core 759, view models 215) and on GitHub (CI run 41005293000: Windows Core 759, view models 215, Hardware 85, none skipped; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The Gaming page on Windows | Page shots runs 41005294848, 41006111898 and 41006870508: twelve boosts, each with its switch; CPU cache optimization *On · waiting for a game from your library* and its Details while Cyberpunk 2077 plays (the cache cores with 96 MB of L3 for the game, four background apps moved); the NVIDIA shader cache's size beside its switch with the switch level with the others; the pills running under the switch on the narrower window; no yellow anywhere on the boosts | ✅ |
| Speed tests, Memory and buttons | Page shots (Storage, Network, Memory, Devices) and MacShots of every page (0 binding errors): the drive and internet speed tests and the Memory page's top card have the banner light; *Start test* is the glass banner button; *Connect*, *Pair a new device*, *Play* and the other primary buttons are filled with the accent, *Disconnect* and *Refresh* glass | ✅ |
| The real Mac app | Mac verify run 41005296829 (the release's code): every page, Connect, menu bar readings, backgrounds, the readings window and a clean quit on Apple silicon and Intel | ✅ Apple silicon and Intel |
| Website and README | Every app picture on the website and in the README redrawn from this version; Playwright as a Mac, a Windows and a phone-sized visitor: *New in 1.8.5* shows the Mac or Windows picture, title and three points for each, the hero badge says what's new, the background swatches still switch, no horizontal scrolling, no failed requests or console errors | ✅ |

### Updating to 1.8.5 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.8.5's code) and the published 1.8.4 → the published 1.8.5, run 41145690294 (`macupdatetest-185`) | Intel ✅ both: found and verified in about 30 s, replaced after quitting, 1.8.5 running. Apple silicon ❌ both, twice: every check on the shared runner got GitHub's "rate limit reached", so nothing was downloaded within the test's 10 minutes. On the second opening 1.8.4 did find, download and verify 1.8.5 (00:32:16 in its log), just after the test had stopped waiting. The same happened to 1.8.4's test and passed on a re-run; it's GitHub limiting the runner's shared address, not the app |

### Not verified yet

- **CPU cache optimization on a real multi-CCD Ryzen.** The runner has one virtual processor group with no separate L3 caches, so moving real Chrome, Discord or Steam processes, Windows accepting the masks, apps getting every core back, and whether games actually run better have only been checked with the fake service in the tests. Task Manager's *Set affinity* should agree with what the boost says. Apps that run elevated or under another account can refuse the change; they're left as they are.
- **AMD's driver and the parking rule** on a real 9800X3D/9950X3D: that leaving things to AMD with the Balanced plan, and moving apps with Ultimate Performance, are the better choices, is reasoned from how AMD's driver works, not measured.
- The 1.8.4 items still open (VRAM management in a real game, *Keep shader caches* over weeks, adaptive pacing's leftover limits on a real driver).

## 1.8.6: Drivers and Applications pages on Windows, X buttons inside their cards, smooth Mac gradients, a roomier website

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release186Tests`: drivers sorted into fourteen kinds from Windows' device classes; Microsoft's own drivers and noise like audio endpoints and volumes kept apart; identical devices grouped; NVIDIA's version read from Windows' (32.0.15.8157 → 581.57); versions compared part by part; a Windows Update driver offer matched to the device by hardware id, else by model; NVIDIA's product list and driver lookup parsed from saved replies, newer-only, https only; the installer's exit codes; the DirectX runtime's six files; Uninstall keys read the way Settings › Apps reads them, system components, updates and parts left out, MSI product codes uninstalled with `msiexec /x`; icon paths, install dates and command lines split; duplicates in the 64- and 32-bit lists kept once; startup entries matched to their app; the finer frost and its dither keeping flat colours exact), view models (`Release186ViewModelTests`: the Drivers page loads and checks once, hides Windows' own drivers until asked, lists NVIDIA first, *Select all*, installs the graphics driver last and says which failed and that Windows needs a restart; the Applications page's filters, order, search, sizes measured after loading, the startup switch, uninstall only after *Uninstall* is confirmed, and the 13 pages in order) | ✅ in the container (Core 767, view models 221) and on GitHub (CI run 41151328811: Windows Core 767, view models 221, Hardware 84 + 1 skipped timer test; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The Drivers and Applications pages on Windows | Page shots run 41149824092 with sample data: drivers in their kinds with NVIDIA's version, four updates (NVIDIA, two from Windows Update, DirectX) selected, *Update 4 drivers*, *Open the NVIDIA app*; 14 apps with sizes, filters, the startup filter and an uninstall waiting to be confirmed; the narrow window | ✅ |
| The real Windows lists on GitHub's Windows Server runner | The page-shots run read the runner's own drivers and apps with the release's code (`drivers-check.txt`, `apps-check.txt`): 58 devices with a driver, 52 listed in 47 lines (identical ones grouped), all with a date and 56 with hardware ids; Windows Update's session object created; 62 apps (3 from the Store), 54 with a size from their installer and 2 measured, every one with an uninstaller | ✅ (a virtual machine: only Microsoft's and Mellanox's drivers, no GPU driver, no updates offered) |
| X buttons | A new check in page shots walks every icon button on every page and reports any cut off by a scroll area, a card or a clip. On a probe branch with the old Devices margin put back it reported *the × button "Close" is cut by a ScrollContentPresenter: 6 × 0 px outside*; with the fix, 59 buttons on 29 pages and states, 0 cut off | ✅ |
| Mac gradients | MacShots of every page with the gradient, the photo backgrounds and your wallpaper; Mac verify run 41149827072 on Apple silicon and Intel: the frost now drawn at a quarter of the window at most (236 × 159 for 943 × 634, 115 ms) with dithering, a 3 % grain over the window, the dial's glow in 20 steps. Measured on the 2880 × 1920 pictures against 1.8.5's: stretches of one flat colour 12 px or longer (the steps you see as blocks) went from 9,400–16,400 per picture to under 250, and the longest from 460–1,319 px to 20 px | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at 1440, 1100, 820 and 390 px: a new check that no heading, word or picture is cut by its box or the window reports nothing (the gradient headings had their descenders and accents cut); every section has room above and below; *New in 1.8.6* shows each system's picture and points; Windows visitors see the Applications showcase; no horizontal scrolling, failed requests or console errors. Every picture redrawn from this version | ✅ |

### Updating to 1.8.6 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.8.6's code) and the published 1.8.5 → the published 1.8.6, run 41153274047 (`macupdatetest-186`) | ✅ Apple silicon and Intel, all four the first time: found and verified in 23–30 s, replaced after quitting, 1.8.6 started with `--updated` |

### GitHub's Intel Mac in CI

The CI job's last step on the Intel Mac (*Package and open the app*) failed on 2 of the 5 branch runs of 1.8.6's code,
after all 188 tests passed; it hadn't failed in the 25 runs before. The same commit passed on main, in the release
build and in five runs of the same check through *Mac verify* (run 41153443283 ran it four times in a row on Intel),
and the update test above passed on Intel, so the published app isn't affected. The failure's reason is only in the
run's log, which needs a GitHub sign-in, so the check now also writes each failure as an annotation on the run's page,
and a PyPI hiccup installing dmgbuild no longer fails the step (a plain disk image is made instead).

### Not verified yet

- **Installing real driver updates.** The runner is a virtual machine with no NVIDIA card, and Windows Update had nothing to offer it, so downloading and installing from Windows Update, NVIDIA's silent install (`-s -noreboot`) and the DirectX runtime's quiet install have only run against fakes. NVIDIA's lookup was checked against its saved replies, not live from the app. The screen goes black for a few seconds while a graphics driver installs; that's expected.
- **Uninstalling real apps.** Each app's own uninstaller runs, and some ask questions or open a browser page when they finish; Coreloom waits for it and checks the app is gone from the list. That, and removing Store apps, hasn't been tried on a real PC.
- **Mac gradients on a real Retina display.** The runners' virtual displays are not Retina; the dithering is meant to be invisible at 2×, but that's only been looked at in pictures.

## 1.9.0: the new look (Outfit, pills, dark glass, thin rings, motion), the splash, the phone app

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release190Tests`: the deeper blue is the default and the old one stays on offer as *Sky*; settings from before 1.9.0 move to the new blue only when they kept the old default, and the schema version moves to 2; the frost behind the glass is deeper; `ConnectTests` now expects the phone's Outfit font), view models (`Release190ViewModelTests`: Drivers shows its updates as a count in the sidebar once checked, Settings keeps its red dot, the 13 pages in their 1.8.6 order) and every earlier test with the restyled pages | ✅ in the container (Core 770, view models 222) and on GitHub (CI run 41901155081 on the release branch: Windows Core 770, view models 222, Hardware 85, none skipped; Linux Core 770, view models 222, Mac 180 + 8 skipped; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The look on Windows | Page shots runs 41897011550 and 41899649134 (`shots-190`): every page and the whole window in Outfit, the current page a blue pill in the sidebar (Drivers with its count, white on the pill), pill buttons and pickers, green switches, thin ring gauges, the light numbers, dark glass cards still glowing in their colour; the new splash (`windows-splash.png`); the clip check: 59 icon buttons on 29 pages and states, 0 cut off | ✅ |
| The look on the Mac | MacShots of every page and dialog with 0 binding errors (the current page now shown as selected in headless pictures, as in the app); Mac verify runs 41897015834, 41899653220 and 41901157714 (`macverify-190`) on Apple silicon and Intel (the Intel job of the first once failed only in publishing its results, and passed when run again): every page in the light theme the runner uses, Connect serving the phone app with its Outfit font, the menu bar readings, the backgrounds, the readings window, a clean quit | ✅ |
| The phone app | Playwright at iPhone size against the demo server, dark and light: pairing, every tab, the Add to Home Screen sheet, link pairing, reload resuming (the only console errors the deliberate wrong code's 403 and requests cut off by reloads); `connect.js` in Node against the demo: 16 of 16; the new type, light numbers, thin arcs and pill buttons in the pictures | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at 1440, 1100, 820 and 390 px: *New in 1.9.0* shows the system's picture and three points, the badge says what's new, nothing cut off, every section with room, the background swatches switch, no horizontal scrolling, failed requests or console errors; the phone mockups checked pixel by pixel for the orange that used to show around the screen: none. Every picture on the site and in the README redrawn from this version, and the link preview and the Mac disk image's background set in Outfit | ✅ |

### Updating to 1.9.0 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.9.0's code) and the published 1.8.6 → the published 1.9.0, run 41907635602 (`macupdatetest-190`) | ✅ Apple silicon and Intel, all four the first time: found and verified in 23–31 s, replaced after quitting, 1.9.0 started with `--updated` |

### The release

Main's CI for the release commit (run 41905442232) failed once in the Windows job on `DevicesViewModelTests.ChangesFromWindows_RefreshTheList`, a test that waits up to five seconds for a Bluetooth list to refresh and hadn't changed since 1.8.0; the same commit had passed on the release branch minutes before (run 41903349047), and the job passed when run again (Core 770, view models 222, Hardware 85). The Release workflow (run 41905442153) built and published 1.9.0 from the same commit.

### Not verified yet

- **The look on real screens.** Everything above is from runners and headless pictures at 2×: how Outfit renders at 100–175 % on Windows (ClearType with Display mode for small text, Ideal for large) and on a non-Retina Mac, the motion's smoothness on a real GPU (the leaving page's blur, the staggered entrance, the chart draw-in), and whether the light numbers read well on a bright screen.
- **The splash on real hardware.** Its lights and the drift on 4K and at 150 %, the handoff to the main window.
- **The accent move.** Settings saved by 1.8.x with the old default accent moving to the new blue on the first start (unit-tested, not watched on a real PC).
- The 1.8.6 items still open (real driver installs, real uninstalls).

## 1.9.1: the 1.8.6 type, corners, sidebar highlight and gradient dials back; the core scheduling details in colour

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`CoreSchedulingTests`: a plan that stops core parking is Good since CPU cache optimization handles it, Power saver a note; `ConnectTests` back to the phone's Inter font), view models (`Release191ViewModelTests`: the core scheduling checks are green, blue, yellow or red by what they mean, nothing grey; `CoreSchedulingViewModelTests`: the power plan green with Ultimate Performance) and every earlier test with the 1.8.6 pages back | ✅ in the container (Core 770, view models 223) and on GitHub (CI run 41915751637 on the release branch: Windows Core 770, view models 223, Hardware 84 + 1 skipped timer test; Linux; macOS 188 on Intel, 187 + 1 skipped on Apple silicon) |
| The look on Windows | Page shots run 41914291619 (`shots-191`): every page and the whole window in Inter and JetBrains Mono, the 1.8.6 corners on buttons, badges, tags, the range picker and the search box, the sidebar's bar with its accent line, the tick-ring gauges with their gradient; the core scheduling details with the power plan line in green; the splash with its wordmark in Inter; the clip check 0 cut off | ✅ |
| The look on the Mac | MacShots of every page and dialog with 0 binding errors; Mac verify run 41914294664 (`macverify-191`) on Apple silicon and Intel, Connect serving the phone app with its Inter font again | ✅ |
| The phone app | Playwright at iPhone size against the demo (its 1.8.6 type and tick rings, the desktop's deeper blue); `connect.js` in Node: 16 of 16; the mockups checked pixel by pixel for the orange edge: none | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at four widths: *New in 1.9.1* and the badge, nothing cut off, every section with room, the swatches, no overflow or errors; every picture on the site and in the README redrawn, the link preview and the disk image's background in Inter again | ✅ |

### Updating to 1.9.1 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.9.1's code) and the published 1.9.0 → the published 1.9.1, run 41920183025 (`macupdatetest-191`) | ✅ Apple silicon and Intel, all four the first time: found and verified in 24–31 s, replaced after quitting, 1.9.1 started with `--updated` |

### The release, and the Intel Mac's readings-window check

The release commit's run on the release branch (41917155788) failed on the Intel Mac in *Package and open the app*: the
annotation added in 1.8.6 said *the readings window wasn't shown*. The same commit passed on main (CI 41917158584) and in
the Release build (41917158717), so the published apps aren't affected. The check gave the app a fixed 10 s after
opening; it now waits for the log line for up to 40 s (and the background check waits for its line too), and a failure
says what the log had about the overlay. Mac verify run 41920285149 with the change passed on both Macs (readings window
shown, Aurora drawn in 159 ms on Apple silicon and 429 ms on Intel). The same fixed wait is the likeliest cause of the
Intel failures seen in 1.8.6, whose reason couldn't be read then.

### Not verified yet

- The 1.9.0 items still open: the look and the motion on real screens, the splash on 4K, the accent move on real saved settings. The core scheduling details' colours were checked with the fake service, not on a real Ryzen X3D.

## 1.9.2: the sidebar's look; tick dials for memory and drives; 1.9.0's button colours; accent switches, the earlier green and splash

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release192Tests`: the sidebar's defaults are the sidebar before 1.9.2, a 1.9.1 file gets them, odd values are clamped, the surface is saved by name, shadow and blur scale from the middle, liquid glass is clearer, the renderer draws the sidebar's own frost only when its blur differs) and view models (`Release192ViewModelTests`: the four surfaces and their labels, every change saved under Appearance and clamped, *Reset shadow and blur*, no blur for solid and translucent, the memory and drive dials' fractions and stops) and every earlier test | ✅ in the container (Core 775, view models 229) |
| The look on Windows | Page shots runs 41942088015 and 41943240882 (`shots-192`): the four sidebar surfaces over the Bloom picture at full strength (frosted, liquid glass with its bright rim and highlight, solid, translucent showing the picture sharp), the shadow and blur at 100 %, liquid glass in the light theme, Settings › Appearance › Sidebar with its two sliders lined up with the Background ones; the memory and drive rings as tick dials; *Install update* and *New update available* in the accent, *Skip this version* only a rim, *Full release notes* the light glass; the version number in *What's new* a light blue; switches in the accent; the ribbons splash; the clip check 0 cut off | ✅ |
| The look on the Mac | MacShots of every page and dialog with 0 binding errors, the four surfaces over Aurora, Dunes and Bloom in both themes (pixels sampled: frosted, liquid, solid and translucent all differ), Settings › Appearance › Sidebar; Mac verify run 41942091615 (`macverify-192`) on Apple silicon and Intel, the real app's Memory page with the tick dial | ✅ |
| The phone app | Playwright at iPhone size against the demo: the memory ring is the tick dial, its number a size down to clear the ticks; the earlier green; `connect.js` in Node: 16 of 16; the mockups checked for an orange edge: none | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at four widths: *New in 1.9.2* with its picture (the Memory page over Bloom with the liquid glass sidebar), the badge, nothing cut off, every section with room, the swatches, no overflow or errors; every picture on the site and in the README redrawn, and the link preview | ✅ |


### The release

Branch CI 41944407131 on 90fea17 (Linux; Windows build, tests and publish; macOS arm64 and x64) ✅. Pushed to main: CI
41945805168 ✅, Website 41945805201 ✅ (the live site shows *New in 1.9.2* and the badge), Release 41945805144 ✅:
**Coreloom 1.9.2**, Latest, tag v1.9.2 → 90fea17, ten assets (the Mac's dmg and zip for Apple silicon and Intel, the
Windows installer and portable zip, the three stable names and SHA256SUMS.txt), notes from the changelog.

### Updating to 1.9.2 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.9.2's code) and the published 1.9.1 → the published 1.9.2, run 41950628795 (`macupdatetest-192`) | ✅ Intel the first time: found, verified and replaced in under a minute each, 1.9.2 started with `--updated`. Apple silicon failed the first attempt only because GitHub refused the runner's update checks (*GitHub rate limit reached*, its address shared with other jobs; on the second launch it downloaded and verified 1.9.2 after the test's 10 minutes were up); the rerun of that job passed both paths: found, verified and replaced in about 20 s each, 1.9.2 started with `--updated` |

(A first push of `macupdatetest-192` went out from a stale local `main` (1.8.2's aa759d0, run 41947135947); it tested
nothing of 1.9.2 and isn't counted.)
### Not verified yet

- The sidebar's four surfaces, its shadow and its blur on real screens (Windows at 100–200 % scaling, a Retina Mac), over a bright picture of your own, and how much a second frost costs on a slow GPU.
- The 1.9.0 and 1.9.1 items still open (the look and the motion on real screens, the splash on 4K, the accent move on real saved settings, the core scheduling colours on a real Ryzen X3D).

## 1.9.3: a new PC picture; a Gradient noise slider; the selected range shown again, a Live badge as tall as the picker

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release193Tests`: noise defaults to the standard 50 with a factor of 1, 0 is none and 100 twice the standard, a 1.9.2 file gets the standard, odd values are clamped, a copy keeps it) and view models (`Release193ViewModelTests`: the slider starts at *Standard*, every change saved under Appearance, *Off* and percentages, rounded and clamped, *Reset noise*) and every earlier test | ✅ in the container (Core 778, view models 230) |
| The new PC picture | `build/pc-render-cutout.py` cut the render out of its background (rembg's isnet model, then the case's outline filled so the glass, feet and perforated side stay solid); checked over magenta, a light and a dark background. `build/pc-render.py` rebuilt the layers for the new picture: the six fans' rings and blades fitted again, the glow split out so it takes the accent, the pump screen's and the card's text painted out and drawn live. Page shots run 41963083467 (`shots-193`): the Overview in the dark theme, light theme, Aurora and Dunes; the glow follows the accent, the pump shows the CPU temperature, the card reads *RTX 5090*; the warm glint on the glass edge is in the render itself | ✅ |
| Gradient noise | Page shots: the Gaming banner at none, the standard and twice the standard (smooth, grain, strong grain); Settings › Appearance › Gradient noise with its slider and *Standard*. MacShots: the same banner at 0, 50 and 100, and the row in Appearance (scrolled to the Sidebar) | ✅ |
| The header | The selected range sits on a raised, lighter shape with a faint rim in both themes; the Live badge is exactly the picker's height (page shots, MacShots, and the real app on GitHub's Macs: Mac verify run 41963086021 (`macverify-193`) on Apple silicon and Intel, light theme, tests 187 + 1 skipped and 188 passed); the clip check 0 cut off | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at four widths: *New in 1.9.3* with its picture (Windows: the Overview with the new PC; Mac: Settings › Appearance with the noise slider), its points and badge, nothing cut off, every section with room, the backgrounds switcher, no overflow; every picture on the site and in the README redrawn, and the link preview | ✅ |

### The release

Branch CI 41964447518 on a58c45d (Linux; Windows build, tests and publish; macOS arm64 and x64) ✅. Pushed to main: CI
41965211388 ✅, Website 41965211542 ✅ (the live site shows *New in 1.9.3* and the badge), Release 41965211407 ✅:
**Coreloom 1.9.3**, Latest, tag v1.9.3 → a58c45d, ten assets (the Mac's dmg and zip for Apple silicon and Intel, the
Windows installer and portable zip, the three stable names and SHA256SUMS.txt), notes from the changelog.

### Updating to 1.9.3 on a Mac

| Run | Result |
|---|---|
| 0.9.0 (built from 1.9.3's code) and the published 1.9.2 → the published 1.9.3, run 41966402083 (`macupdatetest-193`) | ✅ on Apple silicon and Intel, all four the first time: found and verified in 23–27 s, replaced after quitting, 1.9.3 started with `--updated` |

### Not verified yet

- The new PC picture on real Windows screens at 100–200 % scaling, and the grain at none on a real screen (it can show faint steps in the darkest gradients).
- The 1.9.0–1.9.2 items still open (the look and motion on real screens, the splash on 4K, the sidebar surfaces on real hardware, the core scheduling colours on a real Ryzen X3D).

## 1.9.4: eight Mac Gaming boosts in place of the Metal HUD; glows that aren't cut off; centred icons; no glow behind the Mac; a smaller PC

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release194Tests`: a workload starts with a game or a long busy GPU and ends after a quiet spell; High Power Mode is raised on the charger, put back after, and a hand change is left alone; the sudoers rule allows only the charger's power mode for a safe user name; the memory guard suggests the biggest apps, never the game or macOS, and growing swap during a game counts; thermal headroom follows macOS's state and counts slowdowns, an idle chip running slow isn't throttling; the cores' time shared out and what competes with the game found; MetalFX found by class name, across two pieces of a stream and only where a program keeps names; a universal program's Apple silicon slice; displays; the governor lists heavy apps first and never the game, macOS or launchers; quit profiles kept tidy and older settings with the boosts off) and view models (`Release194ViewModelTests` with a fake Mac: the Metal HUD made way for eight boosts, each with Details; High Power Mode automation asks once, raises for a game and puts the mode back, waits on battery and is unavailable without High Power Mode; the memory guard's Details list the apps; MetalFX, displays and Rosetta report what they find; the governor quits ticked apps, keeps them for a game and reopens them after, also when quitting while a game runs; the core and Rosetta boosts don't apply on an Intel Mac; nothing changes on Windows) and every earlier test | ✅ in the container (Core 794, view models 239) |
| Glows aren't cut off | MacShots measures every glowing card on every page against what's drawn around it (`glow-check.txt`): Overview 10 cards, Benchmarking 2, GPU 5, CPU 5, Memory, Storage and Devices 1 each, 0 cut off. With the fix taken out, 9 of the 10 Overview cards had their glow cut, so the check sees it. `overview-hover.png` shows a hovered card's full glow | ✅ |
| Icons centred and scaled alike | All 156 Mac icons are drawn on one 18-point grid and centred in their boxes. Measured on the Overview's GPU, GPU temperature, CPU and CPU temperature tiles (MacShots at 2×, dark and light): every glyph's centre 0 px from its tile's centre, the thermometers and the chip the same height | ✅ |
| No glow behind the Mac | MacShots (every Mac model drawing) and the real app on GitHub's Macs: the Overview's Mac stands on its own | ✅ |
| The Mac's Gaming boosts | MacShots with a sample Mac: the boosts list, each boost's Details (memory, MetalFX, displays, cores, power, thermal, Rosetta) and the background-apps card with a game's quit list; strict run, 0 binding errors. The real app (Mac verify run 42036895995, `macverify-194`, on e801863): the Gaming page counts 9 boosts on a virtual Mac with no charger and no High Power Mode, the two power boosts *Not available*; tests 187 + 1 skipped (Apple silicon) and 188 (Intel); 12 pages, quits cleanly, no errors in the log beyond GitHub's rate limit for the update check | ✅ |
| The smaller PC | Page shots run 42036892097 (`shots-194`): the Overview's PC at 174 × 208 with even room above, below and to its left, the fans, pump and card text in place; the clip check 0 cut off on all 29 shots | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor at four widths: *New in 1.9.4* with its picture (Mac: the Gaming boosts; Windows: the Overview with the smaller PC), six points and the badge, nothing cut off, every section with room, the backgrounds switcher, no overflow; every picture on the site and in the README redrawn, and the link preview | ✅ |

### The release

Branch CI 42038793648 on d3fa2b8 (Linux; Windows build, tests and publish; macOS arm64 and x64) ✅. Pushed to main: CI
42041811412 ✅, Website 42041811526 ✅ (the live site shows *New in 1.9.4* with the Mac boosts and the smaller PC),
Release 42041811648 ✅: **Coreloom 1.9.4**, Latest, tag v1.9.4 → d3fa2b8, ten assets (the Mac's dmg and zip for Apple
silicon and Intel, the Windows installer and portable zip, the three stable names and SHA256SUMS.txt), notes from the
changelog.

### Updating to 1.9.4 on a Mac

| Run | Result |
|---|---|
| The published 1.9.3 → the published 1.9.4, run 42043795817 (`macupdatetest-194`) | ✅ on Intel (first attempt) and Apple silicon (second attempt; the first was refused by GitHub's rate limit): found and verified in 26–33 s, replaced after quitting, 1.9.4 started with `--updated` |
| 0.9.0 (built from 1.9.4's code) → the published 1.9.4, same run | ✅ on Intel. On Apple silicon both attempts' first check was refused by GitHub's rate limit for the runner's shared address (`GitHub rate limit reached`), so the test's ten minutes ran out; after the reopen the app downloaded and verified 1.9.4 (it installs at the next start), the same path that passed from 1.9.3 |

### Not verified yet

- High Power Mode automation on a MacBook Pro that has High Power Mode, plugged in: the password prompt, the sudoers rule, the switch while a game runs and the mode coming back after it.
- MetalFX found in real games that use it, GPU time per app (read from the GPU's IORegistry user clients, keys taken from Apple's driver as it was known), and the performance-core split from `proc_pid_rusage` on real macOS versions.
- The displays' ProMotion, HDR and colour depth on real built-in and external displays.
- The background governor quitting and reopening real apps (apps that ask to save are left to the person).
- The 1.9.0–1.9.3 items still open.

## 1.9.5: a lighter, safer overlay; real FPS with frame generation and input latency; Reflex in place of maximum performance

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release195Tests`: the present events and their event-id filter's bytes; the graph's redraw rate at most 60 a second; the topmost guard claims twice per window and then stays under it until another window comes to the front; *Show over exclusive-fullscreen games* off by default; the two new readings in the catalog, not on the Mac; PresentMon's CSV read by column name, with seconds or milliseconds and "NA"; no frame generation, DLSS 2× and 4× from Reflex markers, Reflex without frame generation, AMD Fluid Motion Frames from frame types, input-to-photon latency, the tracker's windows) and view models (`Release195ViewModelTests`: the overlay's real FPS and latency readings and their amber and red, the settings card's note, real FPS is FPS's own number without frame generation, the phone leaves them out, Reflex where *Maximum graphics card performance* was, the old power mode put back once, Reflex's Details list, finding Reflex's files, the driver settings) and every earlier test | ✅ in the container (Core 811, view models 249) |
| What counting frames costs a game | Page shots runs 48874079549, 48876480297 and 48878597812 on GitHub's Windows machines (4 cores, no graphics card): tools/Coreloom.FrameProbe, a Direct3D 11 game on WARP presenting as fast as it can, 6 s × 3 rounds each with no counter, 1.9.4's session and 1.9.5's. Events delivered per second: 23,609 / 34,854 / 18,607 with 1.9.4 (a quarter of them presents), 6,157 / 8,717 / 4,542 with 1.9.5 (all presents). The game's own frame rate: 1.9.4 −9.8 % / +0.1 % / +0.6 %, 1.9.5 −3.9 % / +0.2 % / −3.1 % against no counter, at 4,700–8,900 FPS | ✅ a quarter of the events; the frame-rate change is within these machines' noise |
| The overlay over a game that keeps itself on top | The real `OverlayService` with the sample shell over the probe (`--topmost`: full screen, puts itself back on top every 100 ms when covered), 40 s: the game put itself back 5 times; the overlay claimed the top 4 times (twice when shown, twice after End turned it off and on) and stayed under the game 71 times; 1.9.4 claimed it at every half-second check | ✅ |
| The hotkey | Raw input (`Overlay hotkey listening (raw input)`); End pressed with the game in front turned the overlay off, pressed again on | ✅ |
| Real FPS and input latency | PresentMon 2.6.0 run on the probe with 2× frame-generation markers (PC Latency events on every other present): `25 real · 2× FG` beside 48–54 FPS; with markers on every present (Reflex without frame generation) no factor, and `48 real` beside 54 FPS (PresentMon's count of the same frames over a slightly different second; without frame generation real FPS now shows FPS's own number); input latency 19–20 ms after clicks and key presses. GitHub's machines send no display events, so PresentMon with display tracking wrote nothing (0 bytes in 8 s, also with only `--process_id` and `--output_stdout`) and 405 frames in 8 s with `--no_track_display`; Coreloom now switches to that after 4 s without frames while its own counter sees the game draw, and the check shows it doing so. Turning the readings off left no PresentMon process and no trace session | ✅ (without display tracking) |
| Exclusive fullscreen | Windows' notification state read as 6 over the windowed probe (3 is exclusive fullscreen, when the overlay steps aside) | ✅ the state is read; stepping aside itself not tried |
| Pages | Page shots run 48878597812: the overlay's settings with the new readings, the preview label in the corner away from the overlay (it ran into the wider overlay when centred), *Show over exclusive-fullscreen games*; Game Boost with *Reflex low latency* and its Details; the clip check 0 cut off on all 31 shots | ✅ |
| The Mac | Mac verify run 48878682383 (`macverify-195`, on 28704c5): Coreloom 1.9.5 on Apple silicon and Intel, 12 pages, quits cleanly, no errors or warnings in the log; tests 187 + 1 skipped (Apple silicon) and 188 (Intel) | ✅ |
| Website | Playwright as a Mac, a Windows and a phone-sized visitor: *New in 1.9.5* with the overlay's settings picture, four points and a fifth for each system, the badge, no overflow, every picture loads (the film is copied in when the site is published); every picture on the site and in the README redrawn, and the link preview | ✅ |

### The release

Branch CI 48881016130 on 616551a (Linux; Windows build, tests and publish; macOS arm64 and x64) ✅. Pushed to main:
Website 48882655491 ✅ (the live site shows *New in 1.9.5* with the overlay's settings), Release 48882655682 ✅:
**Coreloom 1.9.5**, Latest, tag v1.9.5 → 616551a, ten assets (the Mac's dmg and zip for Apple silicon and Intel, the
Windows installer and portable zip with PresentMon inside, the three stable names and SHA256SUMS.txt), notes from the
changelog. Main's CI 48882656808: Linux, Windows and the Intel Mac ✅; the Apple silicon job got no runner within
15 minutes and was cancelled before its first step (the same job passed on the branch run of the same commit, and the
release built, signed and opened the Apple silicon app); started again, it passed, so main's CI is ✅ on all four jobs.

### Updating to 1.9.5 on a Mac

| Run | Result |
|---|---|
| The published 1.9.4 → the published 1.9.5, run 48884727547 (`macupdatetest-195`, from origin/main) | ✅ on Apple silicon and Intel, first time: found and verified in 23–26 s, replaced after quitting, 1.9.5 started with `--updated` and the *Coreloom was updated to 1.9.5* banner |
| 0.9.0 (built from 1.9.5's code) → the published 1.9.5, same run | ✅ on Apple silicon and Intel, first time (25–33 s) |

### Not verified yet

- The frame rate the overlay costs in real games on a real graphics card (1.9.4 cost 7–8 FPS on the owner's PC), and whether the games that crashed with it now run.
- PresentMon with display tracking on a real PC: frames shown, PC Latency from NVIDIA Reflex, input-to-photon latency; DLSS, FSR and XeSS frame generation and AMD Fluid Motion Frames in real games.
- Whether games running under Windows' fullscreen optimizations report exclusive fullscreen (state 3), so the overlay steps aside over them.
- Raw input alongside anti-cheat software.
- *Reflex low latency* on a real NVIDIA driver: the Control Panel's *Low Latency Mode* reading *Ultra* and *Off*, and *Prefer maximum performance* put back to the default once.
- Updating from 1.9.4 to 1.9.5 inside the Windows app (*Settings › Updates*); the release carries the versioned installer and portable zip the Windows updater looks for, as every release since 1.2.0 has.
- The 1.9.0–1.9.4 items still open.

## 2.0.2: presets that reach the score target, the new tuning section, ten boosts

Jerry's request (2026-12-30, 10:48): two boosts out and the other ten laid out evenly; every preset to aim for the score
target, undervolts too, without the full 600 W; the Overclocking & Undervolting section redesigned. At 13:09: release it to the public as 2.0.2. (Until then its branch called it 2.1.0.)

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release202Tests`, with a simulated card): the four presets reach the same target, the undervolts on less power; an undervolt starts low and gets more power only once its offsets are spent; a target out of reach says how close it got; a long test or a new power limit that fails steps back and measures the score again; how far each undervolt goes on each card family; proofs from 2.0.0 and 2.0.1 become the presets' results; a search left from 2.0.1 reads as Balanced; the power plan put back only when Coreloom switched it; the grids' columns. View models (`Release202ViewModelTests`): found, then applied without a test; a raised and a lowered target; what the page shows while another preset is tested; a step back and its undo; a card whose power limit is fixed; the ten boosts. A stopped or interrupted search says how it ended (`Release200ViewModelTests`) | ✅ Core 969, view models 302 |
| The page on Windows | Page shots runs 52802422517 to 52814283390 (the last on 708a9e0, the released code) on GitHub's Windows machines with a simulated RTX 5090: ten boosts, and the section at stock, after 2.0.1, during a search, with all four found, with a raised target, with an own preset in the light theme, and with the activity log, at 1709×1166, 1440×960 and 1080×860. What they showed was fixed on the way: the target's number cut off, a dial panel half the banner wide, a button alone on a second line, *In use* still on a preset while another was tested, and the tiles' last lines cut off in a 1,440-pixel window | ✅ |
| Every page | Page shots run 52810433653 (shots-202, e9865c9): all the Windows pages, no icon button cut off, the overlay in its games as in 2.0.1 | ✅ |
| Windows app, Mac app | CI run 52810433509 (e9865c9): Windows build, tests and publish, macOS x64 and arm64, Linux. Run 52814283137 on the released code (708a9e0) | ✅ |
| Pictures and website | The website's Windows pictures and the README's redrawn from these runs, each viewed; the Mac's are 1.9.9's. The page served locally as a Windows, Mac, 820-pixel and phone visitor: *New in 2.0.2* with the right fourth line for each system, nothing wider than the window, the badge on one line on a 360-pixel phone. The tuning picture says that it shows sample values, there and in the README | ✅ |

### Not verified yet

- Everything the presets do on a real card: whether each undervolt reaches 400,000 on Jerry's RTX 5090, how many watts it
  draws, how long a search takes, and that the driver takes a power limit, a clock cap and offsets together. The scores and
  watts in the pictures are the simulated card's.
- The one-time restore of the power plan and the driver's power mode on a PC where a removed boost was on.

### Published

- main 27770f7; `git diff 708a9e0` on src, tests, tools and native is empty. Release run 52815937376 ✅ on the first
  attempt; CI on main (run 52815937120) ✅ on Windows, Linux, macOS arm64 and x64.
- **Coreloom 2.0.2** published 2026-12-30 19:04 UTC (14:04 local) as Latest, tag v2.0.2 → 27770f7, 10 assets. All nine
  downloads match SHA256SUMS.txt, and the portable zip's Coreloom.exe says 2.0.2.
- Website run 52815937062 ✅; the live page shows *New in 2.0.2*, the new badge, ten boosts and the new pictures.
- Mac update test (macupdatetest-202, run 52819558082): 0.9.0 and the published 2.0.1, each → 2.0.2, on Intel ✅ first
  time and on Apple silicon ✅ on the second attempt (GitHub had no arm64 machine for the first).
- Not tried: updating from 2.0.1 on Windows.

## 2.0.1: the overlay's Compact and Expanded views

Jerry's request (2026-12-23, 11:59): the features of another overlay's compact and expanded views in Coreloom's, in its
own look; at 15:12: publish it as the public release 2.0.1. (Until then its branch called it 2.1.0.)

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release201Tests`: Windows' Direct3D events read from bytes a real run sent, 64-bit and 32-bit; every byte of graphics memory counted once, with placed, committed, reserved and aliased resources; the rendered size from the depth buffers; the minute's lows and longest frame; real frames from Reflex markers and frame types; DLSS, FSR and XeSS by their files, eight folders deep; what limits the frame rate; the hotkey with keys let go at once; old settings keep their lines), view models (`Release201ViewModelTests`: both panels' content, each view's own readings, only what's shown is measured, suggestions off by default and held before they show, the sample game only in the preview, a Mac keeps its lines), Windows (`GameReadingsTests`: a busy thread found, no failure where there is no graphics memory) | ✅ Core 940, view models 292 |
| What the panel says about a game | Page shots runs 51398605378, 51401531193, 51405466156 and 51428448190 (the last on a514e58, the released code) on GitHub's Windows machines, the probe with `--scene` and 2× frame-generation markers, read through the app's own overlay service. Direct3D 12: 640×360 to 960×540, textures 107 MB, render targets 27, geometry 48, ray tracing 48, streamed 32, 14 pipelines (the game's 12 and the runtime's 2), about half the shown frames as real ones, all as the probe made them. Direct3D 11: 640×360 to 960×540, textures 21, render targets 27, geometry 48; its software Direct3D 11 reports no memory to the graphics kernel, so no total or budget there | ✅ |
| A game with many objects | Same runs, `--objects 40000`, one made and one released every frame: all 40,022 known after 1.0–1.3 s, 0 events lost, the longest frame 33–47 ms followed and 32–47 ms alone, none over 50 ms | ✅ |
| What it costs | Same runs, Direct3D 12 on WARP as fast as it goes: measuring 2–5 µs a frame, Compact 5–12 µs, Expanded −3 to 23 µs (at 120 FPS a frame has 8,333 µs), the longest frames unchanged | ✅ |
| Switching views | Ctrl + End sent to the game as a quick press: Compact ↔ Expanded, the overlay stays on. The first run (51395449533) turned the overlay off instead, which is why the key events are followed now | ✅ |
| Drawn inside the game | Both views in Direct3D 11 and 12, the graph in its place (it sat 6 px up and left since 1.9.6) | ✅ |
| Going back to 2.0.0 | Settings saved by 2.0.1 (Expanded, suggestions, new readings among the lines) loaded by v2.0.0's own Core: everything it knows is kept, the new readings are left out | ✅ |
| Pictures and website | Every Windows picture on the website redrawn (run 51428448190) and the new one of both views (`site/assets/windows-overlay-views.webp`, `assets/readme/coreloom-overlay.webp`, run 51432320983), each viewed; the Mac's are 1.9.9's. The page served locally as a Windows, Mac, 820-pixel and phone visitor: *New in 2.0.1*, the right fourth line for each system, nothing wider than the window, the badge on one line on a 360-pixel phone | ✅ |
| Mac | Its overlay and settings card drawn headless here: unchanged but for the size names (Small, Standard, Large) | ✅ |

### Not verified yet

- Everything about real games on a real graphics card: the rendered resolution with DLSS, FSR, XeSS and dynamic
  resolution; real FPS with DLSS Frame Generation at 2×, 3× and 4×; the kinds of memory in big engines; *Copied per
  frame* (an NVIDIA reading); whether anti-cheat lets Windows' budget be read; Vulkan games, which say nothing here.
- That there's no hitch when a real game's objects are listed, about four seconds after it starts drawing.
- FSR and XeSS frame generation through PresentMon in the overlay's real FPS.
- The moment *Draw inside games* (experimental, off) starts in a Direct3D 12 game: in two of five runs the probe had one
  frame of 232 and 459 ms in the part of the run where it starts. The overlay's own window showed none.

CI on a514e58, the released code: run 51428457136, Windows (tests, build, publish), Linux, macOS arm64 and x64 ✅.

### Published

- main eee79c0; `git diff a514e58` on src, tests and native is empty. Release run 51432844697 ✅ on the first attempt.
- **Coreloom 2.0.1** published 2026-12-23 20:50 UTC (15:50 local) as Latest, tag v2.0.1 → eee79c0, 10 assets.
  Setup, Portable and the *latest* Setup link downloaded: their checksums match SHA256SUMS.txt, and Coreloom.exe says
  2.0.1+eee79c0.
- Website run 51432844713 ✅; the live page shows *New in 2.0.1*, the new badge and picture.
- Mac update test (macupdatetest-201, run 51435297973): 0.9.0 and the published 2.0.0, each → 2.0.1, on Apple silicon
  and Intel ✅ on the first attempt, with the "Coreloom was updated to 2.0.1" banner.
- Not tried: updating from 2.0.0 on Windows.

## 2.0.0: Overclocking & Undervolting rebuilt, for everyone

Jerry's request (2026-12-21, 23:11): publish 2.0.0 as the public release. 2.0.0 is the code of 2.0.0-beta.1
(c35addc); only the version, the changelog, the README, the website and their pictures change, so the beta's
verification below holds for it.

### Verified

| What | How | Result |
|---|---|---|
| Same code as the beta | `git diff c35addc -- src tests build .github` on the release commit | ✅ the app and its tests unchanged; only the picture scripts and the Mac update test (its pre-release mode, 03bbba2) differ, neither part of the app |
| Pictures | Page shots run 50862614235 (shots-200d, the beta's code): every Windows picture on the website redrawn, plus *Overclocking & Undervolting* proven (`site/assets/windows-tuning.webp`, the whole Gaming page) and the section alone for the README (`assets/readme/coreloom-tuning.webp`); each viewed. The Mac pictures are 1.9.9's: nothing changed on a Mac | ✅ |
| Website before publishing | The page served locally and opened as a Windows, Mac, 820-pixel and phone visitor: *New in 2.0.0* with the tuning picture for both, the fourth line *No promises a chip can't keep* on Windows and *On your Mac* on a Mac, nothing wider than the window, the badge on one line on a 360-pixel phone | ✅ |
| Released | Release 50972041792 on dc7dca9, published 2026-12-22 04:39 UTC: **Coreloom 2.0.0**, Latest, not a pre-release, 10 assets like the beta's; CI 50972041779 ✅; website 50972041831 from dc7dca9 (New in 2.0.0, badge "Overclocking & Undervolting, rebuilt"), its download buttons (`releases/latest/download/…`) lead to v2.0.0 | ✅ |
| Mac update test | macupdatetest-200 (run 50987931532, from origin/main dc7dca9 plus b5d9dc6, which adds the step from the pre-release and the version check): 0.9.0, the published 1.9.9, and the published 2.0.0-beta.1 with *Include pre-release versions* on and off → 2.0.0, on Apple silicon and Intel. Each found, downloaded and verified 2.0.0 in about 25 s and restarted as `2.0.0+dc7dca9…` (the version it logs at startup, now required, since the beta's bundle also says 2.0.0). Apple silicon's first attempt hit GitHub's rate limit for requests made without signing in, on 1.9.9 and the beta with the setting on (the runner's shared address); the second got no Apple silicon runner in 15 minutes; the third passed all four | ✅ all eight |

### Not verified yet

- Everything on Jerry's RTX 5090, as for the beta: nothing in 2.0.0 has run on his card yet.
- Updating from 1.9.9 or the beta on Windows (the Windows installer step).

## 2.0.0-beta.1: Overclocking & Undervolting rebuilt (a test version)

Jerry's request (2026-12-21): bring Overclocking & Undervolting back for 2.0.0, but only once it's certain the
stabilizer won't keep lowering the settings over every little issue; what he wanted was a GPU benchmark score of
400,000 in Coreloom, the same settings in games, stable for hours. Built as 2.0.0-beta.1, a pre-release.

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release200Tests`: whose fault a crash or restart was, with Jerry's December 12 Shadow of the Tomb Raider crashes in `dxgi.dll` replayed; the search against a simulated RTX 5090: the smallest steps to a target, a lower target, a card already there, a target too far, a card that fails early, offsets that change nothing, power holding the core back, long tests that fail once and every time, proven under the target hot, one step more and when it isn't offered, a proven start put back, a long test stopped for heat, the PC stopping and the next search avoiding that point; NVIDIA's own driver resets only; the settings file, including what's under test and the per-card crash point; older versions' tunings kept as presets) and view models (`Release200ViewModelTests`: find, prove and bring back after a restart; a preset checked but not brought back until proven; the stabilizer with the December 12 crashes and a driver reset; undo; restarts in a game, not the card's, and with a graphics stop code; a search the PC or Coreloom stopped; stopping a search; a failing search; game time; 1.9.8's tuning retired; the target box; Coreloom closing in the middle of a search; a reset during a preset's check; an undervolt cut off by a restart or by Coreloom; two crashes of one fault; a long test stopped for heat; the driver not answering at start; one step more) | ✅ Core 915, view models 279 |
| A separate review | A reviewer that hadn't seen the work read the stabilizer and the search (read only) and found 8 bugs and 8 risks: closing Coreloom mid-search left the test's tuning on the card; an interrupted undervolt was never ended (and a restart during it was charged to the tuning in use); *one step more* could climb past a tuning that failed the long test; a fault during a preset's check was charged to the tuning in use; any full-screen program counted as a game; one fault could step back twice; a long test stopped for heat kept the unproven tuning; the PC's keep-awake request could outlive a search; plus 4101 from another graphics driver, settings not on disk before a step, restarts long after a tuning was applied, a reset at the very end of a run, a crash point that held back both clocks, an unproven best left applied, a step back that could go up, and no second try when the driver didn't answer at start | ✅ all fixed, each with a test; with each of the four view-model fixes undone, its test fails |
| Older versions read 2.0.0's settings | Each release's `Coreloom.Core` (v1.2.0–v1.9.9) loading a default 2.0.0 file and a well-used one with every new tuning field (a search, a proof, a step under test, a crash point) | ✅ every version from 1.6.0 reads both; 1.3.0–1.4.6 fail on the well-used one (`OverlayPosition` "Center", as for 1.9.9); 1.9.6–1.9.8 find no automatic scan to act on |
| Settings come back | The same file saved by 1.6.0's, 1.8.2's, 1.9.6's, 1.9.8's and 1.9.9's own code, then merged back by 2.0.0's `KeptSettings` | ✅ none differ after 1.6.0, 1.8.2 and 1.9.9; after 1.9.6 and 1.9.8 the activity log keeps its text but loses its tags and the undo (they save the list in their own shape) |
| Pictures | Page shots run 50862614235 (shots-200d, 95450ae): the section during a search (*Testing*, the step under test, the stock score measured), proven (target, proven hot and stock scores), the activity log after a driver reset with *Undo*, an unproven preset, the whole Gaming page. Earlier runs 50847983864, 50851862283 and 50859497091 found an empty target box, an empty half card, two different stock scores on one card, a cut-off caption and a stale outcome, all fixed | ✅ reviewed |
| CI | Runs 50851856598, 50859490993 and 50862609312 (Windows build and tests, Linux, macOS on Intel and Apple silicon) | ✅ |
| Released as a pre-release | Release 50866545445 on c35addc (the first attempt's Apple silicon build got no GitHub runner in 15 minutes; the re-run did): **Coreloom 2.0.0-beta.1**, marked pre-release, 10 assets like 1.9.9's; *Latest* is still 1.9.9, the website wasn't redeployed and its download buttons (`releases/latest/download/…`) still give 1.9.9; CI 50866545529 ✅ | ✅ |
| Updating to it, and not without asking | Mac update test macupdatetest-200b1 (run 50873173943, from origin/main with a new pre-release step): with the setting off, 0.9.0 and the published 1.9.8 go to 1.9.9, not the beta; the published 1.9.9 with *Include pre-release versions* on finds, downloads and verifies 2.0.0-beta.1 in about 25 s, installs it at the next opening, and it starts as 2.0.0-beta.1 with `--updated` and the *updated to 2.0.0-beta.1* banner. The beta reads its own version as 2.0.0-beta.1, so a later beta or 2.0.0 will be offered to it | ✅ all three on Intel first time; Apple silicon on the re-run (the first got GitHub's *rate limit reached* on the shared runner every time) |

### Not verified yet

- Everything on Jerry's RTX 5090: the driver taking Coreloom's offsets, the search reaching 400,000, an hour-long test,
  real driver resets and crashes, and the restart check reading Kernel-Power 41, EventLog 6008 and Kernel-General 12.
- That Display 4101's first value names the driver on his Windows (seen in published event XML, not on his PC).
- The keep-awake request ending when a search does (`powercfg /requests`), and closing Coreloom mid-test putting the
  card back before it exits (both written for Windows' rules; no Windows here).
- Updating to the pre-release on Windows (the installer and the portable copy; the choice of release is the same code
  the Mac test ran, the Windows installer step isn't).

## 1.9.9: Overclocking & Undervolting removed, Other versions, the processor's cooler

Jerry's request (2026-12-19): remove Overclocking & Undervolting from the Gaming page; a way in Settings › Updates to pick
the version he prefers; his CPU has a 420 mm Arctic Liquid Freezer III, not a fan, so the Processor page's health card
(and anywhere else relevant) should say so.

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release199Tests`: 1.9.8's saved tuning read and reset only when not stock, then dropped from the file; the versions offered from 1.6.0 with this copy's package and checksums, newest first; skipping the newest when going back, and an older checker staying quiet about it but not the next one; the release list newest first without drafts; settings an older version leaves out put back, its own changes kept, a shortened list of names restored; the kept copy merged at load and deleted; the X870E Nova's header names sorted; a liquid cooler on one cable, with a pump header, a stopped pump and a warm coolant) and view models (`Release199ViewModelTests`: the list, going back with the question first, the checked download installed, the newest skipped and the settings kept; reinstalling; a bad checksum; cancel; six then all; Jerry's board with Automatic and Liquid cooler; a pump header found and stopped; no picker on a Mac; no tuning on the Gaming page) | ✅ Core 842, view models 256 |
| Older versions read 1.9.9's settings | Each release's `Coreloom.Core` built from its tag (v1.2.0–v1.9.8) and loading a default and a well-used 1.9.9 settings file with its own `SettingsStore.Deserialize` | ✅ every version from 1.6.0 reads both; 1.3.0–1.4.6 fail on the well-used one (`OverlayPosition` "Center", 1.4.7), so 1.6.0 is the oldest offered |
| Settings come back | The same file saved by 1.6.0's, 1.8.2's and 1.9.8's own code (they drop 13, 8 and 1 settings: background, sidebar, noise, cooler, newer Gaming switches, the overlay's *Input latency*), then merged back by 1.9.9's `KeptSettings` | ✅ none differ |
| Going back works the same way as an update | Read in the code: the installer replaces files with `ignoreversion` and has no version check; the portable swap's `--apply-update --wait-for` is unchanged since 1.6.0 (`FolderUpdate.cs` identical); the Mac swap checks only signature and bundle id; every version since 1.6.0 skips the skipped newest release unless the person checks | ✅ by reading |
| Jerry's board | LibreHardwareMonitor 0.9.6's source names the ASRock X870E Nova WiFi's headers *Chassis Fan #1*, *CPU Fan #1*, *CPU Fan #2*, *AIO Pump*, *Water Pump*, *Chassis Fan #2/#3*; Arctic says the Liquid Freezer III's all-in-one cable carries the pump's speed | ✅ the sample PC in the pictures uses these names |
| Pictures | Page shots run 50567424233 (shots-199a): the Gaming page with no tuning section; the Processor page as 1.9.9 with *Liquid cooler running · 2,140 RPM on average (CPU Fan #1)* and the *Cooler* picker; Settings › Updates › Other versions (20 versions, 1.6.0 to 1.9.9) with *Go back to Coreloom 1.9.6?*; 31 pages, no icon button cut off. MacShots: 57 pictures, 0 binding errors, Settings › Updates › Other versions on the Mac (20 versions). Website: New in 1.9.9 as Mac, Windows and phone visitors, nothing cut, no overflow | ✅ reviewed |
| CI | Run 50567421955 on fe2b534 (Windows build and tests, Linux, macOS) | ✅ |
| Released | Release 50570661849 on fcd5997: **Coreloom 1.9.9**, Latest, 10 assets; CI 50570661867 ✅; website 50570661921 from fcd5997 (New in 1.9.9, badge "Go back to an earlier version, any time") | ✅ |
| Mac update test | macupdatetest-199 (run 50571744917, from origin/main fcd5997): 0.9.0 and the published 1.9.8 → 1.9.9 on Apple silicon and Intel, each found, downloaded and verified in about 25 s and reopened as 1.9.9 | ✅ all four, first time |

### Not verified yet

- Going back for real: installing an older version with the installer, a portable copy and on a Mac, then returning to
  1.9.9 (the pieces are tested; the whole hand-off runs on GitHub's runners only after 1.9.9 is published).
- The stock reset on Jerry's RTX 5090 after 1.9.8's Performance overclock (needs his PC; the log line says what it did).
- His board's real readings: which header his cooler is on and what *AIO Pump* reads.

## 1.9.8: FPS counted once per frame, no Real FPS, the Gaming page rearranged

Jerry's screenshot (2026-12-12): the overlay read *208 FPS · 208 real* in Shadow of the Tomb Raider while ReShade's own
counter showed *104 fps*.

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release198Tests`: a test present before every frame leaves 104 of 208 starts as frames, a present inside another on the same thread is the same frame, another thread's present is its own, a lost stop doesn't swallow later frames, without stop events every non-test start counts, the test flag is DXGI's only; the catalog without Real FPS and saved settings dropping it) and view models (FPS from Coreloom's count with input latency beside it, the Stabilizer's latest entry and the activity log) | ✅ Core 860, view models 257 |
| Test presents leave the count | Page shots run 49020720436 on GitHub's Windows machines: the probe made a `DXGI_PRESENT_TEST` present before each of its frames (`--present-test`, 737 of them). Windows wrote a present event for every one: 2,184 present calls, of which 737 were the test presents, left out, and 1,447 counted as frames. The overlay read *52* while the game measured *52.7* FPS. Counting every present, as 1.9.7 did, would have read about 105 | ✅ the doubling reproduced and fixed |
| Present stops | Same run: the stop events arrive, so presents inside other presents can be told apart (none happened in the probe) | ✅ |
| The Gaming page | Same run's pictures: the *In-game overlay* row in the Game Boost banner under the four tiles, the dial tile and the right side the same height; Overclocking & Undervolting with the card beside *Automatic*, compact presets beside the *Stabilizer* with its latest activity, the activity log; the overlay's settings without Real FPS; 31 pages checked, no icon button cut off. A preset's values were cut short by its kind label, so the kind moved beside the name (checked again in run 49023666706) | ✅ pictures reviewed |
| The Mac | MacShots (headless) of every page, 0 binding errors: the overlay row in the Mac's Game Boost banner | ✅ |
| Again on the final build | Page shots run 49023666706 on 3eb123a: overlay *51* while the game measured *53.1* FPS; 2,170 present calls, 736 test presents left out, 1,434 counted as frames; graph 202 px across the overlay's 202 px; 31 pages, no icon button cut off | ✅ |
| Released | Release 49025346457 on da573e0: **Coreloom 1.9.8**, Latest, 10 assets; CI 49025346441 ✅; website 49025346450 from da573e0 (New in 1.9.8) | ✅ |
| Mac update test | macupdatetest-198 (run 49027139159, from origin/main da573e0): 0.9.0 and the published 1.9.7 → 1.9.8 on Intel first time. Apple silicon's first attempt couldn't check: GitHub's rate limit on that runner (`GitHub rate limit reached` in the app's log, as with 1.9.6); re-run (attempt 2): 0.9.0 and 1.9.7 → 1.9.8, each found, downloaded and verified in about 23 s, reopened as 1.9.8 with `--updated` | ✅ both Macs (Apple silicon on the re-run) |

### Not verified yet

- The FPS in Shadow of the Tomb Raider with ReShade/RenoDX on Jerry's PC. The test-present doubling is reproduced and
  fixed, but whether that game makes test presents, presents inside presents, or both isn't known until he looks; the
  log's FPS line every 15 s says which were left out. With frame generation on, FPS counts every frame shown,
  generated ones too, as other overlays do.
- The card's voltage on a real card (the units fix is from the code: the reading is in volts).

## 1.9.7: the overlay back in its own window

Jerry reported on 2026-12-12, a few hours after 1.9.6, that with the in-game overlay on, games crashed or didn't open at
all. 1.9.6 loaded the overlay DLL into a DirectX 11/12 game as soon as its window was in front with the graphics
modules loaded, which also catches launchers and splash windows in a game's folder and games whose anti-cheat loads
late. Without his log, which part crashed isn't known. 1.9.7 turns *Draw inside games* off for everyone once
(`OverlaySettings.Revision` 2), makes it off by default and labelled experimental, waits until a game process has run
for 60 s before judging or loading anything (`InGameDrawer.SettleTime`), and turns the switch off altogether when any
game closes unexpectedly with the overlay inside it.

| What | How | Result |
|---|---|---|
| Tests | Core: settings from 1.9.6 (revision 1, drawing inside on) come out off at revision 2; turned on again at revision 2 it stays on; off by default; the judge with the switch on as before | ✅ Core 864, view models 258 |
| The window overlay | The 1.9.5 window overlay with 1.9.6's Real FPS and graph: overlay check run 49010991698 (shots-overlay-197) read *49 · 25 real · 2× FG · 20 ms lag* over the probe; with the switch turned on (the check waits 3 s instead of 60) drawing inside still worked in Direct3D 11 and 12 | ✅ |
| Released | Release 49014017140 on 70dd9ce (the first, 49010988521 on 557bdc7, stopped on a Mac governor test reading its app list while it was rebuilt, fixed in 70dd9ce): **Coreloom 1.9.7**, Latest, 10 assets; CI 49014016973 ✅; website from 557bdc7 (New in 1.9.7) | ✅ |
| Mac update test | macupdatetest-197 (run 49015566605, from origin/main 70dd9ce): 0.9.0 and the published 1.9.6 → 1.9.7 on Apple silicon and Intel | ✅ both, first time |

### Not verified yet

- That the crashes Jerry saw are gone on his PC with 1.9.7 (expected, since nothing is loaded into games), and which
  part of the in-game drawing caused them (his log's *Overlay* lines would say).

### Mac update test for 1.9.6

macupdatetest-196 (run 49006267886, from origin/main 78d55c7): 0.9.0 built from 78d55c7 and the published 1.9.5 →
1.9.6 ✅ on Intel first time (started with --updated); Apple silicon ❌ first (GitHub's "rate limit reached" on the
shared runner, four times) ✅ on the re-run.

## 1.9.6: the overlay drawn inside games, Real FPS from the game's markers, Overclocking & Undervolting

### Verified

| What | How | Result |
|---|---|---|
| Tests | Core (`Release196Tests`: Reflex marker events by name and their data, the frame-generation factor, Real FPS's order of sources, only each process's main swap chain counted, a new main swap chain taking over, drawing inside games on by default and the own-window list tidied, `InGameOverlay.Judge` for store and library games, programs that aren't games, anti-cheat modules, files and names, 32-bit, other graphics APIs, the own-window list and the switch, crash exit codes, every verdict's line; `TuningTests`: a tuning clamped to the card's and Coreloom's ranges in 15 MHz steps, cards recognised (laptops and other makers not), each card's five presets in the driver's steps, the curve raised and capped, a dragged point's offset and cap, the driver's raw table cut to the graphics curve, fan curves rising with their safety floors and their hysteresis, the stabilizer's steps, the automatic overclock and undervolt as test sequences, a scan the PC crashed during, the settings tidied) and view models (`Release196ViewModelTests`: the section with an RTX 5090's presets and live readings, a preset checked then kept, a failed check putting the previous tuning back, the stabilizer after a driver reset (not twice for one event) and after the second game crash, the start after a normal exit, an unexpected restart with and without the stabilizer, a scan the PC crashed during, the automatic undervolt end to end, dragging the curve's point and the fan points, the fans back to the card on exit, your own presets, no NVIDIA card and the Mac, *Maximum graphics card performance* back at its place and the overlay's status line) and every earlier test | ✅ in the container (Core 863, view models 258) |
| The overlay drawn inside a game | Page shots runs 48993162797 and 48999684684 (on c656630) on GitHub's Windows machines: the probe (`tools/Coreloom.FrameProbe`) copied under `steamapps\common` and run with Direct3D 11 and with `--d3d12`, with 2× frame-generation markers, the real `OverlayService` with *Draw inside games* on: the DLL loaded with the window hook in both, reported drawing (state 2) with no error, and the overlay window hidden; Direct3D 11 drew 485 and 466 frames, Direct3D 12 484 and 66 (it started drawing later in the second run, still state 2 with no error), at 960 × 540; the screen pictures show the overlay (FPS, *26 real · 2× FG*, the frame-time graph, GPU) in the game's own picture | ✅ Direct3D 11 and 12 (WARP) |
| Real FPS from Reflex markers | Same runs: the game presenting 46–60 frames a second with markers on every other one read e.g. *53 · 27 real · 2× FG* (Direct3D 11) and *51 · 26 real · 2× FG* (Direct3D 12), from Coreloom's own count of the markers; with markers on every frame, *51 real* and no factor; the settings preview at 141 FPS reads *141 … 71 real · 2× FG* | ✅ |
| The frame-time graph as wide as the overlay | Run 48999684684: in the settings preview with FPS, frame time, Real FPS and Input latency on, the graph is 277 px wide, the same as the overlay's widest line (its size's shortest width is 161 px); in the game's picture it spans the FPS line | ✅ |
| What drawing inside costs | Same runs, the probe presenting as fast as it can (about 4,500–9,400 FPS on WARP, the processor drawing everything), 7 s × 3 rounds: the overlay's window −4.6 % and −7.4 %, drawn inside −41.7 % and −39.3 % (about 76–139 µs a frame, the processor drawing the overlay's pixels into every frame) | ⚠️ not meaningful without a graphics card: there a frame takes 8,333 µs at 120 FPS and the overlay's quad a few µs of the card's time; the cost of the window over a game (Windows composing it) can't happen on these machines |
| Overclocking & Undervolting on the page | Run 48999684684: the Gaming page with a sample RTX 5090 (its 71-point curve, an automatic undervolt applied, two history entries): the status card, the five presets in one row at 1,440 px wide (three and two at 1,000 px), *Automatic*, the *Stabilizer*, and *Curves & fans* with the raised curve, the values and the fan curve; 31 pages checked, no icon button cut off. Earlier runs found the *Performance overclock* title running into its label, numbers split from their units, the fan curve's label under a point and, at 1,000 px, four presets and one alone on a row; fixed and checked again (run 49001511725: three and two at 1,000 px, five in a row at 1,440 px) | ✅ pictures reviewed |
| Mac | Mac verify run 48996372520 (macverify-196): the app built, started and checked on Apple silicon and Intel; the Mac pictures drawn headless here, with the overlay's settings card over the Gaming page | ✅ both |
| CI | Runs 48999675235 (c656630) and 49001508838 (25a063a) on release-1.9.6: Windows build, tests and publish, macOS x64 and arm64, Core and view-model tests on Linux | ✅ |
| Website | Served locally and opened as a Mac, Windows and phone visitor: *New in 1.9.6* with windows-tuning.webp, no sideways overflow; the badge reads the latest release's version from GitHub and the film is copied in by the Pages workflow, so both show only once published | ✅ |

### Not verified yet

- The frame rate with the overlay drawn inside real games on a real graphics card, and that the 7–9 FPS the window cost is gone; games with DLSS Frame Generation (Streamline presents generated frames itself), HDR games, and games that recreate their swap chain.
- Real FPS in real games with DLSS Frame Generation (2× and multi frame generation).
- Everything in Overclocking & Undervolting on a real NVIDIA card: the NVML calls (offsets, cap, power limit, fans), the curve read through NVAPI, the 20-second check and the automatic scans, the stabilizer seeing a real driver reset. GitHub's machines have no graphics card; the rules have tests, the hardware calls don't.
- The 1.9.0–1.9.5 items still open.

## How to re-run the checks that can run anywhere

```bash
dotnet test tests/Coreloom.Core.Tests            # needs nuget.org access for the real xunit packages
dotnet test tests/Coreloom.ViewModels.Tests
python3 build/check-xaml.py
```

To see the pages' layout on Windows without a Windows PC, push to a branch named `shots-…`: the *Page shots*
workflow draws them with sample data and publishes the PNGs on the `pageshots-output` branch. For the Mac app,
`dotnet run --project tools/Coreloom.MacShots -- out` draws every Mac page on any system, and pushing a branch named
`macverify-…` builds, packages, opens and photographs the real app on GitHub's Macs (results on the
`mac-verify-arm64` and `mac-verify-x64` branches). After a release, pushing a branch named `macupdatetest-…` updates
an older Coreloom to it on both Macs (results on `mac-update-test-arm64` and `mac-update-test-x64`).

On Windows, `./build/build.ps1` builds everything and runs every test, including the Windows integration
tests against the real machine.
