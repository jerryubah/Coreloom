# Architecture

Coreloom is a layered .NET 10 application. Only the bottom-right box knows about WPF, and only the Hardware
layer calls Windows sensor APIs, so most of the logic is testable on any OS.

```
┌──────────────────── Coreloom.App (WPF, net10.0-windows10.0.19041.0) ───────────────────────────┐
│ Views (XAML) · chart controls · ThemeService · tray · startup · single instance · App.xaml.cs │
└───────────────▲──────────────────────────────────────────────────────────────────────────────┘
                │ data binding (frames delivered on the UI thread, coalesced)
┌───────────────┴────────────── Coreloom.ViewModels (net10.0, no WPF types) ──────────────────────┐
│ ShellViewModel · page view models · TimelineViewModel · Metric/Chart VMs · Settings · Updates │
└───────────────▲──────────────────────────────────────────────────────────────────────────────┘
                │ TelemetryFrame (immutable) · HistoryStore · MetricCatalog · DeviceRegistry
┌───────────────┴────────────── Coreloom.Core (net10.0, platform-neutral) ────────────────────────┐
│ TelemetryEngine · ITelemetryProvider · History + M4 downsampling · AlertEngine · Settings     │
│ UnitFormatter · axis/curve math · GitHub release client · checksums · resumable downloads    │
└───────────────▲──────────────────────────────────────────────────────────────────────────────┘
                │ ITelemetryProvider implementations
┌───────────────┴────────────── Coreloom.Hardware (net10.0-windows) ──────────────────────────────┐
│ NVML (GPU) · PDH + NtQuerySystemInformation (CPU) · memory · storage IOCTLs + PDH (disks)     │
│ network statistics · SMBIOS · process sampler · LibreHardwareMonitor adapter (optional)      │
└──────────────────────────────────────────────────────────────────────────────────────────────┘
```

`Coreloom.Diagnostics` (CoreloomDiag.exe) reuses Core and Hardware without any UI.

On a Mac the top and bottom layers are swapped for their macOS counterparts and everything in between is shared:

```
┌──────────────────── Coreloom.Mac (Avalonia 11 on Avalonia.Native: AppKit + Metal, net10.0) ─────┐
│ Views (AXAML) · chart controls · ThemeService · menu bar item · app menus · in-game overlay  │
│ single instance · login item · notifications · updater (MacUpdateInstaller) · App.axaml.cs    │
└───────────────▲──────────────────────────────────────────────────────────────────────────────┘
                │ the same Coreloom.ViewModels and Coreloom.Core as on Windows
┌───────────────┴────────────── Coreloom.Hardware.Mac (net10.0, P/Invoke to macOS) ──────────────┐
│ host_processor_info (CPU) · IOReport (clusters, GPU, ANE, power) · SMC + HID sensors          │
│ host_statistics64 (memory) · IOKit storage + statfs · interface counters · IOAccelerator      │
│ Metal device, benchmark and stress test · process sampler                                    │
└──────────────────────────────────────────────────────────────────────────────────────────────┘
```

## The Mac app (1.6.0)

- **One set of view models.** Every page's view model is shared. `PageContext.Platform` (`HostPlatform.MacOS`)
  switches what has to differ: labels and texts ("Mac", "menu bar", "Open at login"), which metrics a page shows
  (performance and efficiency cores, the Neural Engine, the tiler, memory pressure), Gaming's boosts, Smart
  Optimize's categories and protections, binary memory units (`UnitFormatter.BinaryMemoryByDefault`) and the
  first-launch defaults (`MacDefaults`). Platform services (`IGamingService`, `IOptimizeService`, `IDeviceService`,
  `IHardwareBenchmarkService`, `IUpdateInstaller`, startup, notifications) have Mac implementations in
  `src/Coreloom.Mac/Services`.
- **Views.** Each WPF page was converted to Avalonia (`Views/*.axaml`): styles became `ControlTheme`s and
  `UserControl.Styles` selectors, triggers became classes bound to view-model flags or converters, and pieces
  that only make sense on Windows (the AMD processor card, CPU core scheduling, CPU cache optimization, VRAM management) are left
  out of the Mac pages rather than hidden at run time. `tools/Coreloom.MacShots` draws every page headlessly with
  sample Apple silicon readings and fails on any binding error.
- **App shell.** `Program.Main` takes the single-instance lock (a `flock` and a Unix socket in Application Support)
  before the interface starts: a second launch hands over its request (`--page <key>`) and quits. `App.axaml.cs`
  is the composition root: telemetry host, settings, updates, the menu bar item (`MenuBarService`), the app menus
  (`AppMenus`), the in-game overlay (`MacOverlayService`, an `NSWindow` at the status level that ignores the mouse,
  with a Carbon global hotkey), wake detection, the game watcher and quitting on log-out (SIGTERM).
- **Window chrome (1.8.1).** The window draws one background all around (`WindowBackdrop`, which leaves the
  sidebar's squircle open when the sidebar is translucent) and the sidebar floats on it as glass.
  `WindowChrome.PlaceButtons` moves macOS's close, minimize and zoom buttons into the glass: it shrinks the title
  bar's container (`NSTitlebarContainerView`) to a strip just big enough for them, so the rest of the top edge stays
  Avalonia's, and sets each button's origin; a 250 ms check puts them back whenever AppKit lays the title bar out
  again (resizing, becoming active), except in full screen. A log line two seconds after launch records where the
  buttons are and which view a click on the controls near the top reaches.
- **Menu bar modules (1.8.1).** `MenuBarModulesViewModel` (shared) works out each module's reading from every frame;
  `MenuBarModuleRenderer` draws one as a template image (stacked label, value, slim bar) and `MenuBarModuleItems`
  shows each as its own `NSStatusItem` (variable length, so ⌘-drag ordering works), with a small menu whose actions
  come back through a runtime Objective-C class.
- **Desktop picture (1.8.1).** `DesktopPicture` asks `NSWorkspace` for the main screen's picture, converts it once
  with `sips` to a 960-pixel PNG in Coreloom's local folder (keyed by path, size and date), and keeps a 36 × 24 copy
  that `MacIllustration` draws mirrored on the MacBook's keyboard deck with screen blending. The MacBook itself is
  `Assets/MacBook/body.png` (made from the supplied mockup by `build/mac/make-macbook.py`, screen cut out) and
  `deck.png`, the deck's mask.
- **Permissions.** Coreloom asks macOS for nothing at launch. Bluetooth is requested from the Devices page when the
  person clicks *Allow Bluetooth* (through CoreBluetooth, which doesn't block); the power mode, `purge` and the DNS
  cache use `osascript`'s administrator prompt, on a click. High Power Mode automation (1.9.4) uses that prompt once to
  install `/etc/sudoers.d/coreloom-powermode` (written to a file with a dot, which sudo ignores, checked with
  `visudo -cf`, then moved into place) allowing only `/usr/bin/pmset -c powermode 0|1|2` for the user; it then runs
  `sudo -n` for those three commands, and removes the file when it's turned off.
- **No glow behind the Mac picture (1.9.4).** `MacIllustration` no longer draws a halo in the lighting colour behind
  the MacBook (or the light under the desktops and tower); the lighting colour stays on the screen when the desktop
  picture is off, and on the status light.
- **Icons (1.9.4).** Every icon is a `c:GridIcon` (a `Path` with the `IconPath` theme, `Stretch="None"`): it draws the
  24-point grid's icon at one scale for every icon (18 grid points fill its box; most icons are 16–18 across, the
  widest 19) with its outline centred in the box. Before, `Stretch="Uniform"` fitted each icon's own outline to the box
  and Avalonia pinned it top-left, so narrow icons (the thermometer) sat left of centre and every icon had its own
  scale. Glyphs that are a control of their own (close, chevrons, plus, play, pause) set `Fit="True"`: they fill their
  box, centred.
- **Glows aren't cut off (1.9.4).** Avalonia clips every templated control to its bounds (`TemplatedControl`
  overrides `ClipToBounds` to true), so the two `ContentControl`s around each Overview card, and the `ItemsControl`s
  holding cards, cut a card's pointer glow (which spreads 14 points outside it) at the card's rectangle. Styles.axaml
  sets `ClipToBounds="False"` on plain `ContentControl` and `ItemsControl` (a type selector matches that type only, so
  buttons and lists keep theirs). MacShots writes `glow-check.txt`: for each page, every card with `EdgeGlow` checked
  against its clipping ancestors (a scroll viewer may cut it only at its top and bottom).
- **Packaging.** `build/mac/bundle.sh` publishes a self-contained single file for `osx-arm64` or `osx-x64`, lays out
  `Coreloom.app` (only Mach-O code in Contents/MacOS; Info.plist, the icon, licenses and notices in Resources),
  signs it inside out (ad hoc, or Developer ID with the hardened runtime and notarization when the release has the
  secrets), and writes the update zip (`ditto`) and the disk image (`dmgbuild`, or plain `hdiutil`).
- **Updates.** The same `UpdatesViewModel` and verified, resumable downloads as on Windows; the package is
  `-macos-arm64.zip` or `-macos-x64.zip`. `MacUpdateInstaller` copies the verified zip to a private folder, checks
  its hash again, unpacks it with `ditto`, checks the bundle identifier and `codesign --verify --deep --strict`,
  and a small shell helper swaps the bundles after Coreloom quits (keeping the old one until the new one is in
  place) and reopens it with `--updated` or `--update-failed`.

## Coreloom Connect (1.7.0)

Phones see a computer's readings through a small server inside Coreloom, on the local network only.

```
 phone browser                                    Coreloom (Windows or Mac)
┌──────────────────────────┐   HTTP, LAN only    ┌───────────────────────────────────────────────┐
│ src/Coreloom.Phone        │ ◄──────────────────│ Core/Connect/MiniHttpServer (TcpListener)     │
│ app.js  gauge.js chart.js │   GET / app files  │   ConnectServer: routing, Host check, pairing,│
│ connect.js (protocol)     │ ──────────────────►│   sessions, long-poll /api/live, WebAssets    │
│ vendor/crypto.js (noble)  │   POST /api/…      │ ViewModels/Connect: ConnectHost (start/stop,  │
└──────────────────────────┘   sealed readings   │   firewall, addresses) · RemoteFeed (frame →  │
                                                 │   JSON) · ConnectViewModel (Settings › Connect)│
                                                 └───────────────────────────────────────────────┘
```

- **Server.** `MiniHttpServer` is a deliberately small HTTP/1.1 server on a `TcpListener` (IPv6 dual mode, IPv4 as a
  fallback): keep-alive, `Content-Length` bodies only (no chunked uploads), 16 KB headers, 32 KB bodies, 32
  connections, and connections from anything but loopback, private, link-local, carrier-grade NAT (100.64/10) and
  IPv6 unique-local addresses dropped before a byte is read. `ConnectServer` refuses Host names that aren't an
  address, `localhost`, a `.local` name or the computer's own name (DNS rebinding), serves the phone app's files
  (embedded in Core under `connect-web/`, with ETags, gzip and a strict Content-Security-Policy) and the API.
- **Pairing.** `PairingWindow` holds a 32-byte link secret (in the QR code's URL fragment, which a browser doesn't
  send) and a six-digit code, renewed every five minutes, after each use and after five wrong codes; ten failures
  in a minute pause pairing for a minute. It's open only while Settings › Connect is on screen
  (`SettingsViewModel` calls `ConnectViewModel.SetVisible`). A paired phone may ask for a one-time setup link
  (15 minutes, at most four) so a Home Screen copy, which has its own storage on iOS, can pair itself.
- **Cryptography** (`ConnectCrypto`, and the same steps in `connect.js`): an ephemeral P-256 ECDH per pairing; the
  shared X coordinate, the pairing secret and both public keys give through HKDF-SHA-256 an encryption key and a MAC
  key; the phone proves the secret with an HMAC, and the computer answers with a random 32-byte device key sealed
  with AES-256-GCM. Each session derives keys from the device key and a nonce from each side; requests carry an
  HMAC over path and body and a strictly increasing counter; readings come back sealed with the counter in the
  associated data. Known-answer tests pin the C# and JavaScript sides to the same values.
- **Readings.** `ConnectHost.OnFrame` runs after the shell's own frame handling and builds a snapshot
  (`RemoteFeed`: names, formatted values, colours from the desktop's scales, health, specs, storage, network and
  battery) only while a phone is watching. `/api/live` long-polls up to 20 s; the first answer also carries the
  last two minutes of chart history. The snapshot's `update` says when this computer has a newer version
  (`UpdatesViewModel.ShowBadge`), for the phone's notice bar.
- **The phone's overlay (1.8.0).** A live request with `"overlay":true` keeps that session's `OverlayUntil` a long
  poll plus ten seconds ahead; `ConnectServer.OverlayWatched` is true while any session's is, and
  `OverlayWatchedChanged` tells `ConnectHost`. While watched, the host starts `IForegroundFrameRates` (Windows:
  `PhoneFrameRates`, a lease named "phone overlay" on the shared `EtwFrameRateSource`, for the foreground window's
  program; a Mac has none) and a 500 ms timer republishes the last snapshot with an `overlay` part from
  `RemoteOverlay`: `values` (every overlay reading this computer has, the in-game overlay's items and look, built on
  the UI thread with each frame) and `live` (the program, its FPS and the frame times shown since the last
  publish, on the host's own clock so the phone can place them). The readings use `OverlayReadings`, which the
  in-game overlay shares. What a phone chooses to show stays in its own storage.
- **Platform.** `IConnectPlatform` lets Windows add and remove its firewall rule (`netsh advfirewall`, private and
  domain profiles, Coreloom's own program and port) and check whether the network is Public
  (`Get-NetConnectionProfile`). macOS needs no permission to accept connections (Apple TN3179); the Mac app's
  Info.plist still carries `NSLocalNetworkUsageDescription`.
- **Paired phones** live in `connect.json` in the settings folder (mode 600 on a Mac): the computer's id and each
  phone's id, name, key and when it was paired and last seen; at most 20.

## Telemetry pipeline

1. **Providers** implement `ITelemetryProvider`.
   - `Initialize` detects hardware and registers metrics, each with a canonical ID, a kind, a category and
     its provenance.
   - `Poll` writes values.
   - `Shutdown` releases native handles.
2. **Canonical IDs** (`MetricIds`) such as `cpu/load`, `gpu/0/temp` and `gpu/0/temp/hotspot` let several
   sources describe the same quantity. Each registration carries a **priority**: NVML 100, PDH CPU 50,
   LibreHardwareMonitor GPU 50, LibreHardwareMonitor CPU 40, LibreHardwareMonitor CPU load 10.
   - The frame takes the highest-priority source that produced a value in that cycle.
   - Every LibreHardwareMonitor sensor is also available unmerged under `lhm/...` as a "raw sensor".
3. **Provenance.** Values are `Measured` (read from a sensor or counter) or `Derived` (computed from
   measured values, for example the average effective clock or the Task Manager-style clock).
   - The UI labels derived values.
   - A metric with no source has an *unavailable reason*, such as "Requires administrator rights and the
     PawnIO driver", that the UI shows instead of a number.
4. **TelemetryEngine** runs on a dedicated background thread.
   - **Staged initialization.** Stage 0 brings up the fast providers (NVML, PDH, storage, network) first.
     LibreHardwareMonitor (stage 1) follows, so the dashboard shows data within about a second.
   - **One frame per interval.** Each cycle builds one immutable `TelemetryFrame`, appends tracked metrics to
     history and raises `FrameProduced`. The default interval is 1 s; the range is 0.25–10 s.
   - **Slow providers.** A provider with a `MinimumPollInterval` keeps its last values between polls, so
     they aren't treated as missing.
   - **Fault isolation.** A provider that throws three times in a row is marked *Faulted*, shut down and
     re-initialized with back-off (5, 10, 30, 60, then 120 s). This covers GPU driver updates and device
     resets. NVML's fatal codes (`GPU_IS_LOST`, `DRIVER_NOT_LOADED`, `RESET_REQUIRED`, …) raise errors, so
     a lost driver is detected within three polls and NVML is re-initialized. Unsupported queries are
     simply dropped. After sleep and resume, the app asks for a full re-initialization.
   - **Disabled sections** (*Settings → Monitoring*) are skipped entirely.
   - **Lighter while gaming (1.4.6).** `GamingModeService` (app, every 2 s with a few window calls) decides whether a
     game is in front (`AdaptiveMonitoring.IsGameInFront`, Core: a program other than Coreloom filling its screen, not
     the desktop or taskbar, or a library game) and calls `ShellViewModel.SetGameInFront`. With *Lighter monitoring
     while gaming* on (default), `TelemetryEngine.TemporaryInterval` slows polling to the gaming interval (2 s
     default; 1, 2 or 5 s; at most 1 s while the overlay shows readings) without resizing history, `LowPriority`
     drops the telemetry thread to below normal, `ProcessPriority.GiveWay` lowers Coreloom's process priority, and the
     shell stops page updates while the game covers the main window. The telemetry thread runs at normal priority
     (above normal before 1.4.6). `OverheadMeters` registers Coreloom's own threads (sensor reading, window and
     overlay text, the overlay's graph and frame counter) and reads their processor time (`GetThreadTimes`) for
     *Settings › Diagnostics*.
5. **Frame delivery.** `App` subscribes to `FrameProduced`.
   - Alert rules are evaluated right there, on the telemetry thread, so alerts work while the window is
     hidden.
   - The UI gets at most one queued dispatcher operation, which always reads the *latest* frame. A slow UI
     can't build a backlog.

## History and charts

- **HistoryStore** keeps one ring buffer per tracked metric.
  - Each point is 12 bytes: a monotonic timestamp (`Environment.TickCount64`, unaffected by clock changes)
    and a float value.
  - Capacity is one hour at the current interval plus slack. At 1 s that's 3,632 points, about 43 KB per
    metric, so memory is bounded no matter how long Coreloom runs.
- **Downsampling.** Long windows are reduced with M4: the first, minimum, maximum and last point per pixel
  column. This keeps spikes that plain averaging would hide.
- **Curves** use monotone cubic interpolation (Fritsch–Carlson), so smoothed lines never overshoot the data:
  0 % stays 0 %. **Axes** snap to "nice" steps, with hysteresis so they don't jitter.
- **Rendering.** `LiveLineChart` and `Sparkline` draw with WPF's retained, GPU-composited `DrawingVisual`s
  and rebuild geometry only when a frame arrives.
  - Smooth scrolling is a composited translate animation at 30 fps, used for windows of 5 minutes or less.
    It is disabled with *Reduce motion*.
  - Hovering one chart moves a synchronized crosshair across all charts that share the `TimelineViewModel`.
  - Freezing charts stops the timeline while history keeps recording.
- **Minimized or hidden.** The shell deactivates the current page, so no bindings update and nothing
  renders. Polling, history and alerts continue.

## UI layer

- **MVVM.** Page view models (`OverviewViewModel`, `GpuViewModel`, …) expose plain properties and
  `ObservableCollection`s. Views are XAML with data templates and no logic in code-behind. View models
  never reference WPF, so they're unit-tested on Linux in CI.
- **Theming.** `ThemeService` creates every brush once, unfrozen, and animates its color on theme or accent
  changes. All XAML uses `DynamicResource` for brushes. The status colors double as the gauge scale: color keys
  `Tone.Cool`, `Tone.Normal`, `Tone.Warm` and `Tone.Hot` resolve to the success (green), info (blue), elevated
  (orange) and critical (red) brushes, and `Brush.*Soft` are tinted backgrounds of the same four.
- **Gauge colors.** `Thresholds` has a third level, `Cool` (`ThresholdLevel.Cool` below it). `GaugeTone` (Core,
  unit-tested) turns thresholds into stops on a gauge (`Stops`) and a gauge fraction into a position from 0 (green) to
  3 (red) with short blends at each boundary (`At`). `RadialGauge` with `ToneScale` colors its arc from the
  *animated* value, so the color glides with the arc; `MetricViewModel.GaugeCoolAt/WarmAt/HotAt` feed it. For
  ratings where more is better (speeds), the view model sets `Tone` directly and the gauge animates between colors.
  The memory and drive rings are tick dials too since 1.9.2 (`MemoryPanelViewModel.Fraction` and `VolumeViewModel.Fraction`
  with their `Gauge…At` stops from `Thresholds.Memory` and `Thresholds.DriveSpace`; the Memory page binds `Load`); the
  "in use" dot beside them follows `ColorKeys.ForLevel`, and `DonutChart` is no longer used in a page. Mica uses `DWMWA_SYSTEMBACKDROP_TYPE` on Windows 11
  22H2 and later. The custom caption buttons support Snap Layouts by answering `WM_NCHITTEST` with
  `HTMAXBUTTON`.
- **Cards in a row end on one line (1.4.7, 1.4.8).** Cards side by side share one bottom line, and the difference is
  taken by content that can use it rather than by empty space: `FitRows` (the process lists on the Processor and
  Memory pages) asks for its usual rows and shows more when its card is taller; a disk card's chart sits in a star row
  and grows; the Memory
  tiles share the donut card's height (`StretchRows`); in Smart Optimize's masonry (`StackedColumns` with
  `FillColumns`) the lower card of the shorter column (*Speed up*, whose startup list grows, or *Free up memory*, whose
  gauge stays centred) is marked `CanFill`. The Performance boosts are an `AdaptiveGrid` whose rows are each as tall
  as their longest card, with `FillLastRow` so an unfull last row spans the grid. Copy is kept short so the stretch is
  small. Grids of like tiles (gauges, metric tiles, charts) keep a uniform row height.
- **Page shots.** `tools/Coreloom.PageShots` (not part of the app) loads the app's resource dictionaries and theme
  into a plain WPF application, builds the Gaming, Memory, Processor, Graphics, Smart Optimize and Storage pages over
  sample data (a 9950X3D/RTX 5090 PC, two DIMMs, two NVMe drives), lays each out at 1600 DIP (and the Gaming page at
  1000) with the main window's text settings, and renders it at 125 % to PNG. `.github/workflows/pageshots.yml` runs
  it on Windows for pushes to `shots-*` branches and publishes the pictures as an artifact and on the
  `pageshots-output` branch, so layout can be checked without a Windows PC.
- **Settings** are JSON in `%APPDATA%\Coreloom\settings.json`, or `Data\` in portable mode.
  - Writes are atomic: write a temp file, then replace.
  - Writes are debounced by 600 ms.
  - A corrupt file is kept as `settings.json.bad` and defaults are used.

## Design system (1.4.1, 1.4.2)

- **Squircles.** `Squircle.Create` (Controls/SquircleBorder.cs) builds Figma's corner smoothing (figma-squircle,
  "preserve smoothing"): with smoothing ξ (0.6, Apple's) a corner starts (1 + ξ)·r from the vertex, a circular arc of
  90°·(1 − ξ) sits in the middle and two cubic Béziers lead into it; when the side is too short the straight lead-in is
  shortened, never the arc. `SquircleBorder` derives from `Border` (so the `Card`/`Card.Inset` styles and every
  `Border` template still apply) and replaces `OnRender`: shadow (a few widening translucent outlines, no blur effect),
  background, the glow, border, lit edge and sheen, all on the squircle; `ClipContent` clips children through
  `GetLayoutClip`. Every card and rounded container in the XAML, and the button, field, menu, tooltip, segmented and
  navigation templates, are `c:SquircleBorder`.
- **Glow cards.** `GlowKey` names a color (a series such as `Gpu`, a status such as `Success`, a temperature such as
  `Temp.Cool`, `Accent`); the card is lit from below by a radial gradient clipped to its shape and its lower rim
  brightens. When the key changes the color fades over 450 ms (the last drawn color eased toward the new one on
  `CompositionTarget.Rendering`). `Card.Glow` adds `EdgeGlow`: the pointer's position (eased toward the pointer each
  frame, only while hovered or fading) centres a radial gradient in the glow color itself (since 1.4.2, no second
  shade), stroked along the edge in four widths up to 28 px and clipped to the outside of the card (a combined geometry:
  the area around it minus the squircle), so it glows outward; inside, a faint 6 px rim and a bright 1.3 px line. It
  brightens as the pointer nears the edge. `HitTestCore` only answers inside the card's rectangle, so neither the glow
  nor a shadow takes the pointer.
- **Temperatures (1.4.2).** `MetricViewModel.IsTemperature` (its style is Temperature) and `GlowKey`
  (`ColorKeys.ForTemperature(Level)`: `Temp.Cool` blue, `Temp.Normal` teal-green, `Temp.Warm` amber-orange, `Temp.Hot`
  red; otherwise the series `ColorKey`). The palette has each band's glow color and a `.Tail`/`.Head` pair;
  `RadialGauge.TemperatureScale` colors the lit ticks from tail to head along the lit part, the pair blended between
  bands at the scale position (`GaugeTone.At`), and the head, orb and halo in the head color. The gauge cards and the
  dashboard's summary cards bind their glow, gauge, sparkline and icon to it.
- **Palette and glass.** The dark palette is near-black (`Background` #0A0B0E). Since 1.8.2 the sidebar and every card
  are one material (see *Backgrounds and frosted glass* below): `ThemeService` publishes the glass (`Brush.GlassFill`,
  `Brush.GlassRim`) from the accent, and what sits inside cards (`Surface`, `Input`, `Track`) is see-through so it takes
  on the glass; `Brush.Card` stays solid for menus, pop-ups and the message over the page.
- **Gauges.** `RadialGauge.Look` (Auto: ticks from 40 px, an arc for spinners and comets) draws a tick ring: unlit
  ticks in one geometry, lit ones per tick with alpha rising toward the head, the last ticks longer and lighter, a
  radial halo at the head, and a partial head tick so values glide. `Orb` adds a sphere of light inside.
- **Controls.** The liquid toggle (`ToggleSwitch`): track cross-fade, knob slide with `ElasticEase`, and on press a
  scale-up with the white cover fading to a glass lens. `QuickSearch` (Controls/QuickSearch.cs + implicit style): a
  borderless `TextBox` in a squircle field and a `Popup` list of `QuickSearchRow`s (hint, *Show all matches*, results
  from the page's `SearchSuggestions`, ranked by `SearchSuggestions.Rank`), Up/Down/Enter, picks on press, Ctrl+K/F via
  the window's `PreviewKeyDown`. `SmoothScroll` (attached to the page scroll styles) takes the wheel in
  `PreviewMouseWheel` at the innermost scroll area that can still move, eases the offset toward a target each frame
  (exponential, ~165 ms) and stops when something else scrolls. Over an open dropdown (the walk up from the pointer
  ends at a popup's root without reaching the page, or passes a `ComboBox` with its list open, which holds the mouse)
  it marks the wheel handled so the page stays put; the list's own scroll area still takes it when it can move.
- **Dropdowns (1.4.2).** `PopupAnchor.Align` (Start or Center) on a template's `Popup` switches it to custom placement:
  WPF passes the panel's and the control's sizes in screen pixels and moves the popup window by the returned point from
  the control's top-left, so the callback places the panel (inside its shadow margin) under the control, aligned or
  centered, with the gap scaled to the DPI, and above it as the fallback. Built-in `Bottom` placement follows Windows'
  right-handed menu setting (right edges aligned) and lines up the panel itself, not its margin. Open anchored popups
  are tracked; when a `SmoothScroll` page scrolls, each one on it is placed again (an offset nudge) or, once its control
  is out of view, closed through its owner (`IsDropDownOpen`).
- **Text.** Large text uses `TextFormattingMode.Ideal` (Display mode distorts big glyphs); headline numbers are Inter
  Bold with tabular digits (1.9.0 set them in Outfit Light; 1.9.1 put Inter back).
- **Icons.** `build/dark-icon.py` makes the dark-mode icon from the approved one (the mark's shape found by colour with
  thin highlights closed in, its outline anti-aliased from the original, put on a navy glass tile with a blue rim) into
  `assets/branding/dark`. `ThemeService` publishes `Image.AppIcon`/`Image.AppIconLarge` and raises `AppIconChanged`, on
  which the app swaps the window and tray icons (`AppIcons`) and, since 1.4.2, its shortcuts' icons
  (`ShortcutIconService`): Windows draws the Start menu entry, desktop shortcut and a pinned taskbar button from the
  shortcut, not the window. `coreloom-dark.ico` ships next to Coreloom.exe; in the background the service opens the
  `.lnk` files named for Coreloom in the user's Start menu (and a Coreloom folder there), desktop and *User Pinned*
  (TaskBar, StartMenu) folders through the Shell's `ShellLink` (Hardware/Native/ShellLink.cs), and for those that start
  this exe sets the icon by `ShortcutIcons.Desired` (Core: dark icon over the usual one in the dark theme, the exe's icon
  again in the light theme, a custom icon left alone), then `SHChangeNotify` (each file, then the icon association) so
  Explorer redraws them.

## Backgrounds and frosted glass (1.8.2)

One background spans each app's main window; the sidebar and the cards are frosted glass on it.

- **Settings.** `AppearanceSettings.Backdrop` (`BackdropSettings`, Core): `Kind` (Color, Gradient, Image, SeeThrough),
  the color, the gradient's id, the picture's id or `custom` with `CustomImage` (a file name in `AppPaths.BackdropDirectory`,
  the settings folder's *Backdrops*), `ImageOpacity` (10–100 %) and `Blur` (0–100 %, 0–48 pt). `FrostPoints` (30 pt plus
  half the blur) is how much the glass blurs. `Normalize` repairs unknown ids and keeps only a plain file name.
- **Presets.** `BackdropPresets` (Core): eight dark colors, eight gradients (a linear sweep and two or three soft
  lights; *Coreloom*'s lights are the accent and its cooler and warmer neighbours) and six pictures. The pictures are
  Coreloom's own, computed by `build/backdrops/make-backdrops.py` (noise, light and shading; no photographs) into
  `assets/backdrops/<id>.jpg` (2560 × 1600) and `<id>-thumb.jpg`, embedded in both apps.
- **Drawing.** `BackdropRenderer` (Core, pure pixel work, unit-tested) draws the window's background at its size in
  device pixels: gradients rasterized with dithering (below one 8-bit step, so long dark ramps don't band), pictures
  scaled to cover the window (blocks averaged first when shrinking a lot) and laid over the theme's background at the
  picture's opacity, then blurred (three box-blur passes, done at a reduced size when the blur is large). The *frost*
  is the same background a few times smaller and blurred by `FrostPoints`, with a little more color. The light theme
  pales colors and gradients toward its background and halves a picture's opacity. Since 1.8.6 the frost is at most
  four times smaller each way (it could be 32, and stretched back up it showed blocks), and `Blur` works in floating
  point and writes back with half a step of uniform noise, so wide blurs of dark gradients don't band while a flat
  color stays exact.
- **Grain over the Mac window (1.8.6).** Avalonia draws gradients without dithering, so the Mac's main window lays the
  grain tile (`GrainWindow`, one grain per Retina pixel) over everything at 3 %, hit-test invisible; the Mac dial's
  glow is twenty finer copies of the arc instead of eight.
- **The apps.** `Services/Backdrop` (one per app) takes the settings and theme from `ThemeService.Apply` and the size
  from the window's `WindowBackdrop`, debounces (30 ms after a change, 140 ms after a resize), decodes the picture once
  (macOS's sips converts HEIC), renders on the thread pool, turns the pixels into two bitmaps on the UI thread and raises
  `Changed`; a newer request supersedes one in flight. `WindowBackdrop` (behind everything, spanning the window) draws
  the background stretched to the window. `SquircleBorder.Frosted` (on the `Card` style and the sidebar) draws the
  whole frost clipped to the card's shape and offset by where the card sits over the window, under its glass fill, rim
  and sheen: on a Mac it draws again on `EffectiveViewportChanged` (scrolling and layout); on Windows a
  `TranslateTransform` inside the drawing is moved on `LayoutUpdated`, so scrolling doesn't redraw the card.
- **See-through.** `Kind = SeeThrough` is macOS's vibrancy (`AcrylicBlur`) or Windows 11's Mica for the whole window;
  `Brush.ContentLayer` is then the theme's background at about half strength, the glass only tints, and on Windows text
  is smoothed in grayscale (ClearType can't be blended onto see-through pixels). Where Mica isn't available the
  setting falls back to the *Coreloom* gradient. `AppearanceSettings.UseMica` (before 1.8.2) is no longer read.
- **Settings › Appearance › Background.** `BackdropViewModel` (ViewModels): the kinds, swatches (gradient previews
  drawn by `BackdropRenderer`, the pictures' thumbnails), *Choose…* (`IShellService.PickOpenFile`; the picture is copied,
  the previous copy deleted, at most 60 MB) and the two sliders, each change saved through `SettingsService` and applied
  by the theme at once.

## The sidebar's look (1.9.2)

Settings › Appearance › Sidebar sets what the sidebar is made of, its drop shadow and its blur, on both apps.

- **Settings.** `AppearanceSettings.Sidebar` (`SidebarSettings`, Core, unit-tested): `Surface` (`Solid`, `LiquidGlass`,
  `FrostedGlass`, `Translucent`; saved by name), `Shadow` and `Blur` (0–100 %, `Standard` 50 in the middle). A file
  without it (1.9.1 and older) gets frosted glass at 50/50, which is the sidebar as it was. `ShadowDepth` is
  `SquircleBorder.Shadow` (0 … 2, 1 the old shadow; past 1 `DrawShadow` spreads further as well as darkening).
  `FrostPoints(cards)` is the cards' frost scaled by the blur (twice at 100 %, a light 4 points at 0 %), liquid glass
  times `LiquidClarity` (0.45). `Blurs` is false for solid and translucent, `NeedsOwnFrost` true for liquid glass and
  for a blur other than 50.
- **Drawing.** `BackdropRequest.SidebarFrostPoints` asks `BackdropRenderer` for a second frosted copy
  (`BackdropLayers.SidebarFrost`) only when the sidebar needs its own; each app's `Backdrop.SidebarFrost` is that copy
  or the cards' frost. `SquircleBorder.SidebarFrost` picks it, and `SquircleBorder.Highlight` lays a brush over the
  fill inside the shape.
- **The four surfaces.** `ThemeService.PublishSidebar` publishes `Brush.SidebarFill`, `Brush.SidebarRim`,
  `Brush.SidebarHighlight` and the numbers `Sidebar.Sheen`, `Sidebar.Shadow` and `Sidebar.Frosted`, which the sidebar's
  `SquircleBorder` takes as dynamic resources. Frosted glass is the card glass (`Brush.GlassFill`, `Brush.GlassRim`,
  sheen 1). Liquid glass is a thin tint (about 19–34 % ink in the dark theme) over its clearer frost, a rim bright at
  the top left and again at the bottom right, a highlight down from the top and sheen 2.2. Translucent is a flat
  see-through tint (about 35 % ink) with nothing blurred, so the background shows sharp. Solid is the theme's `Card`
  colour with `CardBorder`.
- **Settings › Appearance.** `SidebarLookViewModel` (ViewModels, unit-tested): the four surfaces as a segmented
  choice with a line on each, the two sliders (the blur greyed out when there's nothing to blur) and *Reset shadow and
  blur*; each change is saved under "Appearance", which applies the theme again.

## Banners, dials and glass buttons (1.8.3)

- **Banners.** The Gaming and Smart Optimize banners and the *What's new* card are `Card` glass with three layers on
  top: `Brush.HeroGlow` (a radial light at the top centre in the accent, from a lighter shade to a deeper one, gone by
  about 60 % of the height), `GrainTexture` (`assets/textures/grain.png` from `build/textures/make-grain.py`, tiled at
  4.5 %, so the dark gradient doesn't show steps on 8-bit screens) and `Brush.HeroLine` (a bright hairline along the
  top edge, fading at both ends). All from `ThemeService.PublishHeroLooks`, rebuilt with the theme and accent. Since
  1.9.3 every grain layer's opacity is the dynamic resource `Grain.Opacity` (and the Mac window's `Grain.WindowOpacity`),
  4.5 % (3 %) times `AppearanceSettings.NoiseFactor`: *Settings › Appearance › Gradient noise* (`Noise` 0–100, 50 the
  standard) takes it from none to twice.
- **The dial.** `HeroDial` (both apps, drawn in code): a 270° arc open at the bottom, its track faint, its value from a
  deeper shade of its color to a lighter one in short pieces with round ends and a halo at the head, over eight wider,
  fainter copies for a glow without a blur effect; a 46-tick scale inside it lit up to the value; `StartLabel` and
  `EndLabel` under the arc's ends; a faint face; and its light, a radial glow rising from the bottom of the space it
  fills. It fills its tile (`Brush.DialTile`, `Brush.DialTileRim`) and centres itself, so the tile's walls are always the
  same distance away; `DialSize` caps it. The value eases over 650 ms, `Tone` (0–3 on the green … red scale, NaN for
  the accent) over 450 ms; while `IsSpinning` a comet with a fading tail runs along the arc every 1.6 s (not with
  *Reduce motion*). Gaming binds `Readiness` and `BoostsAvailable`; Smart Optimize binds `DialValue` (full before the
  first scan, then `RingProgress`) and `DialTone` (the result's `RingTone` once ready or done).
- **Glass buttons.** `Button.AccentGradient` (the key kept, so every banner button follows) and the sidebar's
  `Button.Update`: `Brush.GlowButtonFill` (charcoal in either theme), `Brush.GlowButtonRim` (lit along the top and toward
  the light) and `Brush.GlowButtonLight` (a radial light of the accent in the lower right corner, fuller on hover), with
  `Brush.OnGlow` (near white) for text and icons. `Brush.AccentGradient` is one hue now (a lighter shade, the accent, a
  deeper shade). Since 1.8.4 this is `Button.Glass`, and `Button.Secondary`, `Button.Subtle` and
  `Button.AccentGradient` are based on it (Secondary and Subtle in normal weight); `Button.Plain` (the old transparent
  Subtle) stays the base of icon buttons, and links, window buttons, pills and swatches keep their own looks. In 1.8.4
  `Button.Primary` was glass too; 1.8.5 made it the accent-filled button again (`Brush.Accent`, `Brush.AccentHover`,
  `Brush.OnAccent` text and icons), so a card's main action such as *Connect* doesn't look like the glass *Disconnect*
  beside it. Banner buttons stay glass, and the speed tests' *Start test* is `Button.AccentGradient` since their cards
  have the banner light. Since 1.9.2 the buttons take 1.9.0's colours on these corners: `Button.Glass` (and Secondary)
  is `Brush.Pill` with a `Brush.PillBorder` rim and the text colour, `Brush.PillHover` under the pointer, a press
  scales it to 98 %; `Button.Subtle` is the rim alone; `Button.Primary`, `Button.AccentGradient` and the sidebar's
  `Button.Update` are the accent with `Brush.OnAccent` text and icons (pressed: 88 % and 98 %). The charcoal glass
  (`Brush.GlowButton…`) remains only for the *What's new* card's icon tile.
- **Speed tests (1.8.4, 1.8.5).** The drive and internet speed tests are `Card` glass without a `Card.Glow` lamp, and
  their gauges (`ToneGauge`) have no colored orb; the arc keeps its rating color. Since 1.8.5 they carry the banners'
  three layers (`Brush.HeroGlow`, `GrainTexture`, `Brush.HeroLine`, card padding 0 with the content's margin inside),
  and so does the Memory page's top card with the memory ring, the page having no speed test.
- **Graph fills.** `ChartColors.AreaFill` eases from the fill's strength at the line to nothing at the bottom along
  `FillCurve`; sparklines also fade their fill in and out at the ends (`ChartColors.EdgeFade` as an opacity mask), so
  no hard edge shows on the card.

## The 1.9.0 look: dark glass, a deeper blue, motion (and what 1.9.1 and 1.9.2 put back)

The design uplift of 1.9.0 keeps every page's layout where it was (the sidebar's order, the page headers, the cards'
places) and redraws the language they're in, on Windows, the Mac and the phone alike. 1.9.1, by request, put back
the 1.8.6 type (Inter and JetBrains Mono, the same scale and weights), the 1.8.6 corner radii (buttons 10–11, badges
and status tags 6–8, the range picker 11, inputs 10, the search box 12, the toast 14; nothing is a fully round pill
except the switches), the 1.8.6 sidebar highlight (`NavItem`: a soft rounded bar with a 3-point accent line at its
left) and the tick-ring gauges with their gradient (`RadialGauge`'s `Auto` look, the orb inside on the metric cards).
What stays of 1.9.0 is listed from *Palette* on; the paragraphs on type, pills and rings describe 1.9.0 only. 1.9.2
put back the green from before 1.9.0, the accent on the switches and the ribbons splash, and took 1.9.0's button
colours (not its pills) for every button.

- **Type (1.9.0 only).** Outfit was the interface's only face, Light for the big numbers; 1.9.1 removed it from both
  apps and the phone app and restored Inter (UI) and JetBrains Mono (readings) with the 1.8.6 sizes and weights.
- **Palette.** The default accent is a deeper blue, `#2E7CF6` (`AccentPalette.Default`; the lighter `#5B8CFF` stays on
  offer as *Sky*). Settings saved before 1.9.0 that kept the old default move to the new blue once
  (`AppSettings.CurrentSchemaVersion` 2); an accent chosen on purpose is kept. The canvas is a shade darker
  (`Background` `#070A10`), and `Pill`, `PillBorder`, `PillHover`, `Toast`, `ToastText` and `ToastControl` are new
  tokens. 1.9.0 made *Success* a truer green (`#3DCB73`, light `#1D9E4E`); 1.9.2 put the earlier `#45D6A0` (light
  `#169F70`) back in both apps and the phone app.
- **Glass.** `ThemeService.PublishGlass` makes the cards and the sidebar a dark, nearly opaque, neutral fill over the
  frost (`BackdropSettings.FrostPoints` is 44 and up) with a hairline rim a shade lighter, so what's behind shows only
  as soft colour; the two glass lights are faint. The cards' own colour (`Card.Glow`'s lamp, lit edge and the pointer's
  edge glow, `SquircleBorder`) stays as it was. Corners: cards 18, insets 14, every control a pill (`CornerRadius`
  99 with `Smoothing` 0), status tags and badges fully round.
- **Controls (1.9.0, mostly undone in 1.9.1).** 1.9.0 made every button a pill, the switch 44 × 24 with a round
  knob, check boxes round, inputs and the search box pills and the sidebar's current page a solid accent pill. 1.9.1
  restored the 1.8.6 controls (`Button.Primary` accent-filled with 10-point corners, `Button.Glass` the charcoal glass
  with the corner light, the 1.8.6 switch geometry and the `NavItem` bar with its accent line) and kept the count
  beside a page's name (`PageViewModel.Badge`, `Badge.Count`: Drivers' updates waiting). 1.9.0 and 1.9.1 flooded the
  switch's track with green when on; since 1.9.2 it is the accent again (`Brush.Accent`), and the buttons take 1.9.0's
  colours (see *Glass buttons* above).
- **Gauges (1.9.0 only).** 1.9.0 drew `RadialGauge` as a thin smooth arc; 1.9.1 put the tick ring with its gradient
  and glow back (`GaugeLook.Auto` is ticks for gauges 40 points and up, as in 1.8.6), on the phone too.
- **Motion** (nothing with *Reduce motion*). `PageHost` blurs and fades the page you leave over 150 ms (the next page
  waits for it; the last page asked for while it goes wins). Each page's root panel has `Motion.Entrance`, which since
  1.9.0 plays `Stagger.Play`: the panel clears from a blur and rises 6 points while its cards (or the cards of a panel
  that is only a panel of cards) rise 14 points into place 42 ms apart, up to ten steps. The page title types itself
  in (`TypeIn.Text`, about a quarter of a second, the block already as wide as the whole word). `LiveLineChart` draws
  its line in from the left when it appears (a clip that widens over most of a second). The toast rises from below
  (`Reveal.FromBelow`; on the Mac the window rises it with `Stagger.Rise`); it is the 1.8.6 card again since 1.9.1
  (1.9.0 made it a light pill). The chart grids are dotted (`ChartColors.DottedPen`).
- **The phone app.** 1.9.0 set it in Outfit with thin arcs and pill buttons; 1.9.1 restored its 1.8.6 files (Inter,
  the tick ring) and kept the desktop's deeper blue in its palette. Since 1.9.2 its green is the earlier one again and
  its memory ring is the tick dial (`Ring`) instead of a solid donut.
- **Pickers (1.9.3).** The selected segment of every picker (the header's range picker, sizes, background kinds,
  the sidebar's surfaces) is a raised thumb, `Brush.SegmentThumb` (white 11 % in the dark theme, white in the light)
  with a `Brush.SegmentThumbRim` hairline; it was `Brush.Card`, which since 1.9.0's darker cards hardly differed from
  the track on dark backgrounds. The header's Live badge takes the range picker's height (bound to it) and its
  11-point corners.
- **The version number (1.9.2).** *What's new* sets the version in `Brush.VersionGradient`: in the dark theme the
  accent blended 66 % → 42 % → 24 % toward white (a light, clear blue; `Brush.AccentGradient`'s deeper end sank into
  the dark card), in the light theme the accent to its deeper shade.

## Overview header

`SystemSummaryViewModel` (owned by `OverviewViewModel`) holds the board name (title), the graphics card (subtitle), two
columns of specs and what the PC picture needs: the card's model badge, the pump-screen text, the lighting color
(`PcGlow`, saved in `Dashboard.PcGlow` and picked in the Customize card) and the fans' speeds. `SystemDescriptions` (Core, unit-tested) turns raw SMBIOS
and driver strings into readable ones: board vendor names ("ASUSTeK COMPUTER INC." → "ASUS"), the memory line, the
model badge and whether the card is discrete (integrated graphics get no badge).

**The picture** is a render (`assets/pc-render/render.png`) split into layers by `build/pc-render.py`, which also
writes `Views/PcIllustration.xaml`; edit the script and regenerate rather than editing the XAML. The Overview shows it
at 174 × 208 since 1.9.4 (196 × 234 before), with 6 points above and below it and 22 from the card's left edge. Since 1.9.3 the render
is Jerry's newer one, which came on a dark background: `build/pc-render-cutout.py` cuts it out of
`render-source.png` (rembg's isnet-general-use model, then the case made solid inside its convex outline above the
bottom edge, the feet made solid, nothing of the floor's reflection) and the fans' ellipses are fitted to each lit
ring's outer edge (the top fans seen from a little below, the bottom ones from above; 555 × 663 output). The layers
(`src/Coreloom.App/Assets/PcRender`) are:

- `base.png`: the render with its glow taken out. Each pixel is split by least squares into a neutral base and an
  amount of the render's blue; `glow.png` holds that amount as alpha. The app draws a rectangle in the chosen color
  masked by it, so Blue reproduces the render and the other colors relight it (fans, RAM, pump ring, the light
  spilling onto the glass and mesh). Rainbow animates the color around a wheel (14 s, 30 fps); Accent uses
  `Brush.Accent`.
- `blades-<fan>.png` (and `-blur`): each fan's disc unrolled to polar coordinates; its lowest angular harmonics are
  the lighting, which stays in `base.png`, and the rest is the blades, stored as black/white plus alpha on a circle.
  The app turns each circle and squashes it back into the fan's ellipse; the blurred copy fades in with speed.
- The pump screen's and card's text is painted out; the app draws the live values there (Inter, sized from the
  render's lettering).

`PcFans` maps the motherboard's fan readings (`board/fan/…`) onto the picture: the top fans follow the fans named for
the CPU, the bottom ones the other case fans; pumps are left out and headers reading 0 RPM are treated as empty.
Without names, or without readings (no PawnIO), all six follow the average or idle at 0.6 turns a second. The picture
turns at a thousandth of the real speed (1,200 RPM → 1.2 turns a second, capped at 3) so it never strobes. Each fan
has its own additive `DoubleAnimation` clock (60 fps); speed changes go through `ClockController.SpeedRatio`, so there
are no jumps. Clocks exist only while the picture is visible (not on another page, minimized, in the tray, or with
Reduce motion on); otherwise they are removed and the blades keep their angle, so a hidden Overview renders nothing.

`pc.png`/`pc.jpg` in the settings folder, or `assets/pc/pc.png` embedded at build time, replaces the picture
(`PcImages`, decoded once at most 800 px wide); the lighting color doesn't apply to it.

**Customize** is a card over the Overview (`DashboardEditorViewModel`, owned by `OverviewViewModel`): the lighting
color, the min/max/avg switch, and which cards and panels show in what order. Every change goes through
`SettingsService.Update("Dashboard", …)`, so the shell's settings fan-out re-lays out the dashboard behind the card
immediately. It closes with its X, *Done*, Esc or a click on the scrim (`Brush.Scrim`). Settings no longer has a
Dashboard section. It also holds `Dashboard.ShowPcPicture` (on by default), which hides the header's picture.

## Dashboard grid

The Overview's summary cards and panels share one grid. `OverviewViewModel.Tiles` holds a `DashboardTileViewModel`
per visible card (its content, `Order`, `ColumnSpan`, `RowSpan` and limits); the collection only gains and loses
cards, and the panel orders them by `Order`, so moving a card never rebuilds the others' templates (their charts keep
running). Sizes are saved per card in `Dashboard.Cards[].Columns`/`Rows`, only when they differ from the default
(`DashboardCatalog.SizeOf`: cards 1 × 2, panels 2 × 3, at most 6 × 8).

`DashboardLayout` (Core, unit-tested) is the math:

- the column count for a width (6, 4, 2 or 1: even counts keep two-column panels side by side);
- placement in order, left to right and top to bottom, each card after the one before it;
- the row height (the smallest that fits every card at its minimum rows, so about half a summary card);
- where a dragged card lands: the place in the order whose position is nearest its top-left corner, with
  hysteresis so it doesn't flicker;
- snapping a resize to whole cells.

`DashboardGrid` (App) measures each card at its width to set the row height, then at its final size; this is why
the storage list sits in a `HeightCap`. Since 1.8.2 rows can differ in height: a card that fits its content
(`DashboardCatalog.FitsContent`: System health; `DashboardGrid.FitsContent`) doesn't count toward the row height;
`DashboardLayout.FitSizes` grows it down to the bottom of any card sharing its rows, and `DashboardLayout.RowHeights`
makes rows that only such cards cover exactly as tall as their content (shared out over their rows). Inside, the
parts' `AdaptiveGrid.FillHeight` drops to fewer columns while they still fit, so a stretched card fills its height. It arranges the cards and glides them to new places with a translate
animation (none with Reduce motion or when only the window size changed). Dragging starts after the system drag
distance from anywhere in a card that isn't a control (buttons, toggles and scroll bars keep working), or from the
grip (`DashboardGrid.Handle="Move"`); the corner (`Handle="Resize"`) resizes. During a drag the panel holds the
mouse capture, draws a dashed outline of the target (`OnRender`), auto-scrolls the page near its edges and cancels on
Esc or lost capture. On release it calls `MoveTileCommand` or `ResizeTileCommand`; the bound order and sizes then
match the preview, so nothing jumps. Each card's right-click menu runs the same resize commands one step at a time.

Pages that scroll at the window's right edge use `ScrollViewer.Window`: a 24 px bar laid over the page's right
margin whose right 6 px stay clear of the window's resize border (`ResizeBorderThickness`). `ScrollBarHover` widens
its thumb from 8 to 14 px while the pointer is on the bar and narrows it again when the wheel is used.

## Health

`HealthMonitor` (Core, unit-tested) keeps the last 60 readings of each input it needs: the selected GPU's temperature,
hot spot, memory junction, driver slowdown temperature, NVML clock event reasons and fan; the CPU temperature and fan
(the board fans `PcFans` classifies as CPU/AIO/radiator); memory load and commit charge; the fullest volume; drive
wear, spare and temperature. `EvaluateGpu`, `EvaluateCpu`, `EvaluateMemory` (load, commit charge, module speed for
information) and `EvaluateStorage` (space, wear, drive temperature) turn them into a `HealthReport` of `HealthCheck`s:
any Problem makes the status *Needs attention*, any Notice or unreadable check *Good*, otherwise *Excellent*.
Temperature levels follow the user's alert rules (as on the Overview cards). Thermal slowdown counts from 25 % of the
minute (a problem from 75 %); hardware slowdown or power brake from 5 %; power-limit slowdowns are normal and ignored.

`SystemHealthViewModel` (one per app, `PageContext.Health`) is fed every frame by the shell, also while the window is
hidden, and updates its `HealthReportViewModel`s in place. The Graphics, Processor, Memory and Storage pages show
their part with the `HealthCard` template; the Overview's `health` dashboard card (`HealthPanelViewModel`, 6 × 2 by
default, placed after the summary cards; older layouts get it there through `DashboardCatalog.Normalize`) shows all
four.

## Drive and internet speed tests

Both engines are in Core (`Benchmarks/`) and unit-tested; the view models reach them through `IDiskBenchmarkService`
and `ISpeedTestService` (`PageContext.Tools`), so tests swap in fakes.

- `DiskBenchmark` writes a temporary file (256 MB, 1 GB or 4 GB) in the chosen drive's test folder (the temp folder on
  the system drive, `X:\Coreloom benchmark` elsewhere), opened with `FILE_FLAG_NO_BUFFERING` (so the drive is measured,
  not the file cache) and `DeleteOnClose` (so it disappears even if the app is closed mid-run). It checks free space
  first, writes the file once, then runs CrystalDiskMark's usual tests for up to 4 s each with async
  `RandomAccess` I/O on 4 KiB-aligned pinned buffers: sequential 1 MiB with 8 requests in flight (at most two passes,
  to limit wear), random 4 KiB with 32 and with 1. `SpeedRating` colors results by test type (NVMe-class green,
  SATA-SSD-class blue, hard-drive-class orange or red) on a square-root gauge scale.
- `InternetSpeedTest` uses Cloudflare's speed test endpoints (`/meta`, `/__down?bytes=`, `/__up`): 12 latency
  samples after a warm-up (median and jitter, minus the server's own time from `Server-Timing`), then 10 s of
  download and 10 s of upload over six HTTP/1.1 connections, counting bytes as they arrive or are sent and leaving
  out the first 20 % while connections ramp up. The live reading is the last second.

## Benchmarking (1.5.0)

The engines are in Core (`Benchmarks/CpuBenchmark.cs`, `StressTest.cs`, `BenchmarkResults.cs`, `BenchmarkTuning.cs`,
`GpuTests.cs`) and Hardware (`Gpu/Direct3D.cs`, `Gpu/GpuBenchmark.cs`); the page reaches them through
`IHardwareBenchmarkService` (`PageContext.Tools.Benchmarks`), whose portable default runs the CPU parts and has no
GPU (tests swap in fakes), and whose Windows implementation (`App/Services/BenchmarkService.cs`) adds Direct3D and the
results file.

- **CPU benchmark.** Eight `CpuTest`s, each with a deterministic `CpuWorker` per thread (its own data from a seeded
  xorshift generator, so every PC does the same work): Deflate compression and decompression of 1 MB of generated
  text, tokenizing and counting the words of 1 MB in an open-addressing hash table plus phrase searches, SHA-256 and
  AES-GCM over 1 MB, Dijkstra on a 256 × 256 weighted grid, a double-precision ray tracer (8 spheres, a floor, shadows,
  three bounces) at 320 × 180, a 384 × 384 FP32 matrix multiply with `Vector<T>` (four rows of B per pass), a
  13-tap separable Gaussian blur of a 1280 × 720 float image with `Vector<T>`, and an N-body step of 1,024 bodies in
  FP64 (reset each run). `CpuBenchmark.Measure` runs a test on N dedicated threads that warm up, meet at a `Barrier`
  and then count iterations for a fixed time; single-core runs at normal priority on one thread, multi-core at below
  normal on one thread per logical processor. A test's score is its rate ÷ its reference × 1,000; the single- and
  multi-core scores are geometric means. The references are the single-thread rates of the 2.8 GHz Xeon core Coreloom
  is developed on (so that core scores 1,000 per test); a GitHub Windows runner's Ice Lake core scores about 1,700.
  Memory bandwidth (every thread copying its own 8 MB back and forth) and latency (a dependent random walk through 64 MB,
  a single Sattolo cycle) are measured for the details only.
- **GPU benchmark.** `Direct3D` is a minimal Direct3D 11 wrapper called through the COM function tables with function
  pointers (no wrapper library): DXGI adapter listing (`EnumAdapters1`/`GetDesc1`, software adapters left out),
  `D3D11CreateDevice` on the chosen adapter (feature level 11.1 or 11.0, single-threaded), HLSL compiled at run time with
  Windows' `d3dcompiler_47.dll`, structured buffers with UAVs, an off-screen RGBA8 render target, constant buffers, an
  event query to wait for the GPU, and read-backs through staging resources. The workloads: *Lighting* (a full-screen
  pixel shader, a wave surface lit by 64 moving lights, 2560 × 1440), *Ray marching* (a signed-distance scene of six
  sphere/box blends with soft shadows and ambient occlusion, up to 96 steps, 1920 × 1080), *Compute* (a million threads
  of four dependent FP32 multiply-add chains, 256 FLOP per loop, 256 loops), *Memory bandwidth* (a 128 MB uint4 copy)
  and *Physics* (an N-body step of 32,768 bodies with 64-body groupshared tiles). Each is batched to about 30 ms per
  wait (so no submission runs long), warmed up, then timed for 3 s. A GPU test scores 10,000 points at its reference
  rate (`BenchmarkScale.Gpu`, since 1.5.1; 1,000 in 1.5.0), so high-end cards score in the hundreds of thousands like
  Geekbench's OpenCL scores. References are estimates for a ~2.5 TFLOPS, ~110 GB/s card, worked out from each
  shader's instruction count, not measured on such a card. Every workload's
  answer (a checksum of the frame or the buffer) is the same on every run, which the stress test relies on. Nothing is
  presented on screen and no game is touched.
- **Results.** `BenchmarkResult` holds the kind, score and parts, every test's rate and points, the readings during
  the run (`ReadingRecorder`: lowest, average and highest per sensor, from the telemetry engine's latest frame each
  second), the tuning notes, the PC (`BenchmarkSystem`) and, for stress tests, the loops, errors and verdict.
  Each result records its scale (`PointsAtReference`); `BenchmarkScale.Upgrade` multiplies the points of GPU results
  saved by 1.5.0 (no scale recorded) by ten as they're loaded, rates untouched. The page's Processor and Graphics card
  cards show the latest result of their kind; the Best badge is only in the results list.
  `BenchmarkHistory` keeps them newest first, picks each kind's best (highest score, earliest on a tie; stress tests
  are never best) and trims to 200 while keeping the bests; `BenchmarkStore` saves `benchmarks.json` in the settings
  folder atomically and keeps an unreadable file as `.bad`.
- **Tuning notes** (`BenchmarkTuning`) only interpret readings: the fastest core clock, the average % Processor
  Performance as boost, PBO from `AmdTuning.Assess` over the run's package power (PPT when the SMU reports it) against
  AMD's stock limit, peak power, core voltage, the lowest % Performance Limit (held back), the hottest reading; for the
  graphics card its peak core and memory clocks against NVML's rated maximums, the power limit against the default
  (raised, default or lowered, in percent), peak power, voltage, the NVML clock-limit reasons seen, and the hottest
  core and hot-spot readings.
- **Stress test.** `IStressLoad` loads work flat out and check answers: `CpuStressLoad` alternates the matrix and ray
  tracing workers on every logical processor and compares each answer with the one worked out before the start;
  `GpuStressLoad` alternates batches of ray-marched frames and N-body steps on its own thread and re-checks both
  answers every 5 s; a driver reset ends it. The page samples every second: `StressLoops` turns the work count into
  10-second loops (5 s for runs under five minutes), `StressGuard` stops at the processor at 100 °C or the graphics
  core at 95 °C for 5 s, and the first calculation error stops the run. `StressScoring` judges it like 3DMark: stability
  is the slowest loop over the fastest, and it passes only when it ran to the end with no errors, two or more loops and
  97 % or more.

## Devices

`DevicesViewModel` (the *Devices* page, below Storage) reaches Windows through `IDeviceService` (`PageContext.Tools`;
`UnsupportedDeviceService` elsewhere, fakes in tests). It refreshes Bluetooth every 5 s and wired devices every 15 s
while the page is open (driven by the frames it receives), and right away when the service raises `Changed`
(marshalled to the UI thread, coalesced over 350 ms). Cards are updated in place and reordered with moves, so nothing
flickers or replays its animation. Core holds the testable parts: `DeviceKinds` (type from the Bluetooth Class of
Device, the LE GAP Appearance or the name; labels, icons, groups), `BluetoothDeviceList.Merge` (one card per container,
so dual-mode devices show once; connected first), `WiredDevices.Build` and `BatteryLevels`.

The app targets `net10.0-windows10.0.19041.0` for the Windows SDK projection; `Microsoft.Windows.SDK.NET.dll` is kept
out of ReadyToRun to keep downloads small. `WindowsDeviceService`:

- **Bluetooth devices**: `DeviceInformation.FindAllAsync` with `BluetoothDevice`/`BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)`,
  then one cached `BluetoothDevice`/`BluetoothLEDevice` per device for the name, `ConnectionStatus` (and its
  `ConnectionStatusChanged` event), `ClassOfDevice` or `Appearance`. The container and battery come from the device tree:
  Bluetooth device nodes carry the address in their instance id, and Windows records the battery of headsets and other
  reporting devices in property `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`; LE devices without it are read from the GATT
  Battery Service (at most every 2 minutes). `BluetoothGetDeviceInfo` gives Classic devices' last-used time.
- **Connect**: for Classic devices the Bluetooth audio drivers' kernel-streaming filters are found (KSCATEGORY_AUDIO
  interfaces under BTHENUM/BTHHFENUM whose path has the address or whose node shares the container) and sent
  `KSPROPERTY_ONESHOT_RECONNECT` (KSPROPSETID_BtAudio), the request behind Windows' own Connect button; otherwise the
  device is paged (uncached SDP query). LE devices get a `GattSession` with `MaintainConnection` and an uncached GATT
  query. Either way the service waits up to 8–15 s for `ConnectionStatus` to change.
- **Disconnect**: `KSPROPERTY_ONESHOT_DISCONNECT` for audio, else `IOCTL_BTH_DISCONNECT_DEVICE` on the radio.
- **Adapter**: `Radio.GetRadiosAsync`/`SetStateAsync` and `StateChanged`; looked up again every 30 s while none is found.
- **Wired devices**: every present node from `CM_Get_Device_ID_List`, with container, class, names, parent, problem
  code and `DN_REMOVABLE` (nodes inside the PC are skipped after reading their container). `WiredDevices.Build` keeps
  containers other than the PC's own that have a USB, HID, display, SCSI or PCI node and no Bluetooth node, names them
  from the USB product string or the most telling readable node, and leaves out hubs, USB host controllers and PCIe
  bridges on their own. "Controller" in a name only makes a game controller when the name or the device tree says so
  (an Xbox driver, a HID game controller); other HID-only devices are *Accessory*, lights go under *Lighting*.
- **Layout**: Bluetooth cards sit in an `AdaptiveGrid` and wired groups in `StackedColumns`, both with 270–330 px
  columns, so the two sections share one grid; the column math (`CardColumns.Fit`) and the stacking into the shortest
  column (`CardColumns.Stack`) live in Core and are unit-tested.
- **Eject**: `CM_Request_Device_EjectW` on the removable node with a veto buffer (so Windows shows no dialog); vetoes
  become "an app is using it".

Struct sizes are checked against the Windows SDK (BLUETOOTH_DEVICE_INFO 560 bytes, KSPROPERTY 24, DEVPROPKEY 20) before
use (`DeviceNative.LayoutIsValid`). Events log under "Devices".

## Drivers (1.8.6, Windows)

`DriversViewModel` (ViewModels) over `IDriverService` (`WindowsDriverService` in the app).

- **Installed drivers.** `DeviceNative.InstalledDrivers` reads every present device node (configuration manager:
  `CM_Get_Device_ID_List` with `CM_GETIDLIST_FILTER_PRESENT`, then `CM_Get_DevNode_Property`) for `DEVPKEY_Device_DriverVersion`
  (no version, no driver: skipped), `DriverDate` (FILETIME), `DriverProvider`, `DriverInfPath`, the setup class,
  `HardwareIds` and the problem code. `DriverCatalog` (Core, unit-tested) maps setup classes to groups with labels and
  icons, leaves out endpoints and copies (`AudioEndpoint`, `Volume`, `PrintQueue`…), counts alike devices on one line,
  and treats Microsoft's and the `(Standard …)` providers as Windows' own (hidden until *Show Windows' own drivers*,
  except graphics and devices with a problem). `NvidiaVersion` turns Windows' version into NVIDIA's (the last five
  digits of the third and fourth parts: 32.0.15.8157 is 581.57).
- **Updates.** `CheckAsync` gathers three sources: the DirectX End-User Runtime's 2010 files in System32
  (`DirectXRuntime`: D3DX 9–11, D3DCompiler_43, XInput 1.3, XAudio 2.7); for an NVIDIA card, NVIDIA's public lookup
  (`NvidiaDrivers`: the product list `lookupValueSearch.aspx?TypeID=3` maps the card's name to its family and series ids,
  then `AjaxDriverService.php?func=DriverManualLookup&psid=…&pfid=…&osID=57&isWHQL=1&dch=1` answers the newest Game
  Ready driver, whose URL-encoded fields are read), offered when newer than the installed one; and the Windows Update
  Agent (`Microsoft.Update.Session` by late-bound COM, `Search("IsInstalled=0 and Type='Driver' and IsHidden=0")`),
  each offer matched to its device by `DriverHardwareID`, else by model name. NVIDIA's offer replaces Windows Update's
  for the card. What couldn't be checked is said plainly.
- **Installing.** Only picked updates, graphics last (the screen blanks). Windows Update: `UpdateColl` with the offer from
  the last search, `CreateUpdateDownloader().Download()`, `CreateUpdateInstaller().Install()`, result 2/3 is success
  (`RebootRequired` says when to restart). NVIDIA: the package downloaded to *Drivers* in the app's local folder and run
  with `-s -noreboot` (exit 0 installed, 1 or 3010 installed with a restart to come). DirectX: Microsoft's
  `dxwebsetup.exe /Q`. Coreloom runs elevated, so none of them asks again; the download is deleted afterwards. *Open the
  NVIDIA app* starts the NVIDIA app (or GeForce Experience) as the signed-in user (`ShellLaunch`), else NVIDIA's driver
  pages.

## Applications (1.8.6, Windows)

`ApplicationsViewModel` over `IAppService` (`WindowsAppService`) and `IOptimizeService`'s startup entries.

- **Apps.** The Uninstall keys under HKLM (64- and 32-bit views) and HKCU, judged by `InstalledApps.FromUninstallKey`
  (Core, unit-tested) as Settings › Apps does: a name and an uninstaller, not a `SystemComponent`, not an update
  (`ReleaseType`, `ParentKeyName`); Windows Installer products uninstall with `MsiExec.exe /X{product code}`. Store apps
  are this account's packages (`PackageManager.FindPackagesForUser("")`) that aren't frameworks, resources, bundles or
  system packages and have an app list entry, with their logo (the scale-qualified file). `Dedupe` keeps one line per
  name and version.
- **Sizes and pictures.** `EstimatedSize` (KB) when the installer gave one; otherwise the folder is measured on a
  background thread (12 s in all, never a drive, Windows, Program Files or a profile folder itself). Pictures come from
  `DisplayIcon` (the icon extracted once to *AppIcons*), or the Store logo.
- **Startup.** `InstalledApps.ForStartup` gives each Run-key or Startup-folder entry to the app whose folder holds its
  program, else the app with its name; entries no app claims are listed under *Startup* alone. The switch is
  `SetStartupEnabled` (StartupApproved, as Task Manager).
- **Uninstalling.** Asked first on the row. The app's own command line (`SplitCommand`: a quoted program, else up to
  ".exe") is started and waited for; many uninstallers hand over to a copy of themselves, so Coreloom then watches the
  Uninstall key (for up to ten minutes, stopping three seconds after no uninstaller-like process is left) and reports
  *Uninstalled* only when it's gone. Store apps: `PackageManager.RemovePackageAsync`.
- **Checks.** PageShots (on a real Windows runner) writes `drivers-check.txt` and `apps-check.txt` with what the two
  readers found there, and `clip-check.txt` with any icon button an ancestor cuts off.

## Smart Optimize

`OptimizeViewModel` (the *Smart Optimize* page, above Performance History) runs Smart Scan through four parts, each
also a card of its own (laid out by `StackedColumns` with `InOrder` and `FillColumns`, so each card is as tall as its
content, and only *Speed up*, marked `CanFill`, grows to line the column bottoms up): `CleanupViewModel`, `ProtectionViewModel`, `MemoryOptimizeViewModel` and `SpeedUpViewModel`.
Everything Windows-specific is behind `IOptimizeService`; the app's `WindowsOptimizeService` implements it and the
default `UnsupportedOptimizeService` makes the page explain itself where it can't work.

- **Cleanup.** `WindowsJunk.Categories` lists the folders (Core); `JunkCleaner` measures and deletes. It never follows
  reparse points (a junction could lead anywhere), checks every file is under its root, keeps temp files younger than
  24 hours and Windows Update downloads younger than 10 days, skips read-only and in-use files, and removes only empty
  folders that are old enough. Shader caches, the thumbnail cache, Update downloads and the Recycle Bin are off by
  default and say why. The Recycle Bin goes through `SHQueryRecycleBin`/`SHEmptyRecycleBin`.
- **Protection.** Microsoft Defender's own tools: `Get-MpComputerStatus`, `Get-MpThreat` and Security Center's
  antivirus list through a PowerShell script (`DefenderScripts.Status`, run with `-EncodedCommand`, UTF-8 JSON parsed
  by `DefenderScripts.ParseStatus`), `MpCmdRun -Scan -ScanType 1` for a quick scan (cancelled with `-Scan -Cancel`),
  `MpCmdRun -SignatureUpdate`, and `Remove-MpThreat`. When another antivirus is in charge it is named and Defender's
  actions are disabled.
- **Memory.** `K32EmptyWorkingSet` on every process it may open except the foreground app, Coreloom and Windows' core
  processes; optionally the standby list is purged (`NtSetSystemInformation`, `SeProfileSingleProcessPrivilege`).
  The result is available memory after a short settle minus before. Since 1.4.6 each process is a `MemoryTrimEntry`
  (Core, `MemoryTrim`): trimmed (working set before and after from `K32GetProcessMemoryInfo`, and what was
  reclaimed), skipped (with why, decided before the process is opened) or failed (the Windows error in words); nothing
  is ever ended, so "ended" is always 0. Every entry is logged as `Memory: …` under *Optimize*, with a summary line;
  the memory card lists them with a trimmed/skipped/failed filter and *Open logs*.
- **Logs (1.4.6).** `LogFile` (Core) reads Coreloom's rolling log files (shared read, newest 20,000 lines) back into
  `LogRecord`s; `LogViewerViewModel` (*Settings › Logs*) filters by text, lowest level and category, shows the newest
  1,500, and copies or opens the folder. `PageContext.OpenLogs` lets a page open it pre-filtered.
- **Speed.** Startup apps from the Run keys (user, machine, 32-bit) and both Startup folders, switched off and on with
  the same `StartupApproved` values Task Manager writes (`StartupApproved`, Core). Maintenance runs
  `DnsFlushResolverCache` and `defrag.exe /C /O /H`.

## In-game overlay

Settings live in `Overlay` (`OverlaySettings`: on/off, hotkey as a virtual-key code with modifiers, shown items from
`OverlayCatalog`, position, layout, text and background look). `OverlayViewModel` (`PageContext.Overlay`) groups the
shown readings into lines (FPS, GPU, CPU, RAM), leaves out what the PC doesn't report, formats them with the usual
`MetricViewModel`s and tints them at warning levels. It is fed every frame by the shell and ticked twice a second by
the app for frame rates. `OverlaySettingsViewModel` is the overlay's settings card, on the Gaming page since 1.9.6 (the
Graphics page before; `GamingViewModel.OverlaySettings`, views `OverlaySettingsCard` in both apps); its preview renders
the same `OverlayContent` template as the overlay window.

In the app, `OverlayService` owns the pieces:

- `OverlayWindow`: a topmost, layered, transparent window with `WS_EX_TRANSPARENT` (clicks pass through),
  `WS_EX_NOACTIVATE` and `WS_EX_TOOLWINDOW` (no focus, no taskbar or Alt+Tab). Every tick it is placed on the monitor
  of the foreground window (`MonitorFromWindow`, per-monitor DPI for the margin) and re-asserted topmost every 2 s.
  Since 1.8.3 it (and the graph's `LayeredSurface`) asks DWM for no border, no round corners and no non-client drawing
  (`NativeWindow.MakeFrameless`), and `ThemeService.Apply` leaves it and the splash out when it gives Coreloom's windows
  the dark title bar and round corners: asking for round corners on the overlay made Windows 11 draw its grey border
  around it (GitHub's Windows Server runners draw no such borders, so the page shots' on-screen picture of the overlay
  can't show the difference).
- On a Mac, the readings window (`Overlay/OverlayWindow`, an Avalonia window at the status-window level, click-through
  and shadowless) holds the readings at its top left on a `Canvas`. `MacOverlayService.Place` places the readings with
  `OverlayPlacements.Locate` from their own size and sizes the window itself: exactly the readings while they're being
  moved; otherwise at least their size in 64-point steps, growing only while the window is shown, set with
  `setFrame:display:` in one step, with the content layer's gravity at the top left. So turning readings on and off
  redraws them without resizing the window (before 1.8.3 it sized to its content, and macOS showed the last picture
  stretched or squeezed while the resized window caught up).
- `EtwFrameRateSource`: a real-time ETW session ("Coreloom-FrameRate", performance-counter timestamps, one set of
  buffers, 100 ms flush) with the Microsoft-Windows-DXGI (Present start, events 42 and 55) and Microsoft-Windows-D3D9
  (event 1) providers. Since 1.9.5 each provider is enabled for those events only (`PresentEvents`, Core): any- and
  all-keyword masks of the analytic channel's "Events" keyword (0x8000000000000002), `EVENT_ENABLE_PROPERTY_IGNORE_KEYWORD_0`
  and an `EVENT_FILTER_TYPE_EVENT_ID` filter (falling back to keywords alone where Windows has no event-id filters). Up
  to 1.9.4 they were enabled with every keyword, so the runtimes inside the game also wrote their Objects,
  JournalEntries and logging events, on the game's threads, every frame. A background thread runs `ProcessTrace`; the callback hands each present's process id and
  timestamp to `FrameRateTracker` (Core, unit-tested), which keeps 4096 frames per process and gives FPS over the
  second up to the latest frame, the average frame time and the 1% low over ten seconds. It is shared with the
  Gaming page and runs only while someone holds a lease (`Acquire`/`Release` by owner: the overlay while it is on and
  shows a frame-rate item, the Gaming page while it is open and a library game runs); a stale session of the same
  name is stopped first. Struct layouts are
  checked against the Windows SDK sizes before starting (`EtwNative.LayoutIsValid`).
- `GlobalHotkey`: since 1.9.5 raw input (a message-only `STATIC` window on its own thread, registered for the keyboard
  with `RIDEV_INPUTSINK`; `WM_INPUT` is read in the thread's message loop and dispatched so Windows frees it), with the
  `WH_KEYBOARD_LL` hook of 1.4.x–1.9.4 only as a fallback where raw input can't be registered. Raw input gets a copy of
  each key press after it went to the game, so nothing sits in the keyboard's path. It never swallows keys (unlike
  `RegisterHotKey`), ignores auto-repeat, matches modifiers exactly, pauses while the settings card captures a new
  hotkey, and is only installed once the overlay has been turned on (`OverlaySettings.ActiveHotkey`).

The foreground process comes from `GetForegroundWindow`; Coreloom itself shows no frame rate.

Since 1.4.1 the overlay is a squircle of smoked glass (no outline since 1.4.3), the FPS value is the headline, and the
FPS line carries the frame-time graph (`OverlayCatalog.FrameGraph`, offered once to existing setups through
`OverlaySettings.Revision`). Up to 1.4.4 it also carried a green mark with the frame limit while
`GamingSettings.ActiveFrameCap(program)` was above zero for the foreground program; 1.4.5 removed it (the limit is still
the graph's dashed target line, from the same value). The text shadow is set on the text only. Since 1.9.6 the stacked
graph spans the line's grid into a last `*` column with `MinWidth` = `GraphWidth` instead of a fixed `Width`: the
overlay's vertical StackPanel arranges every line at the widest line's width, so the graph grows with it. The live
layer (`FrameGraphLayer`) and the in-game picture (`InGameRenderer`) both take the element's actual size, so they follow.

**The frame-time graph (1.4.3).** `FrameGraphModel` (Core, unit-tested) reads `IFrameTimeFeed` (over
`FrameRateTracker.RecentFrameTimes`, which also gives how long ago the newest frame was shown) and places each frame at
the moment it was shown across one second, the graph trailing real time by a delay that follows the lateness of ETW's
50 ms batches (rising at once, easing back), with an eased scale; `FrameGraphRaster` (Core, unit-tested) draws it into
premultiplied BGRA pixels with its own anti-aliasing: baseline (a clearer flat line, `IdleAlpha`, while there are no
frames, so the graph's place always shows), fading fill, line (per-pixel maximum coverage so joins
don't double), stutter marks (over 1.6× the median, red over 2.5×) and the dashed limiter target. The overlay window is
drawn by WPF in software (`RenderMode.SoftwareOnly`, so it never queues work on the graphics card), and a software WPF
target isn't vsync-paced: WPF schedules its frames with a 10 ms `DispatcherTimer`, which fires on the 15.6 ms system
tick, so a graph drawn by WPF stepped at ≤ 64 uneven frames a second. So in the overlay the `FrameGraph` element only
holds the place, and `FrameGraphLayer` draws the graph from its own below-normal thread into a `LayeredSurface`
(Hardware/Native: a click-through per-pixel-alpha popup owned by the overlay window, placed by the UI thread with
`UpdateLayeredWindow` giving position and size, filled from the drawing thread with `UpdateLayeredWindow` naming the
position and size it already has, which never waits on the UI thread; an update that leaves them out is accepted but
shows nothing, which is why 1.4.3 and 1.4.4 showed no graph, found by `OverlayVisibilityTests` reading the screen on
the Windows runner), woken by a `PreciseTimer` (a `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` waitable timer; where its short waits keep waking
late on average, as on one CI runner, it holds `timeBeginPeriod(1)` while doing short waits) at
`FrameGraphModel.RedrawRate` (an even fraction of the display's refresh at most 60 times a second since 1.9.5: 60 on
120 and 240 Hz, 48 on 144 Hz; up to 144 before) while frames come in and 4 times a second otherwise. The settings preview (not `FrameGraph.IsLive`) draws the same pixels into a
`WriteableBitmap`, with a still sample trace.

**Where it sits and how big it is (1.4.7).** `OverlaySettings` keeps the place as one of nine anchors (`Center` added)
plus `OffsetX`/`OffsetY` in pixels at 100 % scaling, optionally one `OverlayPlacement` per game program
(`PerGamePosition`, `GamePlacements`, newest per program, at most 200), and the size as `Size` (Compact 0.85, Standard
1, Expanded 1.25, or `Custom` with `Scale` 50–250 %) with `AutoScale` following the monitor's height (1080 DIP = 100 %,
0.85–1.35, `OverlayPlacements.ScreenScale`) and `GroupSizes` for one line at a time (S/M/L). `OverlayPlacements`
(Core, unit-tested) locates the window from anchor, margin and offset, clamped to the monitor's work area, and turns a
drop point back into the nearest anchor (by thirds) plus the offset (`FromDrop`). `OverlayViewModel.Factor` is the size
× the screen scale; every font size, graph size, spacing and the corner radius derive from it, and each line's group
multiplies its own. *Move on screen* (or Shift + the hotkey, `GlobalHotkey`'s second action) sets `IsMoving`: the
window drops `WS_EX_TRANSPARENT`, shows a dashed outline, a resize grip (a `Thumb` working from screen deltas over the
DPI so it doesn't feed back on itself), the S/M/L button per line and *Done*; `DragMove` moves it and `SaveAdjusted`
stores where it was dropped, for the game last in front when per-game places are on. Leaving move mode stores a resized
scale as `Custom`.

**Staying out of the game's way (1.4.3).** Besides the software-drawn window and the graph thread: `OverlayService`
claims the top again only when a visible topmost window of another program overlaps the overlay (`GetWindow`
`GW_HWNDPREV` walk) rather than every 2 s, and while the overlay is up and another program is in front it sets
Coreloom's priority class to below normal (back to normal when Coreloom is in front or the overlay is off). The ETW
consumer thread runs below normal.

**Not fighting games (1.9.5).** Up to 1.9.4 the overlay claimed the top at every half-second tick it found itself
covered, so a game that keeps its window on top (most exclusive-fullscreen games, some borderless ones) and the overlay
took turns twice a second, which costs frames, flickers and can throw a game out of fullscreen or crash it.
`TopmostGuard` (Core, unit-tested) allows two claims per covering window within a minute, then the overlay stays under
that window until another comes to the front (`Reset` on a foreground change). While the program in front is in
exclusive fullscreen (`SHQueryUserNotificationState` = `QUNS_RUNNING_D3D_FULL_SCREEN`) the overlay is hidden (and
isn't shown by `Apply` either) unless `OverlaySettings.ShowOverExclusiveFullscreen` is on; it shows again when that
game isn't in front. `Tick` catches its own failures, and while Coreloom's window is hidden an unhandled UI exception
no longer opens a message box over whatever is in front: the note waits as a toast for when the window opens.

**Real FPS and input latency (1.9.5).** `OverlayCatalog.RealFps` ("fps-real") and `InputLatency` ("input-latency"),
on the FPS line, off by default, Windows only (not offered to the phone). They come from Intel PresentMon 2.6.0's
console program, shipped unchanged as `PresentMon\PresentMon.exe` (MIT, signed by Intel; `third_party/PresentMon`)
and checked by the build. `PresentMonSource` (App) runs it while an owner holds it (the overlay while one of the two is
shown), for the program in front once it has been there a second (`Follow`), with `--process_id … --output_stdout
--no_console_stats --no_track_gpu --track_frame_type --track_pc_latency --session_name Coreloom-PresentMon
--stop_existing_session --terminate_on_proc_exit`, at below-normal priority, in a job object that ends it with Coreloom;
stopping it also stops its trace session by name (as does Coreloom's start, for one left behind). PresentMon writes a
row only once it knows when the frame reached the screen; a PC without display events (GitHub's Windows virtual
machines) gets none, so when no row came 4 s after the start while Coreloom's own frame counter (which runs with these
readings too) saw the game draw, it is started again with `--no_track_display` for the rest of Coreloom's run: frames as
presented, no time on screen, PC Latency or input-to-photon latency. `PresentMonCsv`
(Core) reads its rows by column name ("NA" is missing); `FrameInsightTracker` sums the last second on PresentMon's own
clock: frames shown (`MsBetweenDisplayChange`), frames the game rendered (`MsBetweenSimulationStart`, which only the
game's own frames carry when it has NVIDIA's PC Latency markers, i.e. every DLSS Frame Generation game; else the frame
types XeSS-FG, FSR FG and AFMF report; else every present), the frame-generation factor (shown ÷ rendered ≥ 1.4,
rounded), PC Latency over two seconds and input-to-photon latency over the inputs of five seconds. Readings older than
2.5 s are dropped. The overlay shows "72 real · 2× FG" and "36 ms lag" (amber from 60 ms, red from 100 ms).

**Drawn inside the game (1.9.6; experimental and off since 1.9.7).** Games crashed or didn't open with it in 1.9.6
(reported the same day), so 1.9.7 turns `OverlaySettings.DrawInsideGames` off by default and once for everyone
(revision 2), `InGameDrawer` judges and loads only after the game process has run `SettleTime` (60 s), and a game that
closes unexpectedly with the overlay inside turns the switch off altogether (`OverlayService.RememberCrash`). The rest of
this section describes the mechanism as it is when the switch is on. A window over a game makes DWM compose the game instead of showing its frames
directly (independent flip), which was the 7–9 FPS users saw. Since 1.9.6 the overlay is drawn into the game's own
frames by Coreloom's overlay DLL, `native/overlay/overlay.cpp` (C++17, MinHook vendored under
`native/overlay/minhook`, built by `build/overlay/build-overlay.ps1` with MSVC `/MT` into
`artifacts/overlay/CoreloomOverlay64.dll` and copied next to `Coreloom.exe`; it imports only kernel32 and user32 plus
d3dcompiler_47 loaded at run time). `InGameOverlay.Judge` (Core, unit-tested) decides per program: drawing inside
games off → `TurnedOff`; on the own-window list → `WindowOnly`; not under a game store's folder or a library game's
folder (broad custom folders excluded) → `NotAGame`; an anti-cheat module, a marker file beside it (EasyAntiCheat,
BattlEye, `start_protected_game.exe`, vgk/vgc, FACEIT, XIGNCODE, GameGuard, EA AC, PunkBuster, mhyprot, ACE…) or an
anti-cheat name → `AntiCheat`; 32-bit (`IsWow64Process2`) → `ThirtyTwoBit`; no `dxgi.dll` with `d3d11.dll` or
`d3d12.dll` loaded → `NotDirectX`; else `Inside`. `InGameDrawer` (App) then creates the shared memory
`Local\CoreloomOverlay.<pid>` (128-byte header: magic "CLOV", version, a sequence lock that is odd while Coreloom
writes, visible, size, anchor and offset; the DLL writes back its state, API, frame size and format, frames drawn,
error, version and a `GetTickCount` heartbeat; premultiplied BGRA after it; SDDL lets a low-integrity game write) and
loads a content-hashed copy of the DLL from `%LOCALAPPDATA%\Coreloom\Overlay` (so an update can replace Coreloom's
own file) with `SetWindowsHookEx(WH_GETMESSAGE)` on the game's window thread, else `CreateRemoteThread(LoadLibraryW)`,
off the UI thread. The DLL is idle unless that memory exists (Coreloom loading it is a no-op), pins itself, and hooks
DXGI `Present`/`Present1`/`ResizeBuffers(1)` (addresses from throwaway WARP flip and bitblt swap chains, and in a
Direct3D 12 game a flip swap chain on a throwaway queue) and `ID3D12CommandQueue::ExecuteCommandLists` (to learn the
game's direct queue). Before each present it copies a new picture under the sequence lock and draws one textured quad:
Direct3D 11 inside its own `ID3DDeviceContextState` (`SwapDeviceContextState`, so the game's state comes back whole),
Direct3D 12 with its own allocators, list, fence, upload buffer and pipelines on the game's queue; sRGB and HDR
(scRGB ×2.5) frames get linearized pixels; everything behind SEH, and the first fault turns drawing off in that game
for good (state 3). The Direct3D 12 queue is the last direct queue the presenting thread (else any thread) executed
on; a game whose presents switch queues more than three times in two seconds (frame generation presenting from its
own queue, say) stops being drawn in (error 0xC0DE0014) rather than rebuilding everything per frame. `OverlayService.DrawInside` asks the drawer each tick: while it reports drawing (state 2 with a
fresh heartbeat) the overlay window is hidden (also over exclusive fullscreen); while it starts, or when the game
doesn't qualify, the window does the job. `InGameRenderer` draws the overlay off screen (`RenderTargetBitmap` of the
same `OverlayContent` template) twice a second at the game's frame scale, and the drawer's below-normal thread blends
the frame-time graph (`FrameGraphRaster`) into it at up to 60 Hz and writes it with its place in the frame
(`OverlayPlacements.Locate` in frame pixels). A game that exits with a crash code (`InGameOverlay.IsCrash`) after the
DLL drew in it is added to `OverlaySettings.WindowOnlyGames`. The card on the Gaming page says which way the game in
front gets (`InGameOverlay.Describe`). The page-shot run's overlay check injects into `tools/Coreloom.FrameProbe`
(Direct3D 11 and, with `--d3d12`, Direct3D 12 on WARP) copied under a `steamapps\common` folder and saves screen
pictures of it.

**Real FPS from the game's own markers (1.9.6).** 1.9.5 took real FPS from PresentMon only, which can miss DLSS Frame
Generation's out-of-band presents; the overlay then fell back to FPS, so both read the same. Now
`EtwFrameRateSource` also enables NVIDIA's PC Latency TraceLogging provider (0D216F06-82A6-4D49-BC4F-8F38AE56EFAB) at
verbose level while Real FPS or input latency is shown, recognises its events by the TraceLogging event name in the
schema extended data (`ReflexMarkers.IsMarkerEvent`), and counts each `SIMULATION_START` (marker 0) as one frame the
game rendered, per process (`GetRendered`). `RealFrameRate.From` (Core, unit-tested) prefers those markers, then
PresentMon's frame types (FSR, XeSS, AFMF), then FPS, with the factor shown ÷ rendered (≥ 1.4, rounded, 2–8). The FPS
count itself now follows only each process's busiest swap chain over a second (the swap-chain pointer from the
present event's user data), so a game's extra swap chains (a launcher overlay, a video) don't inflate it. Every 15 s
while Real FPS shows, the log has what each source saw.

**One frame per frame, and no Real FPS (1.9.8).** Jerry saw *208* where the game (and ReShade's own counter) showed
*104*. The counter counted every DXGI present start, and two kinds of present aren't frames: a `DXGI_PRESENT_TEST`
present (flag 0x1 in the start event's second field, after the swap-chain pointer), which only asks whether the window
can be shown and which some engines make before every frame; and a present that starts while another one is still
running on the same thread (a layer such as ReShade or an interop runtime handing the frame on, Direct3D 9 calling into
DXGI, DXGI's multiplane-overlay path). PresentMon leaves both out. `PresentEvents` now also asks for the stops (DXGI 43
and 56, Direct3D 9 2), and `PresentCalls` (Core, unit-tested) keeps each thread's present depth: a start counts only at
depth 0 and when it isn't a test present; a call running over 250 ms lost its stop; if no stop has arrived after 120
starts, every non-test start counts again. Every 15 s while frames are counted the log says the game's FPS and the
present calls counted and left out. Real FPS (`fps-real`, the Reflex marker listening, `RealFrameRate`,
`ReflexMarkers`) is gone at Jerry's request; saved settings drop the id (`OverlayCatalog.RemovedRealFps`) because
`Normalize` keeps known ids only. The probe's `--present-test` makes a test present before every frame, and the
overlay check compares the overlay's FPS with the probe's own count.

**Compact and Expanded (2.0.1).** `OverlaySettings.View` is `Compact` (the default, also for settings from before),
`Expanded` or `Lines` (the overlay up to 2.0.0, its `Items` untouched); each view has its own readings (`CompactItems`,
`ExpandedItems`, `ItemsFor`). `OverlayViewModel.Panel` (`OverlayPanelViewModel`) holds what the two panels show; the
hardware rows are the same `Groups` the lines use, laid out in columns. Ctrl + the hotkey (Alt when the hotkey itself has
Ctrl, `Hotkeys.SwitchModifier`) switches Compact ↔ Expanded. A Mac always shows Lines (it has no frame rates), and the
phone's overlay leaves out the readings only a game in front has (`OverlayCatalog.IsInGameOnly`). The settings card's
preview of a panel is `OverlayViewModel.Samples`, a second view model fed by `OverlaySample`; the overlay itself never
shows sample values.

What the panels say about the game comes from outside it, read once a second by `GameReadingsSource` (App, a
below-normal thread, only while shown and only the parts `OverlayViewModel.GameNeeds` names):

- **Graphics objects** (`EtwGraphicsSource`, `GraphicsEvents`, `GraphicsObjects`): a real-time session,
  *Coreloom-Graphics*, with the Direct3D 12, Direct3D 11 and DXGI providers, a process filter and an event-id filter
  that leaves only the events about heaps, resources, pipelines and swap chains being made and released. Nothing
  is written per frame. The runtimes list what a game already has when the session asks for its capture state
  (`EVENT_CONTROL_CODE_CAPTURE_STATE`; enabling alone doesn't), once, 4 s after the program started drawing in front.
  The payloads were read from real events with a probe: a Direct3D 12 resource says how it is placed (0 placed,
  1 committed, 2 the runtime's own buffer over a heap, 3 reserved), and its memory's kind comes from the heap, whose
  event names the committed resource it belongs to. Placed resources over the same bytes count once. System-memory
  heaps (upload, read-back) aren't graphics memory; what the game holds beyond the counted kinds is *Other*.
- **The resolution it renders at** (`GraphicsObjects.RenderSize`): no game reports it, so it is the depth-buffer size,
  shaped like the output, that most render targets share. No such size shows only the output.
- **Real FPS** (`GameFrames`, `ReflexMarkers`): the Reflex markers' `SIMULATION_START` again, on 1.9.8's corrected
  counting, or PresentMon's frame types for games that ship FSR or XeSS frame generation and for AMD cards
  (PresentMon runs only then). It shows only while the factor is 2 or more. `GameTechnologies` names the generator from
  the DLLs in the game's folder, the source and the card.
- **Graphics memory** (`GameVideoMemoryReader`): `D3DKMTQueryVideoMemoryInfo` with a handle to the game
  (`PROCESS_QUERY_INFORMATION`) for its use and Windows' budget; a game that refuses the handle falls back to the
  *GPU Process Memory* counters, without a budget. **Processor and memory** (`GameProcessSampler`): one
  `NtQuerySystemInformation` pass, no handle needed.
- **0.1% low and the longest frame**: `FrameRateTracker` keeps the slowest 16 frames of every second for a minute. A gap
  of over a second is a loading screen, not a frame.
- **Suggestions** (`FrameLimits`, off by default): a verdict shows after it held for three half-second ticks.

`tools/Coreloom.FrameProbe --scene` makes textures, heaps, geometry, ray tracing buffers, tiled textures and pipelines of
known sizes; the page-shot run's overlay check (`OverlayCheck.Views.cs`) compares the panel with them.

## Gaming

`GamingViewModel` (the *Gaming* page, above Graphics) has four parts; everything Windows-specific is behind
`IGamingService` (`WindowsGamingService` in the app, `UnsupportedGamingService` elsewhere). Settings live in `Gaming`
(`GamingSettings`: list or grid, sort order, the power plans to restore, the last driver version seen, what VRAM
management learned; `DownloadArtwork` and the frame limiter's fields are only kept for older settings files).

- **Library.** Core parses each launcher's own files, unit-tested with samples: Valve's text KeyValues
  (`KeyValues`) for Steam's `libraryfolders.vdf` and `appmanifest_*.acf` (fully installed games only, tools such as
  redistributables, Proton and dedicated servers left out; `LastPlayed` and `SizeOnDisk` read), Epic's
  `Manifests\*.item` JSON (DLC, engines and unfinished installs left out) and its base64 `catcache.bin` for cover
  links, GOG's `goggame-*.info` play tasks, and Xbox's `MicrosoftGame.config`. Ubisoft Connect, EA app, Battle.net and
  Riot games are recognised from Windows' Uninstall keys (`LauncherGames`). The app adds GOG's registry list and Xbox
  packages from `PackageManager.FindPackagesForUser` that carry a `MicrosoftGame.config`. Pictures: Steam's library
  cache (`appcache\librarycache`, both the old `{appid}_library_600x900.jpg` names and the newer per-game folders),
  Xbox's package logos and splash, covers downloaded earlier, else the program's icon saved as a 256 px PNG
  (`Icon.ExtractIcon`). Since 1.4.4 every game without a cover or banner gets one looked up automatically after each
  scan (`WindowsGamingService.DownloadArtworkAsync`, saved to `%LOCALAPPDATA%\Coreloom\Artwork`): the store's own
  catalog pictures (Epic), else Steam's, for the game's own Steam app or the Steam app with the same name
  (`SteamStore`, Core, unit-tested: the store search `store.steampowered.com/api/storesearch` sends only the name; names
  match only when equal once case, ™/®, apostrophes, punctuation and accents are set aside, or equal without an
  edition, so a DLC or another game of the series never counts; `IStoreBrowseService/GetItems` with `include_assets`
  gives the picture files, which carry a hash for newer games, then the long-standing addresses), the 600 × 900 cover
  first, else the wide store header as the banner. A game nothing is found for gets a `.none` marker and is looked up
  again after a week; a network failure before any store answers leaves no marker, and three in a row stop the round.
  The page shows *Finding pictures for your games…* only when it takes longer than 400 ms. `GameLibrary` merges (by id and folder), sorts, searches and finds the running game: a
  process whose file is inside a game's folder (the most specific folder wins; launchers, crash reporters and
  anti-cheat services don't count), checked every 3 s while the page is open. *Play* starts the launcher's link, the
  package's app id or the program through `ShellLaunch`, which asks the desktop's shell (`IShellDispatch2.ShellExecute`
  on the desktop window) so games run as the user, not elevated; Explorer is the fallback. Covers are decoded off the
  UI thread at their shown size (`AsyncImage`).
- **Boosts.** `GamingTweakViewModel` switches, optimistic until the next read confirms them. HAGS: support and current
  state from the graphics kernel (`D3DKMTQueryAdapterInfo`, `KMTQAITYPE_WDDM_2_7_CAPS`), the choice in
  `GraphicsDrivers\HwSchMode` (2 on, 1 off; a restart is pending while the two differ). Game Mode: `GameBar\AutoGameModeEnabled`.
  Windowed optimizations: `SwapEffectUpgradeEnable` in `DirectX\UserGpuPreferences\DirectXUserGlobalSettings`, keeping
  the other entries (Windows 11). Background recording: `GameDVR\HistoricalCaptureEnabled`. **The two power boosts left
  in 2.0.2**: the *Ultimate Performance* power plan (`powercfg /list` by GUID, `-duplicatescheme e9a42b02-…` once,
  `/setactive`) and *Maximum graphics card performance* (the global profile's power management mode, 0x1057EB71, set to
  *Prefer maximum performance*). The first status read puts back what was there, once
  (`GamingService.RetirePowerBoostsAsync`, `GamingSettings.PowerBoostsRetired`): the plan Coreloom remembered, only if it
  had switched it and Ultimate Performance is still active (`PowerBoosts.PlanToRestore`), and the driver's default mode,
  only where an earlier Coreloom has run (`LastDriverVersion`), since the driver doesn't say who set it. The two
  `GamingTweak` values stay in the enum so the ones after them keep their numbers. **Reflex low latency** (1.9.5 only):
  1.9.6's first status read puts the driver's defaults back once if it left Coreloom's exact Ultra settings
  (`Reflex.IsCoreloomsUltra`, `GamingSettings.ReflexRetired`). **The cards** (2.0.2) are ten tiles of one size
  (`AdaptiveGrid` with `EvenRows`: only column counts that fill every row, `CardColumns.Even`, and `UniformRowHeight`):
  `GamingTweakViewModel.Line` is the one line under the description (a message, or the boost's short line), and the
  recommendation and caveat are in `Explanation`, the card's tooltip.
  Since 1.4.3 each card has a category pill (Latency, Performance, Frame stability, Smoothness, Visual
  fidelity) and, for the newer ones, a recommendation and what it doesn't do. **G-SYNC**: the global profile's
  `VRRFEATUREINDICATOR` (0x1094F157), `VRRREQUESTSTATE` (0x1094F1F7) and `VRR_MODE` (0x1194F158) set to 1/2/2
  (fullscreen and windowed) in one session, plus Windows 11's `VRROptimizeEnable`; off restores the driver defaults
  (fullscreen only). `NvAPI_DISP_GetDisplayIdByDisplayName` + `NvAPI_Disp_GetVRRInfo` (`NV_GET_VRR_INFO_V1`, 24 bytes)
  on the fastest display: not offered when variable refresh isn't possible, a hint when it isn't turned on for the
  display. The recommendation names the frame limit and refresh rate (`GSyncSetup`). **Shader cache**:
  `PS_SHADERDISKCACHE_MAX_SIZE` (0x00AC8497, megabytes; the driver's default is 0x4000) set to the chosen 10 GB /
  100 GB / unlimited (`GamingSettings.ShaderCacheSize`, `ShaderCacheSize`), on when a limit of 10 GB or more was set
  (`NvApi.GetGlobalSetting` tells a set value from the driver's own via `isCurrentPredefined`); off restores the
  default; a new size applies at once while on. 1.4.3–1.4.6 also had an **Auto HDR** switch (`AutoHDREnable` in the
  same DirectX settings); 1.4.7 replaced it with intelligent CPU core scheduling (below), and Auto HDR is left to
  Windows' Settings. Every supported boost counts in the ring and *Boost now* turns each one on.
- **The frame limiter (1.4.0–1.8.3, removed in 1.8.4).** It set the NVIDIA driver's `FRL_FPS` (0x10835002) for all
  games or, per game, in the driver profile of the game's programs (`NvApi.SetForApplication`, "Coreloom: name"
  profiles); adaptive frame pacing (1.4.6) adjusted per-game limits itself. 1.8.4 removed the section, its view models
  and `AdaptivePacingService`. On the first status read with an NVIDIA driver, `GamingViewModel.RemoveAdaptiveLimitsAsync`
  removes the limits adaptive pacing had set (`GameFrameCap.Adaptive`) as turning it off did, since nothing would
  change them again; limits the user set stay in the driver (Max Frame Rate in NVIDIA's settings) and in
  `GamingSettings.GameFrameCaps`/`GlobalFrameCap`, which the overlay's dashed target line still reads. Removing a game
  added by hand still removes its old limit (`SetGameFrameCapAsync(…, 0)`). The banner's Frame limit tile became
  **VRR**: On or Off from the G-SYNC boost's driver state, *display can't* when the display has no variable refresh,
  a dash without an NVIDIA driver.
- **Games added by hand (1.4.6).** `CustomGame` entries (`GamingSettings.CustomGames`, normalized by `CustomGames`,
  Core, with Windows paths parsed by hand so the tests run on Linux) become `GameEntry`s of `GameStore.Custom` ("Added
  by you"), merged ahead of launcher games. `GameEditorViewModel` adds, edits and removes them (program picked with an
  open-file dialog, name suggested from the program's version info, picture or the program's icon). `FindRunning`
  matches a custom game by its exact program first, and never by a broad folder (Desktop, Downloads, a drive root);
  `GameExecutables.Pick` puts the chosen program first for its own limit (used by 1.4.1–1.8.3's per-game limits).
- **Keep shader caches (1.8.4).** The Shader cache card condensed into a boost (`GamingTweak.KeepShaderCaches`):
  Windows' automatic maintenance (the SilentCleanup task, `cleanmgr /autoclean`) runs every Disk Cleanup handler under
  `HKLM\…\Explorer\VolumeCaches` whose `Autorun` is 1, the DirectX shader cache's `D3D Shader Cache` among them. On
  writes `Autorun` = 0 in the 64- and 32-bit registry views, off writes Windows' default 1 (`ShaderCacheCleanup`,
  Core). The boost's recommendation line is the caches' summary (each cache and size on its tooltip) and its note the
  new-driver notice. The NVIDIA shader cache boost got the size picker (`GamingTweakViewModel.Choices`/`Choice`).
- **CPU cache optimization (1.8.5).** Coreloom's own switch (`GamingTweak.CacheOptimization`,
  `GamingSettings.CacheOptimization`), in the place of 1.8.4's DirectStorage check (a check with no switch; its Core
  check, `GameStorageProbe` and `Direct3D.HighestShaderModel` were removed). `CoreLayout.L3Caches` counts the separate
  L3 caches; `CacheLocality.Applies` needs two or more, two or more core groups and masks in processor group 0.
  `CacheOptimizationController` (view model) is fed by `CoreSchedulingTicker` (app), which now ticks while core
  scheduling or cache optimization is on. It maps the program in front to a library game (`GameLibrary.FindRunning`),
  feeds its own `CorePlacement`, and picks the game's cores once per session with `CacheLocality.Target` (Core,
  unit-tested): the group the game's core profile keeps it on, when core scheduling applies one; none while AMD's 3D
  V-Cache driver runs with a plan that lets it park cores (`Amd.IsActive && !CoreScheduling.StopsParking`), since
  moving apps to the parked CCD would wake it; else an X3D's cache cores; else, after `CorePlacement.MinimumSamples`
  readings, the group carrying most of the load. Every 5 s it asks `ICoreSchedulingService.RunningPrograms()` (on
  Windows one `Process.GetProcesses()` snapshot filtered by name to `CacheLocality.BackgroundApps`: browsers, chat
  and calls, music, cloud sync, launchers' web helpers, live wallpapers; no process is opened for the list) and
  `CacheLocality.ToMove` picks the listed apps that aren't the game and still run on every core (an app whose cores
  were chosen by hand is left alone; one already on the background mask started from an app it moved, so it's picked
  to get its cores back too). They get `AllMask & ~game group` with `SetProcessAffinityMask`, and every core back
  30 s after the game leaves, when the switch goes off, or when Coreloom closes (`RestoreAll` on dispose). Its note
  (what it's doing) shows on the neutral recommendation line; its Details list each core group with its L3, which one
  the game has, and the apps moved. Every move and restore is logged.
- **No yellow on boosts (1.8.5).** `GamingTweakViewModel.ColorKey` is green when on, else neutral; the note line
  (`Message`), a restart still to come and unavailable boosts use the card's text colors, and the details' *Tight* /
  *Warn* states are neutral (red stays for a game that ran out of graphics memory or a check that failed). The NVIDIA
  shader cache's size picker moved from a row at the bottom of the card to the header, beside the switch, with the
  driver's current limit on its tooltip.
- **Intelligent VRAM management (1.8.4).** Coreloom's own switch (`GamingSettings.VramManagement`). `VramWatchService`
  (app; it took `AdaptivePacingService`'s place) ticks every 2 s while it's on: the game in front from
  `GamingModeService`, its dedicated and shared graphics memory from the *GPU Process Memory* counters
  (`GpuProcessMemory`: PDH wildcard instances `pid_N_luid_…_phys_0`, summed for the game's process; opened only while
  a game is in front and closed 30 s after), and the card's used and total VRAM from the telemetry frame.
  `VramController` (view model) maps the program to a library game (other fullscreen programs aren't watched) and feeds
  a `VramSession` (Core): peaks of the game's own use, of everything in use on the card, of its shared (system) memory,
  and the share of readings with the card at 95 % or more. 30 s without the game ends the session; ten seconds or more
  of readings become a `VramRecord` (merged with the game's earlier ones on the same card; the 40 most recent kept) and
  a log line. `VramAdvice` judges it: *Too full* at 95 %+ for a tenth of the time or 92 %+ with 1 GB+ in system memory
  (lower Texture quality or the streaming budget one step, close other apps on the card), *Tight* from 88 %, else
  *Fits* (with room for higher textures under 60 % on an 8 GB+ card). The boost's note says what it's watching or the
  latest game's result; its Details list every game.
- **Intelligent CPU core scheduling (1.4.7).** A boost (`GamingTweak.CoreScheduling`, Coreloom's own switch:
  `GamingSettings.CoreScheduling`); its *Details* (`GamingTweakViewModel.DetailsCommand`) open a card over the page
  (1.4.7 had it under the shader cache), and a test's progress or a result to keep shows under the boost
  (`CoreSchedulingController.BoostNote`, as the boost's status note). `CoreLayout.Parse` (Core, unit-tested with
  synthetic buffers) reads `GetLogicalProcessorInformationEx(RelationAll)`: cores (efficiency class, group masks) and
  L3 caches; logical processors are numbered by group and number as Windows' per-processor counters are. Cores are
  grouped by their L3: two or more L3s with one at least 1.5× the smallest, on cores of the same efficiency class, are
  a Ryzen X3D's cache and frequency CCDs; differing efficiency classes are performance and efficiency cores (also Zen 5
  with Zen 5c, where the faster cores have the larger L3); otherwise CCDs alike, or one group. The preferred cores are
  the cache, else the performance, else the first CCD; affinity masks need everything in processor group 0.
  `CoreSchedulingTicker` (app) ticks once a second while it's on: the game in front (`GamingModeService`), the
  per-logical-processor loads from the latest sensor frame (`cpu/thread/N/load`), and frames from the shared ETW
  source only while a test runs (leased as "core scheduling"). `CorePlacement` keeps each group's share of the load
  over 20 readings; `CoreScheduling.Judge` calls it good at 70 % on the preferred cores, mostly elsewhere under 45 %.
  `CoreScheduling.Checks` validates what AMD's scheduling needs on an X3D: the `amd3dvcache` driver and
  `amd3dvcacheSvc` service (service manager, query only), `HKLM\SYSTEM\CurrentControlSet\Services\amd3dvcache\Preferences`
  `DefaultType` (0 frequency first, AMD's default; 1 cache first) and per-program keys under `Preferences\App`
  (`EndsWith`, `Type`), Game Mode (which AMD's driver uses to spot games) and a power plan that lets cores park (not
  High or Ultimate Performance; shown in grey, as a trade-off rather than an error, since 1.4.9). All of this is read
  only. `AffinityTrial` (Core, unit-tested) is the A/B test the
  user starts: Windows' choice, preferred, Windows' choice, preferred, 30 s of gameplay each (the first 3 s of a round
  and seconds under 10 FPS or with a frame over 500 ms left out); proven when both preferred rounds beat the Windows
  rounds before them and FPS gains ≥ 3 % with 1% lows ≥ −1 %, or 1% lows gain ≥ 5 % with FPS ≥ −1 %. A proven
  result is offered (*Keep* / *Not now*); kept profiles are `GamingSettings.CoreProfiles` (program file name, cores,
  gains; never frequency or efficiency cores). `CoreSchedulingController` applies a profile when its game comes in
  front, unless AMD's driver has a per-program preference for it, its affinity was set elsewhere
  (`ProcessAffinity.IsCustom`), or, with AMD's driver running, 10 readings show ≥ 80 % of the load already on the cache
  cores. Affinity is `SetProcessAffinityMask` with `PROCESS_SET_INFORMATION` (as Task Manager does; a refusal, e.g. by
  anti-cheat, is reported). Turning it off, or closing Coreloom, sets every changed game back to the system mask; a
  test that isn't proven also drops that game's old profile. Everything is logged under *Gaming*.
- **Shader cache.** NVAPI's `PS_SHADERDISKCACHE_MAX_SIZE` (0xFFFFFFFF = unlimited; off restores the driver default),
  sizes of the DirectX, NVIDIA, AMD, Intel and Steam pre-cache folders (`ShaderCaches.Locations`), and a notice when
  the driver version (NVAPI) differs from the last one seen. Nothing is pre-compiled by running code in games.

### The Mac's own boosts (1.9.4)

Eight boosts took the place of the Metal Performance HUD switch (`GamingTweak.MetalHud` stays for the numbering; the
first status read of 1.9.4 deletes the `MetalForceHudEnabled` default once if it's on and sets
`GamingSettings.MetalHudRetired`). They're Coreloom's own switches (`GamingSettings.HighPowerAutomation`, `MemoryGuard`,
`ThermalHeadroom`, `CoreWorkload`, `MetalFx`, `DisplayPipeline`, `NativeApps`, `BackgroundGovernor`; off until turned
on), run by `MacBoostsController` (ViewModels, owned by `GamingViewModel.MacBoosts`). `MacGameWatcher` hands it the
running library game every two seconds (`MacBoostTick`), and only while a boost is on, a Details card is open or apps
are waiting to reopen. What each one reads comes from `IMacPerformanceService` (`MacPerformanceService` in the Mac app,
`SampleMacPerformance` in MacShots, `FakeMacPerformance` in the tests); what it decides and says is in Core
(`Gaming/MacBoosts.cs`, unit-tested). Each card's pill and recommendation line show what it found
(`MacBoostsController.Status`/`Note`), and its *Details* pill opens the shared `BoostDetailsViewModel` with
`MacBoostsController.Details(tweak)`; the governor opens its own card (`BackgroundAppsViewModel`). Nothing is yellow:
rows that are worth a look are blue (`Tone.Normal`), red only for critical memory pressure.

- **High Power Mode automation.** `WorkloadDetector`: a library game (or a game app in front) starts a workload at
  once, the GPU at ≥ 60 % for 20 s too; it ends after 45 s with no game and the GPU under 30 %. `HighPowerAutomation
  .Decide` raises the charger's `powermode` to 2 on the charger only, remembers the mode before
  (`AutomationRaisedFrom`, also across a restart of Coreloom), puts it back when the workload ends, and forgets it when
  the mode was changed by hand meanwhile. Power state: `pmset -g custom` (the `powermode` key means the Mac has High
  Power Mode), `pmset -g ps`, and `sudo -n -l` for the rule (see Permissions above).
- **Unified memory pressure guard.** `kern.memorystatus_vm_pressure_level`, the page counts (`MemoryMath`),
  `vm.swapusage` and each app's footprint (processes grouped by app bundle). `MemoryGuard`: Warning → Elevated,
  Critical → High, and swap growing ≥ 64 MB a minute during a game is Elevated too; it suggests up to three apps of
  400 MB or more (never the game, Coreloom or macOS's own).
- **Thermal headroom optimizer.** `NSProcessInfo.thermalState` with the CPU/GPU temperatures, loads, clocks and the
  fastest fan from the latest frame. `ThermalTracker` keeps ten minutes, each chip's peak clock while busy, and counts
  slowdowns (Serious or worse, or a busy chip's clock ≥ 15 % under its peak); headroom Plenty/Some/Little/None.
- **Performance core workload monitor** (Apple silicon). `proc_pid_rusage(RUSAGE_INFO_V6)` per process: total time,
  time on performance cores (`ri_user_ptime + ri_system_ptime`) and per QoS class; the processor time itself comes from
  `PROC_PIDTASKINFO` in timebase ticks, and the rusage figures are only used as shares (their unit doesn't matter).
  `CoreWorkloadMonitor` groups processes by app and marks an app that uses ≥ 0.15 of a core on the performance cores at
  a high or default QoS while a game plays as competing (never macOS's own).
- **MetalFX graphics optimizer.** For each library game, its app bundle's main program and the Mach-O files in
  `Contents/Frameworks`, `PlugIns` and `MacOS` (at most 80): `MachO.NameRegions` reads only the load commands,
  `__LINKEDIT` and `__TEXT`'s string sections of the Apple silicon slice, and `MetalFx.Scan` looks for
  `MetalFX.framework` and the `MTLFXSpatialScaler`, `MTLFXTemporalScaler`, `MTLFXFrameInterpolator` and
  `MTLFXTemporalDenoisedScaler` class names. Once per game a run (again when the library changes).
- **ProMotion & display pipeline optimizer.** CoreGraphics for each display's mode (points, backing pixels, refresh),
  the fastest refresh at that size and the native mode (`kDisplayModeNativeFlag`); `NSScreen` (on the main thread) for
  the name, EDR headroom, bits per sample and min/max refresh interval (variable refresh). `DisplayPipeline` suggests
  the faster refresh rate, and the Default size when the backing store is larger than the panel.
- **Native Apple silicon detection** (Apple silicon). The games' main programs' Mach-O CPU types (`MachO.Architecture`;
  Intel only → Rosetta 2) and every running process's `P_TRANSLATED` flag (`sysctl` `KERN_PROC_PID`, `p_flag` at
  offset 32 of `kinfo_proc`).
- **Background application governor.** `NSWorkspace.runningApplications` (regular apps), their processes' CPU ticks
  and footprints (processes inside the app's bundle count to it), and their GPU time from the I/O registry's
  `AGXDeviceUserClient` entries (`IOUserClientCreator` "pid N, name" and `AppUsage`'s `accumulatedGPUTime`; none on
  Intel). `BackgroundGovernor.Rank` leaves out macOS's own apps, Coreloom and game launchers, heavy first (≥ 5 % CPU,
  ≥ 3 % GPU or ≥ 600 MB). The card's ticks quit apps now (`NSRunningApplication.terminate`, as the app's Quit would;
  an app that asks to save is left alone) or are kept per game (`GamingSettings.QuitProfiles`): when that game starts
  they quit, and their bundles go to `AppsToReopen`, reopened with `open -g -j` ten seconds after the game is gone, or
  when the governor is turned off.

## Overclocking & Undervolting (1.9.6–1.9.8; rebuilt in 2.0.0, presets that aim for the target in 2.0.2)

The Gaming page's tuning section (Windows, NVIDIA cards) over NVML (`NvmlControl`: clock offsets, locked clocks for
an undervolt's cap, the power limit inside the firmware's range, fans) and NVAPI's curve read (`NvApi.Curve`). 1.9.9
removed it; 2.0.0 brought back 1.9.8's presets, editor, fan curve and automatic undervolt, and rebuilt the rest
around three ideas: aim for a score rather than the highest clocks, prove a tuning before it's used in games, and
step back only for faults of the card.

- **Whose fault it was** (`Core/Tuning/CardFaults`): `GpuTuningService` reports `FaultEvent`s: driver resets
  (Display 4101 when its first value names NVIDIA's driver, `CardFaults.IsNvidiaDriver`: a processor's built-in
  graphics resets too; nvlddmkm 13/14/153), library games' crashes (Application Error 1000 with the faulting module,
  property 3, and the exception code, property 6) and, at start, an unexpected restart (Kernel-Power 41 with its
  stop code, property 0, or EventLog 6008; only the first restart after the tuning was applied, found with
  Kernel-General 12, because Windows starts the card at stock). `CardFaults.Judge` calls these the card's: a driver reset; a crash inside
  NVIDIA's user-mode drivers (`DriverModules`: nvwgf2umx, nvd3dumx, nvoglv64, nvgpucomp64, nvldumdx and their 32-bit
  names), with a DXGI device-lost code, or within 90 s of a driver reset; a restart with a graphics stop code
  (`VideoStopCodes`: 0x116, 0x117, 0x119, 0x10E, 0x113, 0x141) or with none while a game (`TuningSettings.InGameSince`,
  set by `TuningViewModel.GameInFront` from gaming mode's game in front, only for a library game or one in a game
  store's folder, not any full-screen program) or a test ran. Anything else, including any
  crash in the game's own code, ReShade's `dxgi.dll`, an overlay or DLSS's own DLLs, is *not the overclock*.
  1.9.8 stepped back after any two crashes of a library game, and counted a reset's 4101 and nvlddmkm events as two.
- **The stabilizer** (`Stabilizer.StepBack`, `TuningViewModel.OnFaultAsync`): one notch per fault (core −15 MHz, the
  memory −100 MHz every other time; never higher in anything, so with no raised clock left only a raised power limit
  comes down, and a tuning with nothing raised stays), events within 60 s of a reset are that reset
  (`CardFaults.SameReset`), and a program crash is judged 15 s after it arrives (`CrashSettle`) so a reset logged with
  it is seen first. Faults are dealt with one at a time (`_faults`, a semaphore), and one that happened before the
  tuning was applied is skipped, so two events of one fault can't both step back. Nothing is held against the tuning
  while a test has its own on the card (`_underTest`): the test's own checks catch it. Each step
  is a `TuningEvent` with `Kind = StepBack` and the tuning before and after; the latest can be undone while it's
  still applied. A step back from a proven tuning is proven too (`ProvenTuning.SteppedBack`: at least as stable). The
  score the search measured at the stepped-back tuning (`ScoreSearch.ScoreAt` over the last search's points) says
  whether it's still at the target.
- **The presets** (`TuningGoals`, `TuningGoalViewModel`; 2.0.2): four goals for the same target instead of fixed values.
  `TuningGoals.Plan` gives each its power range and offset ceilings: *Quiet* 70–90 % of the default power limit and the
  core offset and memory commonly reported for the card's undervolts (`TuningPresets.CardFamily`; +150/+1,500 MHz for a
  card Coreloom doesn't know), *Efficient* 85–95 % and two thirds of that, *Balanced* 100 % (more only when the offsets
  are spent and the firmware allows it), *Performance* the highest limit and both ceilings. The undervolts cap the clock
  at the highest one the card used in the stock runs (`ScoreSearchState.BasePeakClock`): a lower limit with a raised
  curve under that cap is the same clocks at a lower voltage. They start from memory offsets the card has already
  proven (`Seed`). The climb is the one below; when it has nothing left to raise, `MorePower` adds 5 % and 45 MHz of cap
  and opens the core again if power had held it back (`CoreHeld`). A power step that fails its check takes the offsets
  back a step (`PowerStepFailed`), and a failed long test takes them back a notch and measures the score again before
  the next one, since less offset may need more power. *Performance* skips the target check, climbs until both clocks
  are done, and starts its long test one step under a clock that failed. The undervolts aim 1.25 % over the target in
  the climb and 0.75 % in the confirming runs (a hot chip leaks more, which leaves less of a lower limit for clocks).
- **What a preset found** (`TuningSettings.Found`, `FoundTuning`: tune, target, hot score, watts, the stock score and
  watts of the same search): applied at once from its tile, because it passed the long test here. `AdoptProven` fills it
  from the proven tunings of 2.0.0 and 2.0.1 (the score target's is Balanced, a proven overclock above it at the target is
  Performance). A step back goes into the preset it came from, and *Undo* takes it out again.
- **Watts**: `GpuTuningService` averages NVML's power reading over a stress test once it's warm (the last two thirds) and
  over a benchmark run. The warm-up at stock gives the stock figure, the long test the preset's. A result from 2.0.0 or 2.0.1 has none,
  so its tile shows the power limit instead, which the firmware holds the card under.
- **The score search** (`ScoreSearch`, a state machine saved in `TuningSettings.Search` after every step): a 90 s
  warm-up at stock, three benchmark runs (`IGpuTuningService.ScoreAsync`:
  `GpuBenchmark.RunAsync` with the Benchmarking page's own options, so the score is the same scale), then core +30 MHz
  and memory +250 MHz in turns, each a 20 s stress check and one run. A memory step whose bandwidth falls 0.5 % under
  the best is the memory correcting itself (not kept, memory done); a step that adds under 0.3 % (compute for the core,
  bandwidth for the memory) isn't kept, and two in a row end that clock. The first run at the target +1 % is measured
  three times; each at +0.5 % sends it to the long test (`ProveMinutes`, 60 by default), then three runs with the card
  hot. A failed long test steps back one notch and tries again, three times at most, then stock (or the start, when
  it's proven: `StartProven`). Targets over 15 % above the card's score aren't tried; the ceilings are +300 MHz core
  and +2,000 MHz memory, and a step at or above where the PC stopped in an earlier search on that card in both clocks
  isn't tried (`TuningSettings.CrashPoint`, `ScoreSearchState.Avoid`). When nothing is left to raise, the most it
  found gets the long test (`Topped`), so a search never leaves an unproven tuning applied; a long test or the runs
  after it that can't be finished (95 °C, the card gone) put back the start. *Try one step more*
  (`ScoreSearch.CanStepUp`, `StepUp`) continues from a result proven under the target, but not when the step above
  failed the long test or the climb had topped out, and it starts from that proven result.
- **Proven tunings** (`TuningSettings.Proven`, `ProofOf`): what passed the long test on this card, with its length
  and the three hot scores. At start (`RestoreAsync`), a tuning still on the card (only Coreloom restarted) stays; a
  card back at stock (Windows restarted) gets the tuning back only when it's proven and *Back after a restart* is on.
- **A test on the card** (`TuningSettings.UnderTest`): every step of a search, the automatic undervolt and a preset's
  20-second check saves what it puts on the card to disk (`SettingsService.Flush`; `SettingsStore.Save` writes the
  file through to the disk before swapping it in) before the card gets it. Closing Coreloom in the middle of one
  (`OnExit` → `PutBackNow`) waits for the stopped test's call to the card to end and puts back the tuning in use right
  there, since the test's own clean-up runs on the window's thread, which is busy closing Coreloom. If Coreloom or
  the PC stopped instead, the next start (`EndInterruptedAsync`, `EndInterruptedTestAsync`) judges a restart against
  the test, not the tuning in use, and `PutBackAfterInterruptionAsync` puts back what was there: as it was when the
  card still carries the test's tuning (only Coreloom stopped), or the restart rule above when it doesn't.
  `InitializeAsync` asks the driver again for a minute when it doesn't answer at start.
- **Long tests** (`GpuTuningService.TestAsync`): the stress load's answers checked every 4 s, the driver watched,
  `StressGuard` stopping it when the core stays at 95 °C (inconclusive, not the tuning's failure), and
  `SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED)` so the PC doesn't sleep (set and cleared on the same
  thread, as Windows ties the request to it: a benchmark run in `ScoreAsync` runs on one thread for that reason). A
  test or run that passed waits 2 s before its driver resets are counted, so a reset at its very end isn't missed.
- **Older versions' tunings**: `TuningSettings.Revision` (2 in 2.0.0) is 0 in a 1.9.6–1.9.8 file. Their `scan` is always
  cleared and 2.0.0 never writes one (its undervolt uses `UnderTest`), so they never act on a scan after going back. Their applied tuning
  never passed a stability test, so `Normalize` keeps it as a preset (*From …*), sets the card's tuning to stock and
  leaves it in `Retired` (not saved) for `InitializeAsync` to put the card back once when the driver still has it.
  The section keeps 1.9.8's field names and shapes, and every new field is new, so 1.9.6–1.9.8 still read the file;
  1.9.9 reads `tuning.applied` as its `RetiredTuning` and puts the card back to stock, which is right for a version
  without the stabilizer.

## Other versions (1.9.9)

*Settings › Updates › Other versions* (`VersionsViewModel`, owned by `UpdatesViewModel.Versions`; both apps) installs
an earlier or a particular version.

- `GitHubReleaseClient.GetReleasesAsync` reads up to 60 releases; `VersionChoices.Installable` keeps the published ones
  (pre-releases with the setting) from 1.6.0 with this copy's package (`ReleaseInfo.PackageFor`: the installer, the
  portable zip or the Mac zip) and `SHA256SUMS.txt`, newest first. 1.6.0 is the floor because every release from it
  reads the settings a current Coreloom saves (checked by building each release's `Coreloom.Core` from its tag and
  loading a default and a well-used 1.9.9 settings file with its own `SettingsStore.Deserialize`); 1.3.0–1.4.6 fail on
  newer values (an overlay centred on screen) and would start with defaults.
- A row's *Install* asks first (`ConfirmTitle`, `ConfirmText`). Installing downloads the package with
  `ResumableDownloader` into the updates folder, verifies it against the release's checksums and opens it as a
  `VerifiedPackage`, then `IUpdateInstaller.Prepare` and `LaunchAndExit` as an update does. Nothing in the install path
  compares versions: the installer replaces files with `ignoreversion`, the portable swap's `--apply-update --wait-for`
  arguments are unchanged since 1.6.0 (the older version's own exe applies them), and the Mac swap checks only the
  signature and bundle id.
- Before it starts: `UpdatesViewModel.ForgetDownloadedUpdate` deletes a downloaded update (the version that starts next
  would install it at its start); `SkippedVersion` becomes the newest installable release when the chosen one is older
  (`VersionChoices.SkipAfterInstalling`): every Coreloom since 1.1.0 checks only the newest release and stays quiet
  about the skipped one unless the person checks, so the next newer release is offered as usual.
- `KeptSettings`: going back, `SettingsService.KeepForOlderVersion` saves the settings and copies them to
  `settings-kept.json` with the running version. An older version saves only what it knows; when the kept version or a
  newer one loads the settings (`SettingsStore.RunningVersion`, set by both apps), `MergeBack` adds every member the kept
  copy has and the file lacks (objects member by member; a list of names the older version only shortened, such as the
  overlay's items without one it didn't know, gets them back; other values and lists already there stay, so changes
  made in the older version are kept) and deletes the copy. A copy kept by a newer version than the one running waits
  for it. Checked with 1.6.0's, 1.8.2's and 1.9.8's own settings code: they drop 13, 8 and 1 of a well-used 1.9.9 file's
  settings, and after `MergeBack` none differ.

## The processor's cooler (1.9.9)

The Processor page's health card says what cools the processor (`MonitoringSettings.CpuCooler`: Automatic, Air or
Liquid; the picker is `CoolerChoiceViewModel` in `HealthReportViewModel.Accessory`, Windows only).

- `CpuCooling` sorts the board's readings by name: pumps (`pump`, AIO_PUMP, W_PUMP), the cooler's fans (CPU, AIO,
  radiator; not pumps) and coolant temperatures (water, coolant, liquid). LibreHardwareMonitor 0.9.6 names an ASRock
  X870E Nova WiFi's headers *CPU Fan #1/#2*, *AIO Pump*, *Water Pump* and *Chassis Fan #1–#3*.
- `SystemHealthViewModel` builds a `CoolerReading` each frame: the fastest cooler fan and its header's name, the fastest
  pump header that has turned since Coreloom started (an empty header reads 0), a coolant temperature.
  `CpuCooling.Resolve` turns Automatic into Liquid once a pump has turned or a coolant sensor reports.
- `HealthMonitor.EvaluateCpu(…, cooler)`: Liquid with a pump shows the pump (stopped is a problem whatever the
  temperature: pumps have no zero-RPM mode), the radiator fans (the fan check) and the coolant (notice from 50 °C,
  problem from 60 °C); Liquid on one cable (Arctic's all-in-one cable sends the pump's speed to CPU_FAN) shows the
  cooler's speed on that header; Air keeps *CPU fan*; Automatic without evidence says *CPU cooler* and names the header.
- The overlay's Processor item `cpu-fan` is called *Cooler speed*.

## Processor details (1.4.6)

- **CPUID.** `CpuIdNative` (Hardware) runs CPUID through `X86Base.CpuId` (no driver, no rights); `CpuIdInfo.Read`
  (Core, unit-tested with register values) decodes vendor, family/model/stepping (extended fields), the brand string,
  instruction sets (SSE4.2, AVX, AVX2, AVX-512, FMA3, AES, SHA, BMI, VAES) and features (AMD: Core Performance Boost
  0x80000007 EDX bit 9, hardware P-states bit 7, invariant TSC bit 8, effective-frequency bit 10, RAPL bit 14, CPPC
  0x80000008 EBX bit 27; Intel: Turbo and HWP from leaf 6). `CpuProvider` adds them to the processor's properties
  (`CPUID` is "Family 17h · model 60h · stepping 1", read back by `CpuSignature.TryParse`).
- **Every processor.** PDH's `% Processor Performance` (boost, the clock relative to base) and `% Performance Limit`
  (under 100 % when power, heat or policy holds the processor back) are published as `cpu/performance` and
  `cpu/perf-limit`.
- **AMD.** `AmdProcessors` (Core) maps family 17h/19h/1Ah model ranges to architecture and codename (Zen to Zen 5),
  the model suffix to desktop, desktop with graphics, laptop or handheld, and desktop models to AMD's rated TDP and
  stock PPT (1.35 × TDP). `SensorMapping.MapCpu` publishes LibreHardwareMonitor's SMU power-table and SVI2 sensors
  where the processor has them (LibreHardwareMonitor 0.9.6 has the layout of one firmware version each of the Ryzen
  2000 APU, Ryzen 3000, Ryzen 5000 and Ryzen 7000/9000 desktop tables): `cpu/power/ppt`, `cpu/current/tdc`, `cpu/current/edc`, cores/SoC/misc power, SoC current
  and voltage, `cpu/clock/fabric`, `uncore`, `memory`, SoC and I/O-die temperatures; `CpuProvider` gives each a reason
  when missing. `AmdProcessorViewModel` shows the ones reported and groups the others by reason. `AmdTuning` (Core)
  compares the last hour of PPT (or package power) with the stock limit to say whether PBO looks on (three readings
  over 108 %), held at stock (five near it) or not known yet, and lists power limits, PBO, Curve Optimizer, Eco mode
  and manual tuning, each read-only or unavailable (`TuningControl.CanChange` is always false) with where to change
  it. Nothing writes to the SMU. Since 1.4.7 the card sits right above the per-core table and is compact: the segment
  as caption (the CPUID signature on the architecture badge's tooltip), readings as tiles with the ones not reported on
  one line (`MissingText`, reasons in `MissingToolTip`), and each tuning control as one row with a short `Summary` and a
  status pill (the full explanation on hover).

## Sensor columns and nested scrolling

`SensorTableViewModel` also exposes `FirstColumn`/`SecondColumn`. `SensorColumns.Split` balances the groups by height
(a group title counts as 1.6 rows), keeps lists of up to 8 rows in one column, and splits a group ("Temperatures,
continued") only when that is clearly more even than moving whole groups. Scroll areas inside a page (the GPU
specifications, the Overview storage list) use `b:ScrollChain.Enabled`, which hands the mouse wheel to the page once the
inner list reaches its end.

## Vendor marks

`HardwareVendors.Detect` (Core) identifies NVIDIA, AMD or Intel from the vendor string first, then the device name.
`BrandMark` shows a logo file from `%AppData%\Coreloom\Vendors` or the embedded `assets/vendors/` set, and a
plain-text badge otherwise. No logos are bundled.

## Privileges

Coreloom's manifest is `requireAdministrator`: Windows shows a UAC prompt each time the app is started by
hand, and the process always holds an elevated token. CoreloomDiag stays `asInvoker` (run it from an elevated
terminal to include the admin-only sensors).

- **Without PawnIO:** NVML, PDH, memory, network, SMBIOS, process lists and storage queries all work.
- **Graphics card tuning (1.9.6)** relies on it: NVML's clock offset, clock lock, power limit and fan setters need an
  administrator.
- **Smart Optimize** relies on the elevation for the Windows temp folder, machine-wide startup apps, trimming other
  apps' memory, clearing the standby list, Defender's threat removal and drive optimization.
- **With PawnIO (the app is already elevated):** LibreHardwareMonitor's low-level CPU and Super I/O sensors
  need both. If the driver is missing Coreloom explains that; it never installs drivers.
- **Starting at sign-in:** *Start with Windows* creates a Task Scheduler logon task (`HighestAvailable`, named
  `Coreloom startup`). A Run-key entry would trigger a UAC prompt at every sign-in for an app that requires
  administrator rights, so Coreloom does not use one. The app is already elevated when it creates or removes the
  task, so there is no extra prompt, and it refreshes the task at launch if the executable moved. The
  uninstaller calls `Coreloom.exe --remove-startup-task` (one elevation prompt) because only an elevated process
  can delete that task.
- **Restart:** relaunching from the elevated process (settings changes, `--wait-for <pid>`) does not prompt
  again, because the child of an elevated parent inherits the elevation.
- **Installer:** per-user and not elevated, so `Coreloom.exe` is launched with `shellexec` and an in-app update
  (started by the elevated app) inherits elevation. A manual install over a running instance requires exiting
  Coreloom first, because a non-elevated installer cannot close an elevated app.

## Startup splash and handoff

A launch that opens a window shows the Coreloom splash first and fades into the real main window once that window
has painted. The design is the Coreloom splash opener kit (`assets/branding/splash/splash-screen-preview.png`),
recreated in native XAML; no browser or web view is involved.

- **When.** `App.Start` starts the splash right after the single-instance check and settings load. It is skipped
  for `--minimized`, for the sign-in task with *Start minimized*, for a second launch (which hands over to the
  running copy and exits) and for the uninstaller's `--remove-startup-task`. `SplashPolicy` (Core, unit-tested)
  holds these rules and the timings.
- **Own UI thread.** `SplashScreenHost` runs `SplashWindow` on a dedicated background STA thread with its own
  dispatcher. WPF animations tick on their owner thread, so the loading line keeps moving while the main thread
  builds the dashboard. The thread can't keep the process alive, and its window is destroyed with it. The window
  sets `InheritanceBehavior = SkipToThemeNext` and defines everything it uses locally, because App.xaml's resources
  belong to the main thread; `check-xaml.py` enforces both.
- **Window.** 800 × 450 (16:9) with squircle corners, borderless and layered (`AllowsTransparency`, so the whole
  window can fade), centred on the monitor with the mouse cursor, not topmost, no taskbar button,
  `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` so it never appears in Alt+Tab or takes focus. `SplashWaves` draws six
  ribbons of light from sine waves every frame (a lit edge in five widths over a sheet, faded toward the middle); this
  is the 1.4.1–1.8.6 splash, back since 1.9.2 (1.9.0 and 1.9.1 had soft drifting lights behind a pane of dark glass).
  The icon is the dark-mode one with the dark theme, on a breathing halo; the wordmark uses the embedded Inter with
  CSS-style letter spacing (`TrackedText`). The loading bar moves on with each status the app reports
  (`SplashPolicy.ProgressTarget`: per-stage steps, a slow creep within a stage, never past 92 % until the handoff,
  which fills it), with sliding stripes and a blurred glow.
- **Readiness.** `StartupHandoff` creates the main window's handle, cloaks it (`DWMWA_CLOAK`), and shows it: the
  window lays out and renders but isn't displayed. Its `ContentRendered` event, plus two composition frames, is
  the ready signal. The dashboard does not wait for sensor data or network calls.
- **Handoff.** The splash stays up at least 850 ms from its own first frame, so a fast start doesn't flash it.
  Then the splash is ordered just above the window (only if the window is in the foreground, so it never jumps
  over another app), the window is uncloaked with its frame and background already drawn, and the splash fades
  out over 360 ms while the window's content fades in. With reduced motion (Coreloom's setting or Windows'
  *Animation effects* off) there is no entrance, no moving line and no fade: the window appears fully painted.
  If the splash hasn't reached the screen by the time the window is ready, it is cancelled instead of shown late.
  While cloaked (normally well under a second) the main window already has keyboard focus.
- **Failure paths.** A fatal startup error switches the splash to its error look behind the existing error
  dialog, and every exit path closes it. A 10 s watchdog only covers a main window that never reports a first
  frame. If cloaking isn't available, the window is shown directly. Splash problems are logged and never stop
  the app.
- **Timings** are logged under `Startup`: when the splash reached the screen and when the window was revealed,
  both measured from process start.

## Rendering, fonts and lifetime

- **Text:** Inter (UI) and JetBrains Mono (numbers and technical values) ship embedded in the assembly as
  `Resource`s (SIL OFL 1.1; licence texts ship next to the app); 1.9.0 shipped Outfit instead and 1.9.1 put these
  back. `TextFormattingMode="Display"` with fixed hinting and ClearType hints on opaque cards keeps small text sharp;
  custom-drawn chart text uses `FormattedText` in Display mode.
- **Animation rate:** WPF animates at 60 fps unless told otherwise, so `App` raises
  `Timeline.DesiredFrameRate`'s default to the fastest attached display (60–240 Hz, read with
  `EnumDisplaySettings`). The rate is a request, not a guarantee: WPF composites in software and the DWM still
  decides what reaches the screen. Number tweens stay at 60 fps because each tick re-lays-out a `TextBlock`.
- **Page cache:** `PageHost` keeps one view per page view model, so navigating back is instant. A page that is not
  shown is unloaded, which detaches every chart's event handlers (`Loaded`/`Unloaded` symmetry); charts
  re-attach when the page returns.
- **Memory:** history is a bounded ring per metric (12 bytes per point, one hour). Bound immutable items derive
  from `StaticRecord`/`StaticItem`, so WPF uses its weak event path for them. Settings › Diagnostics shows the
  process working set, the managed heap and the handle count so growth is visible.

## Updates

`GitHubReleaseClient` lists releases from `api.github.com`. This is anonymous: the 60 requests per hour
limit is far above Coreloom's check frequency. `UpdatesViewModel` runs the whole flow as a small state machine
(`Idle → Checking → UpToDate | Available → Downloading → Ready → Installing`, plus `Failed` and `NotConfigured`).

1. **Check** (20 s after start, then every 6 h when the chosen frequency says a check is due, or on *Check for
   updates*): pick the newest non-draft release, skipping pre-releases unless the user opted in and skipping a
   version the user chose to skip.
2. **Download** (automatic when *Update automatically* is on, or as the first half of *Install update*): with HTTP
   range resume, into `%LOCALAPPDATA%\Coreloom\Updates` (`Data\Updates` for a portable copy). Copies installed
   with the installer download the `-Setup.exe` asset; every other copy (portable or just unzipped) downloads the
   `-Portable.zip` asset (`IUpdateInstaller.PackageKind`).
3. **Verify:** SHA-256 against `SHA256SUMS.txt` from the same release (constant-time comparison). The verified
   release is saved as `pending-update.json` next to the download, and its hash is recorded under
   `HKLM\SOFTWARE\Coreloom\Updates` (`IUpdateTrustStore`; each non-installed copy uses its own
   `Copies\<folder id>` subkey). The downloads folder is writable by the user, so after a restart only the HKLM
   hash, which needs administrator rights to change, makes the file trustworthy.
4. **Install** when the user clicks *Install update* (Settings or the tray; it downloads first when needed), when
   Coreloom next starts, or while it sits in the tray and the PC is idle (no input for 15 minutes, CPU and GPU
   quiet for 10; see `UpdateInstallPolicy`). Right before installing, the download is hashed again and held open
   read-only (`VerifiedPackage`), so the file that was checked is the file that runs or is unpacked.
   - **Installed copies:** Coreloom starts the installer with `UpdateInstallOptions` (`/SILENT` or
   `/VERYSILENT`, `/SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /UPDATE=1`, and `/MINIMIZED=1` for a
   background install), then exits. Inno Setup replaces the files and relaunches Coreloom with `--updated`
   (and `--minimized`). If Setup can't finish, it rolls back and starts the old version with `--update-failed`,
   which stops automatic attempts for that version; automatic attempts are also capped at two.
   - **Portable and other copies** (`FolderUpdate`): the zip is unpacked into `.coreloom-update\new` inside the app
     folder (zip-slip, size and link checks; it must contain `Coreloom.exe` and `Coreloom.dll`). Coreloom starts
     that new `Coreloom.exe --apply-update --wait-for <pid>` (plus `--minimized --quiet` in the background) and
     exits. The helper shows the splash ("Updating Coreloom to …"), waits for the old process, takes the
     single-instance lock, moves each file it replaces into `.coreloom-update\backup` and copies the new one in
     (`Coreloom.exe` last, locked files retried for a few seconds). It never touches `Data\` or `portable.txt`. On
     any failure every change is undone. It then starts `Coreloom.exe --updated` (or the old version with
     `--update-failed`) and exits; the next start deletes `.coreloom-update` in the background. `--apply-update` is
     a contract between versions: the running version starts the *next* version's executable with it.
5. **After the update:** `UpdateSettings.RecordLaunch` notices the newer version, the window shows an
   *Updated to …* banner, and *Settings → Updates* shows *What's new in this version* from the saved notes. When
   the update left no notes behind (installed by 1.0.0's updater, which predates all this, or by hand), they are
   fetched once from the release for the running version's tag. Downloads of finished versions are deleted.

`ReleaseNotesSummary` turns a release's Markdown notes into that short summary: the opening sentence plus up to
five bullets (from a *Highlights* section, else the Keep a Changelog sections, tagged New/Improved/Fixed),
each cut to its bold lead and first sentence. The update UI never sends users to GitHub to get a new version. The
repository is embedded at build time as
`AssemblyMetadata("UpdateRepository")`. A build without it simply has no update checks.

## Extending

- **New sensor source:** add an `ITelemetryProvider` (see CONTRIBUTING.md).
- **FPS / frame times:** a future `Coreloom.PresentMon` provider based on ETW. It needs administrator rights
  or membership in *Performance Log Users*, so it belongs behind an explicit opt-in.
- **Other GPU vendors:** AMD and Intel GPUs already flow through LibreHardwareMonitor's mappings. A native
  ADLX or IGCL provider could be added with a higher priority, the same way NVML outranks
  LibreHardwareMonitor for NVIDIA.
