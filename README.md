# Coreloom

<p align="center">
  <img src="assets/readme/coreloom-hero.webp" width="100%" alt="Coreloom on Windows and, in front, on a Mac: one background across the window, the sidebar and every card frosted glass on it, with the Overview's gauges, charts and System health">
</p>

A native hardware monitor for **Windows 11 and macOS** with a calm, modern dashboard: live GPU, CPU, memory,
storage and network telemetry, animated charts with up to an hour of history, a gaming hub, benchmarks, smart
clean-up, threshold alerts, a tray or menu bar icon and verified in-app updates.

Coreloom **reads** your sensors and changes nothing on its own: your graphics card's clocks, power limit and fans
change only when you choose a tuning, it never sets a voltage or touches firmware, never installs drivers or services,
and never sends your data to the internet. New in 2.0.2: on Windows with an NVIDIA card, **four tuning
presets that all aim for your score target**, two of them **undervolts** that look for it on less power, each found and
**proven on your own card** with the watts it draws beside its score, in a new layout; and ten Game Boost switches in even
tiles. Since 2.0.1: the in-game overlay on Windows has a **Compact** and an
**Expanded** view, with your **real FPS** under frame generation, the resolution the game renders at, what the game takes
of your processor and memory, and what fills its graphics memory. Since 2.0.0: **Overclocking & Undervolting** is back on Windows (NVIDIA),
rebuilt around a **score target**, a long stability test before you play, and a stabilizer that steps back one notch
only when the card itself fails. Since 1.9.9: **go back to an earlier version** from *Settings › Updates › Other versions* (checked
like any update, with your settings kept), and the Processor page's health card speaks of **your cooler** (a liquid
cooler's pump and radiator fans, not a "CPU fan"). Since 1.9.8: FPS counts each frame once (test presents and presents made inside another present are left
out) and the in-game overlay sits in the Game Boost banner. Since 1.9.7: the in-game overlay back in its own window
(drawing it inside games is an experimental switch, off). Since 1.9.6: *Maximum graphics card performance* back in Game
Boost (Windows); since 1.9.5, an input latency reading; since 1.9.4, eight new Game Boost
helpers on the Mac (High Power Mode that follows your games, memory, heat, the cores, MetalFX, your displays, Rosetta 2
and background apps), a card glow that fades out, and icons centred in their tiles; since 1.9.3, a new picture of the
PC on the Overview and a slider for the grain over the gradients; since 1.9.2, choose what
the sidebar is made of and how much shadow and blur it has; since 1.9.0, cards of dark glass with a hairline rim, a
deeper blue, and pages that settle into place as you open them. Since 1.8.2, your own background shows behind the frosted glass, and since 1.7.0
your computer's readings live on your phone, over your own network ([Coreloom on your phone](#coreloom-on-your-phone)).

## Download

<p align="center">
  <a href="https://github.com/jerryubah/Coreloom/releases/latest/download/Coreloom-macOS-Apple-Silicon.dmg"><img src="assets/readme/download-mac-apple-silicon.svg" width="340" alt="Download for Mac: Apple silicon (M1 and later), macOS 14 or later"></a>
  <a href="https://github.com/jerryubah/Coreloom/releases/latest/download/Coreloom-macOS-Intel.dmg"><img src="assets/readme/download-mac-intel.svg" width="340" alt="Download for Mac: Intel processor, macOS 14 or later"></a>
  <a href="https://github.com/jerryubah/Coreloom/releases/latest/download/Coreloom-Windows-Setup.exe"><img src="assets/readme/download-windows.svg" width="340" alt="Download for Windows: Windows 11, 64-bit installer"></a>
</p>

<p align="center">
  <a href="https://jerryubah.github.io/Coreloom/"><b>Website</b></a> ·
  <a href="../../releases/latest">All files and checksums</a> ·
  <a href="#install">How to install</a> ·
  <a href="CHANGELOG.md">What's new</a>
</p>

Each button downloads the newest version. Once installed, Coreloom keeps itself up to date: *Check for updates*
(the Coreloom menu on a Mac, *Settings › Updates* on Windows) installs a new version in place.

> **Project status:** Coreloom for Windows has been released since 1.0.0 and runs every day on Windows 11 with
> an NVIDIA GeForce RTX 5090 and an AMD Ryzen 9 9950X3D. **Coreloom for Mac** is new in 1.6.0: every build is
> built, packaged, opened page by page and photographed on GitHub's Apple silicon and Intel Macs, which are
> virtual machines without temperature, power or fan sensors, so readings from real Mac hardware are the part
> least tried so far. If a sensor reads wrong, please [open an issue](../../issues) with a diagnostic report
> attached (*Settings › Diagnostics › Export diagnostic report*, or [CoreloomDiag](#diagnostics-coreloomdiag) on
> Windows). **Coreloom on your phone** is new in 1.7.0 (its Overlay tab in 1.8.0): its pairing, encryption and
> pages are tested against the real server in a phone-sized browser and on GitHub's Windows and Mac machines, but
> not yet on a real iPhone or Android phone, or with a real game's frame rate on the phone. [docs/VERIFICATION.md](docs/VERIFICATION.md) lists what has and hasn't been verified.

---

## Features

<p align="center">
  <img src="assets/readme/coreloom-backgrounds.webp" width="100%" alt="The same Coreloom window over three backgrounds, side by side: Coreloom's gradient, the Aurora picture and the Dunes picture, each showing through the frosted cards">
</p>

- **Design.** Inter for the interface and JetBrains Mono for readings; cards of dark glass with a hairline rim (1.9.0)
  over one background across the whole window (1.8.2), with smooth squircle corners; cards with data glow in their own
  color, and their edge glows in that color under the pointer; a deeper blue accent (1.9.0) on the switches; motion
  with a purpose (1.9.0): a page blurs away and the next rises in card by card, a chart draws its line, the title types
  itself in; banners lit softly from their top edge with a dial in their own tile (1.8.3); tick-ring gauges with a
  gradient, the memory and drive rings too (1.9.2); buttons in light glass or your accent (1.9.2); temperatures shown like a thermometer (blue when cool through to red when hot); a near-black dark mode;
  liquid toggles; quick search with live results (Ctrl+K); eased scrolling everywhere; and a dark-mode app icon, on
  Coreloom's shortcuts too. Windows starts with a splash of flowing ribbons of blue light.
- **Your background (1.8.2).** *Settings › Appearance › Background*: eight dark colors (or any color), eight dark
  gradients (Coreloom's own follows your accent color), six pictures drawn for Coreloom (Silk, Aurora, Nebula, Dunes,
  Bloom, Light trails) or a picture of your own, under a frosted layer with *Picture opacity* and *Frosted glass blur*
  sliders; or the desktop through the window (Mica on Windows 11, Translucent on a Mac).
- **Your sidebar (1.9.2).** *Settings › Appearance › Sidebar*: a solid color, liquid glass, frosted glass (the
  standard) or a translucent blend with your background, with *Drop shadow* and *Blur strength* sliders.
- **Gradient noise (1.9.3).** *Settings › Appearance › Gradient noise*: the fine grain over the lit banners, the speed
  tests and *What's new* (and the whole window on a Mac), from none to twice the standard.
- **Overview dashboard.** A header for your PC: motherboard, graphics card and key specs next to a rendered PC whose
  lighting color you choose (blue, purple, red, green, rainbow or your accent) and whose fans turn with your real fan
  speeds; or a render of your own build. Six summary cards (GPU utilization, GPU
  temperature, CPU utilization, CPU temperature, RAM, GPU power), each with a radial gauge, a sparkline,
  threshold colors and min/max/avg. Every gauge and usage ring uses one color scale: green when idle or cool, blue
  in the normal range, orange when heavy and red at the limit, gliding from one to the next as the value moves.
  Below them are large charts and memory, storage and network panels, all on one grid: drag a card to move it and
  drag its corner to resize it. *Customize* opens a card right on the Overview to show or hide the PC picture, pick
  its lighting, and hide and reorder cards; the layout is saved.
- **Gaming.** A tab with your installed games (Steam, Epic Games, GOG, Xbox, Ubisoft Connect, EA app, Battle.net,
  Riot) as cards or a grid of covers (a game without a picture on your PC gets one from its store or Steam
  automatically), with search, sorting and *Play*; **games added by hand** (*Add game*: pick the .exe, give it a name,
  a picture or the program's icon, and change or remove it later), which are recognised and monitored like the
  rest; ten boosts in even tiles (2.0.2; the Ultimate Performance power plan and the driver's maximum performance mode
  are gone, and what they changed is put back once): switches for hardware-accelerated GPU scheduling, Game Mode,
  windowed-game optimizations, Game Bar background recording, G-SYNC for fullscreen and windowed games, a 10 GB / 100 GB /
  unlimited NVIDIA shader cache, **keeping shader caches** (Windows' automatic maintenance stops deleting the DirectX
  shader cache; the boost shows how much is cached and when a new driver resets it), **CPU cache optimization**
  (1.8.5: on a processor with more than one L3 cache, such as a two-CCD Ryzen, it keeps background apps like browsers,
  chat and launchers' web helpers off the cores whose L3 cache your game uses, and gives them every core back when the
  game closes), **intelligent VRAM management** (it watches the graphics memory of the game you play and recommends a
  texture setting per game) and **intelligent CPU core scheduling**, each with its switch, saying what it helps with
  and how to use it (or *Boost now* for all of them); the banner shows whether variable refresh (VRR) is on; core scheduling knows which cores suit games (the 3D V-Cache CCD of a multi-CCD
  Ryzen X3D such as the 9950X3D, or a hybrid processor's performance cores), shows where the game you're playing runs,
  checks AMD's chipset driver, Game Mode and the power plan it depends on, and keeps a game on chosen cores only after
  an A/B test in that game shows a clear gain and you keep it, never against AMD's own scheduling. (The frame limiter
  and adaptive frame pacing were removed in 1.8.4; a limit already in the NVIDIA driver shows there as Max Frame Rate.
  1.8.4's DirectStorage check made way for CPU cache optimization in 1.8.5.)
- **Overclocking & Undervolting** (2.0.0, Windows, NVIDIA). On the Gaming page: a **score target**, the GPU benchmark
  score you want, and **four presets that each reach for it their own way** (2.0.2). *Quiet undervolt* looks for the
  least power that does it, *Efficient undervolt* saves less power with gentler settings, *Balanced overclock* is the
  smallest overclock at your card's own power limit, and *Performance overclock* goes on to the most your card holds.
  Coreloom warms the card up, then raises the core and memory clocks in turns (30 and 250 MHz a step), checking each
  step with its stress test and measuring it with the Benchmarking page's own benchmark; a step that doesn't make the
  card faster isn't kept, and an undervolt gets 5 % more power only when its offsets have nothing left to give. The
  result gets a **long stability test** (an hour by default, or 30 minutes or 2 hours) with every answer checked and the
  driver watched, then three runs with the card hot. What passes is **Proven**: the preset shows its score and its
  watts under full load, applies at once from then on, and comes back after Windows restarts. The **stabilizer** steps
  back one notch only when the card itself fails (a driver reset, a game crashing inside NVIDIA's graphics driver or
  losing its graphics device, the PC stopping with a graphics error or in the middle of a game); other crashes are
  logged as *not the overclock* and change nothing, and every step is in the activity log with *Undo*. **Curves & fans**
  has the voltage/frequency curve, your own offsets, power limit and clock cap (saved as **your own presets**, checked
  for 20 seconds when applied) and a **fan curve**. Coreloom never sets a voltage: the card's firmware keeps choosing it
  from its curve, and the power limit stays inside the range the firmware allows. No card is guaranteed a score: how far
  one overclocks or undervolts differs from chip to chip, and a preset that can't reach the target says how close it
  got. AMD and Intel cards aren't supported, most laptops' drivers don't allow tuning, and the Mac has no tuning (macOS
  doesn't allow it).

  <img src="assets/readme/coreloom-tuning.webp" width="100%" alt="Overclocking and Undervolting on Windows for an RTX 5090: the banner with the score on a dial, the target and the stock score marked on it, then four presets found for a target of 400,000 with their scores and watts, and the stabilizer (sample values)">

  <sub>The picture shows sample values. What your card reaches, and on how much power, is its own.</sub>

- **Benchmarking.** A CPU benchmark (eight tests of everyday and demanding work — compression, text processing,
  cryptography, navigation, ray tracing, machine learning, a photo filter and physics — on one core and on every
  thread, for a single-core and a multi-core score) and a GPU benchmark (two graphics tests and three compute tests on
  Coreloom's own off-screen Direct3D 11 device, for a GPU score with graphics and compute parts). The cards show your
  latest run; every result is saved, with a **Best** badge on your highest CPU and GPU scores in the list; open one for each test, the clocks, temperatures, power and
  voltages during the run, and what they say about overclocking (Precision Boost Overdrive, a raised graphics power
  limit, clocks past the rated maximum). A **stress test** loads the processor, the graphics card or both for up to an
  hour, checks every answer for calculation errors and passes at 97 % stability, like 3DMark's. Scores are Coreloom's
  own scale (GPU scores land in the hundreds of thousands on high-end cards, like Geekbench's GPU scores); nothing is
  overclocked or changed.
- **In-game overlay.** Your frame rate, frame times and hardware on top of your games, measured from Windows' graphics
  events, in a click-through window. Three views (Windows, 2.0.1), each with its own choice of readings:
  - **Compact**: your frame rate and the real one under frame generation (*DLSS 2×*), the rendered and shown resolution,
    frame time, 1% low and a smooth frame-time graph.
  - **Expanded** adds 0.1% low and the longest frame of the last minute; rows for the graphics card, processor, memory
    and the game (its processor share, busiest thread and memory); what fills its graphics memory; Windows' budget for
    it; and its pipelines. Ctrl + the hotkey switches between the two while you play.
  - **Lines**: the overlay as it was up to 2.0.0.

  Suggestions (what holds the frame rate back, and one thing to change) are off until you turn them on. *Draw inside
  games* (1.9.6, experimental and off since 1.9.7 because some games crashed with it) draws the overlay inside 64-bit
  DirectX 11 and 12 games without anti-cheat instead, a minute after they start, as Steam's and MSI Afterburner's
  overlays do; any game closing unexpectedly with it inside turns it off again. A frame limit in the NVIDIA driver is a
  dashed line on the graph. FPS counts each frame once: since 1.9.8 a "test" present (which only asks whether the window can be shown) and a present made inside another one
  (a layer such as ReShade handing the frame on) aren't counted again, the way Intel's PresentMon counts. Since 1.9.5:
  **Input latency** (NVIDIA's PC Latency in Reflex games, else from your keys and mouse to the screen), measured by
  Intel's PresentMon, which ships with Coreloom and runs only while it's shown (and for the real FPS of games with FSR
  or XeSS frame generation). The frame counter asks Windows only for the present events, the graph redraws at most 60
  times a second, the overlay never takes turns with a game for the top of the screen, and it steps aside over exclusive-fullscreen
  games (unless you ask for it there), since a window over such a game can throw it out of fullscreen. Turned on
  from the Gaming page (since 1.9.6; the Graphics page before) or with a hotkey (End by default); choose what it shows (each line in its own size), where
  (nine places, fine-tuned X/Y, or a place per game), its size (Small, Standard, Large or your own scale, following
  your screen's resolution), and its text, colors, opacity and corners. *Move on screen* (or Shift + the hotkey) lets
  you drag it in the game and resize it by its corner; where you drop it is kept.

  <img src="assets/readme/coreloom-overlay.webp" width="100%" alt="The in-game overlay's Expanded and Compact views with a sample game: 118 FPS and 59 real FPS with DLSS 2×, 2560×1440 to 3840×2160, the frame-time graph, lows, readings of the graphics card, processor, memory and game, and what fills its graphics memory">

- **Health cards** on the Overview, Graphics, Processor, Memory and Storage pages: Excellent, Good or Needs attention,
  from the last minute of temperatures, clock slowdowns, fans, memory and commit charge, free space and drive wear,
  with the reasons. On Windows the Processor card has a **Cooler** choice (*Automatic*, *Air cooler*, *Liquid
  cooler*, since 1.9.9): a liquid cooler shows its pump, radiator fans and coolant temperature when the board reports
  them (a stopped pump needs attention even when the processor is cool), or, on one cable like Arctic's Liquid Freezer
  III, the cooler's speed on the CPU fan header. With a pump header that turns, Coreloom finds the liquid cooler by
  itself.
- **Smart Optimize.** One Smart Scan finds junk files (temporary files, browser and shader caches, crash reports,
  Windows Update leftovers, the Recycle Bin), checks Microsoft Defender's protection and threats, memory use and
  startup apps; one click then cleans up, removes threats, frees memory and refreshes the network cache. Each part
  has its own card too: pick what to clean, run a quick scan or update definitions, free up RAM (with every process
  listed: memory before and after and what was reclaimed, or why it was skipped or failed), turn startup apps off and
  on, flush DNS or optimize drives.
- **Devices.** A page with your Bluetooth devices as cards (type icon, connected indicator, battery where reported,
  Connect and Disconnect, which also brings back headphones that switched to your phone) and the devices plugged in by
  USB or display cable, grouped by type on the same grid as the Bluetooth cards, with *Eject* for drives and driver problems flagged. Bluetooth can be turned
  on and off there, and *Pair a new device* opens Windows' Bluetooth settings. Any Bluetooth device can be renamed
  (the pencil on its card, or right-click); the name is kept in Coreloom, and Windows keeps the device's own.
- **Drivers** (1.8.6). Every device's driver, grouped and labeled (Graphics, Audio, Network, Bluetooth, Storage, USB,
  chipset and system…) with its maker, version and date; Windows' own drivers hidden until you show them. *Check for
  updates* asks Windows Update for your devices' drivers, NVIDIA for a newer graphics driver (its Game Ready driver,
  installed silently, or the NVIDIA app opened instead) and checks the DirectX runtime's files older games need; tick
  the ones you want, or all of them, and *Update*.
- **Applications** (1.8.6). Every installed app (desktop and Microsoft Store) with its size, publisher and install
  date, filters for desktop, Store and startup apps, sorting and search; startup apps have their switch on their line,
  and *Uninstall* asks first, then runs the app's own uninstaller.
- **Drive speed test** on the Storage page: sequential and random read and write speeds (like CrystalDiskMark) on a
  temporary file that is deleted afterwards.
- **Internet speed test** on the Network page: download, upload, ping and jitter against Cloudflare's speed test
  servers, with a live gauge.
- **Detail pages** for the GPU, CPU, memory, storage and network:
  - per-thread CPU graphs and a per-core table, boost and performance-limit (throttling) readings, and the
    processor's CPUID details (instruction sets, boost, preferred cores);
  - on AMD Ryzen: architecture and codename, PPT, TDC, EDC, SoC power and voltage, fabric and memory clocks where the
    processor reports them (and why not where it doesn't), AMD's stock power limit, whether PBO looks on, and
    Curve Optimizer, Eco mode and manual tuning shown as unavailable with where to change them (read-only);
  - top processes;
  - SMBIOS memory modules;
  - per-disk activity, temperature and volumes;
  - per-adapter traffic.
- **Vendor marks.** The CPU and GPU names carry a vendor mark. Coreloom shows the official NVIDIA, AMD or Intel
  logo if you add the files (see [assets/vendors/README.md](assets/vendors/README.md)) and a plain-text badge
  until then.
- **Performance History.** Compare up to six metrics on stacked, time-aligned charts with synchronized hover.
  Choose a 60 s, 5 min, 15 min or 1 h window and export to CSV.
- **Honest data.** Every value is labelled *measured* or *derived*, along with its source (NVML, Windows
  performance counters, LibreHardwareMonitor…). Missing sensors say why they're missing. Nothing is
  estimated or faked.
- **Charts.**
  - Smooth GPU-composited rendering.
  - M4 min/max downsampling, so peaks never disappear.
  - Monotone curves that don't overshoot.
  - Pause/freeze and a reduced-motion mode.
- **Desktop integration.**
  - An animated 16:9 startup splash (flowing light, a loading bar that moves with each startup step) that fades
    into the dashboard as soon as the window has painted (skipped when Coreloom starts in the tray; follows
    reduced-motion settings).
  - Dark and light themes with a custom accent color.
  - Mica, Snap Layouts and a collapsible sidebar.
  - A tray icon with a live tooltip, start with Windows (elevated through Task Scheduler, so no prompt at
    sign-in), minimize/close to tray, and single instance.
- **Alerts.** Per-metric rules with a sustain time, hysteresis and a cooldown, delivered as Windows
  notifications.
- **Automatic updates.** New versions come from GitHub Releases with no token needed.
  - Installed and portable copies alike download updates in the background and install them the next time
    Coreloom starts, while the PC is idle, or right away with *Install update*, which closes Coreloom, installs
    the new version over the old one and opens it again. *Settings → Updates* has *Check for updates*, the
    on/off switch and a short *What's new* summary of each release.
  - A badge in the sidebar and a notification say when a new version is available or ready.
  - Downloads can resume and are SHA-256 verified before anything runs. Files are replaced only after Coreloom
    has exited, by the installer or (portable copies) by the new version, and a failed update is rolled back.
  - **Other versions** (1.9.9): *Settings → Updates* lists every version from 1.6.0 this copy can install, to go back
    to an earlier one or install a particular one. It asks first, then downloads and verifies it like an update.
    Going back skips the newest version so automatic updates don't reinstall it (*Check for updates* still offers it),
    and the settings the older version doesn't know are kept and put back when you return to 1.9.9 or newer.
- **Low overhead.** Coreloom polls on a dedicated thread and does no UI work while minimized or covered by a game.
  While a game is in front it reads sensors less often (every 2 s by default; 1 s, 2 s or 5 s), at low priority, and
  gives the game priority; the refresh interval otherwise is yours to choose (0.25 s to 5 s). *Settings › Diagnostics*
  shows its own CPU and memory use, and what each part costs: sensor reading, the window, the overlay's graph and
  frame counter.
- **Logs.** *Settings › Logs* (or *Open logs* on the memory card) shows Coreloom's log with timestamps, search, a
  level and category filter, and copy and open-folder buttons.

### The product film

<p align="center">
  <img src="assets/readme/coreloom-film.avif" width="100%" alt="Coreloom 1.9.2 product film: a PC and a Mac rise out of the dark, then the Windows dashboard, the Mac app with readings in its menu bar, a background behind frosted glass and a liquid glass sidebar, Game Boost with twelve boosts on Windows and four on a Mac, the in-game overlay, benchmarks, Smart Optimize, Coreloom on your phone and what Coreloom never does">
</p>

Made with Coreloom 1.9.2 on Windows, a Mac and a phone (sample readings). Silent, 1:30, it loops.

## Coreloom for Mac

Coreloom for Mac is the same app as on Windows, built for macOS 14 Sonoma and later on Apple silicon and Intel:
a native Mac window (an Avalonia interface on macOS's own AppKit and Metal), the same view models and engine, and
macOS's own sources for every reading. What changes on a Mac:

- **Readings.** Apple silicon's performance and efficiency cores and their clocks, the GPU's load, renderer and
  tiler, the Neural Engine's and the whole Mac's power (IOReport), temperatures and fans (the SMC and the HID
  temperature sensors), memory pressure with app, wired and compressed memory and swap, batteries, drives and
  network. Memory is shown in binary units like Activity Monitor, storage in decimal units like Finder.
- **A picture of your Mac** in the Overview header (MacBook, iMac, Mac mini, Mac Studio or Mac Pro), lit in the
  color you choose. A MacBook or iMac shows your own desktop picture on its screen (*Customize › Show my desktop
  picture on the screen*), and a MacBook's keyboard catches the screen's light. No Apple logo is drawn.
- **Menu bar and Dock.** A menu bar item with live readings, Pause, Settings and Quit; closing the window keeps
  Coreloom in the menu bar (and, if you like, out of the Dock); *Open at login* is a standard login item.
  *Settings › Menu bar* also puts the readings you pick in the menu bar itself, each as its own item (processor and
  graphics load, memory, temperatures, the fastest fan, network, storage, battery, power), with its name and a slim
  bar if you like. A full
  app menu with the usual shortcuts (⌘, for Settings, ⌘1–⌘9 for the pages, ⌃⌘S for the sidebar) and a native
  About panel.
- **Gaming.** Your Steam, Epic Games and Applications-folder games with Play, plus the switches that matter on a
  Mac: Game Mode (macOS turns it on for full-screen games), full power on the charger (Low Power Mode off, High
  Power Mode on where the Mac has it) and keeping the Mac awake while a game runs. Since 1.9.4, eight of Coreloom's
  own, each with *Details*: **High Power Mode automation** (on the charger while a game or a long graphics workload
  runs, your setting back after), the **unified memory pressure guard** (pressure, compression, swap and the apps to
  quit), the **thermal headroom optimizer** (heat, clocks and fans over a session), the **performance core workload
  monitor** (who uses the performance cores, at which QoS priority, and what competes with your game), the **MetalFX
  graphics optimizer** (which games use MetalFX upscaling, frame interpolation or denoising, and what to turn on),
  the **ProMotion & display pipeline optimizer** (refresh, HDR, resolution and colour depth of each display), **native
  Apple silicon detection** (games and apps under Rosetta 2) and the **background application governor** (quit the
  apps you pick for a game, reopened when it ends). Metal's shader caches are listed, and a macOS update that resets
  them is pointed out.
- **The in-game overlay** shows Coreloom's readings over full-screen apps and games (⌥⌘O by default; set it up on
  the Graphics page). Nothing is added to games, so it shows Coreloom's readings rather than a frame rate (macOS
  doesn't let other apps measure one).
- **Benchmarks** on Metal: the same CPU benchmark, the GPU benchmark's graphics and compute tests on Metal, and
  the stress test.
- **Smart Optimize** for macOS: app caches, logs, temporary files, Xcode's build files, shader caches, old
  installers in Downloads and the Trash; XProtect, Gatekeeper, System Integrity Protection, FileVault and the
  firewall; freeing inactive memory (macOS's `purge`); login items (launch agents); and refreshing the DNS cache.
- **Devices.** Bluetooth accessories with their batteries (Apple's own report them), names you give them,
  connect and disconnect, the Bluetooth switch, and USB, Thunderbolt and display devices with *Eject* for drives. macOS asks once whether
  Coreloom may use Bluetooth, when you click *Allow Bluetooth*.
- **Updates.** The same verified updates: the new version is downloaded, checked against the release's
  SHA-256 checksums and its code signature, and swapped in after Coreloom quits (the old copy is put back if
  anything fails).
- **No administrator rights.** Coreloom for Mac runs as you, with no helper, kernel extension or driver. The few
  changes that need your password (freeing memory, the DNS cache, the power mode) ask through macOS's own
  dialog, and only when you click them. *High Power Mode automation* asks once, to add a single sudoers rule that
  lets Coreloom set the charger's power mode (`pmset -c powermode 0, 1 or 2`) and nothing else; turning it off
  removes the rule.

## Coreloom on your phone

<p align="center">
  <img src="assets/readme/coreloom-phone.webp" width="100%" alt="Coreloom on a phone: the Overview with GPU and CPU gauges, the Overlay tab with a game's frame rate, frame-time graph and readings, and the Processor page with every core in the light theme">
</p>

New in 1.7.0: your PC's or Mac's readings live on your phone, over your own network. Turn it on in
*Settings › Connect*, point your phone's camera at the QR code there, and Coreloom opens in the phone's browser,
already paired. No app store, no account, no cloud.

- **Pair once.** Scan the QR code, or type the address shown in *Settings › Connect* into the phone's browser and
  enter the six-digit pairing code. *Add to Home Screen* (Share › Add to Home Screen on an iPhone, ⋮ › Add to Home
  screen on Android) keeps an icon that opens Coreloom full screen whenever you're on the same network.
- **The same dashboard.** An Overview with the GPU and CPU gauges, the health check and the summary cards, then
  Graphics, Processor (every core), Overlay and More (memory, drives, network, battery and your computer's specs),
  with two-minute live charts, in Coreloom's dark and light themes.
- **Your in-game overlay on your phone** (1.8.0). The Overlay tab shows the game in front, its FPS and frame-time
  graph, and the readings the in-game overlay shows, even when that's turned off; choose more readings there (they
  stay on the phone), or go full screen to keep it beside your monitor with the screen on. A Mac can't measure
  another app's frame rate, so there it shows readings only.
- **Updates.** When your computer has a newer Coreloom, the phone says so in a bar at the top.
- **Paired phones** are listed in *Settings › Connect* with when each last connected; *Remove* unpairs one, and a
  phone can forget your computer from its own *More* page.
- **Private.** Connect is off until you turn it on, answers only on private networks such as your home Wi-Fi, and
  only phones you've paired. Pairing is a one-time key exchange (P-256), every reading is encrypted
  (AES-256-GCM) between your computer and your phone, and nothing goes through the internet or any server. Phones
  can only look: nothing on your computer can be changed from a phone. Pairing is open only while
  *Settings › Connect* is showing, and each code works once.
- **On Windows,** turning Connect on adds one firewall rule, *Coreloom Connect*, for private and domain networks
  (never public ones), and turning it off removes it. If your Wi-Fi is set to *Public*, Settings › Connect says so.
  **On a Mac** nothing needs allowing, unless the macOS firewall is on, in which case macOS may ask once.

How it works is in [src/Coreloom.Phone/README.md](src/Coreloom.Phone/README.md).

## What Coreloom reads, and from where

| Area | Source | Administrator needed? |
|---|---|---|
| NVIDIA GPU: utilization, temperature, clocks, VRAM, power and limit, fan %, P-state, clock-limit reasons, encoder/decoder, PCIe | **NVML** (ships with the NVIDIA driver) | No |
| GPU hot spot, memory junction, fan RPM, voltage (not in NVML) | LibreHardwareMonitor (NvAPI) | No |
| AMD / Intel GPUs | LibreHardwareMonitor | Usually no |
| CPU total and per-thread utilization, effective clock, boost, performance limit | Windows performance counters (PDH) | No |
| CPU family, model, instruction sets, boost and preferred-core support | The CPUID instruction | No |
| CPU temperatures (Tctl/Tdie, CCDs), package power, per-core clocks | LibreHardwareMonitor via the **PawnIO** driver | **Yes**, plus PawnIO installed |
| AMD Ryzen PPT, TDC, EDC, SoC power and voltage, fabric/memory clocks, SoC and I/O die temperatures (where LibreHardwareMonitor knows the processor's SMU table: some Ryzen 2000 APU, 3000, 5000 and 7000/9000 desktop firmware) | LibreHardwareMonitor via PawnIO (SMU power table, SVI2 telemetry) | **Yes**, plus PawnIO installed |
| Motherboard fans, voltages, temperatures (Super I/O) | LibreHardwareMonitor via PawnIO | **Yes**, plus PawnIO installed |
| Memory usage, commit, modules | Windows APIs + SMBIOS | No |
| Disk activity, capacity, volumes, NVMe temperature | PDH + storage IOCTLs (query-only handles) | No; some drives report temperature only to administrators |
| Network throughput | Windows network statistics | No |
| Bluetooth devices, adapter state, battery levels | Windows Bluetooth APIs (WinRT) and the device tree | No |
| Wired devices (USB, displays, Thunderbolt) | Plug and Play device tree (configuration manager) | No |
| Installed games and their pictures | The launchers' own files (Steam `libraryfolders.vdf`, app manifests and library picture cache; Epic manifests; GOG and Xbox game folders) and Windows' installed-apps list; for games without a picture, Epic's catalog pictures or Steam's public store | No |
| GPU scheduling, power plan, Game Mode, windowed-game and Game Bar settings | Windows: the graphics kernel (D3DKMT), the registry values Windows Settings uses, `powercfg` | Changing GPU scheduling: **yes** |
| NVIDIA frame limit (read only), shader cache size, power management mode (maximum performance), G-SYNC, driver version | **NVAPI** driver settings (the store the NVIDIA Control Panel uses) and display info | Changing them: **yes** |
| Overclocking & Undervolting (2.0.0): clock offsets, clock cap, power limit, fans | **NVML**: `nvmlDeviceSetClockOffsets` (or `SetGpcClkVfOffset`/`SetMemClkVfOffset`), `SetGpuLockedClocks`, `SetPowerManagementLimit` inside its constraints, `SetFanSpeed_v2`/`SetDefaultFanSpeed_v2`; the voltage/frequency curve read through NVAPI; the score from Coreloom's own GPU benchmark; driver resets, game crashes and unexpected restarts from the System and Application event logs | **Yes** |
| Frame rates in the overlay | A real-time Event Tracing for Windows session with DXGI's and Direct3D 9's present start and stop events only (since 1.9.5; stops since 1.9.8, to leave out presents made inside another present) | **Yes** |
| Real frame rate under frame generation (2.0.1) | NVIDIA's PC Latency markers, which Reflex games write to Event Tracing for Windows; Intel PresentMon's frame types for FSR, XeSS and AMD Fluid Motion Frames | **Yes** |
| Rendered and shown resolution, kinds of graphics memory, pipelines (2.0.1) | Windows' own Direct3D 11, Direct3D 12 and DXGI events about the objects the game in front makes, for that program only and never per frame | **Yes** |
| The game's graphics memory and Windows' budget for it (2.0.1) | `D3DKMTQueryVideoMemoryInfo`; where a game doesn't allow it, the *GPU Process Memory* counters | No |
| The game's processor share, busiest thread and memory (2.0.1) | Windows' process list (`NtQuerySystemInformation`) | No |
| Whether a game ships DLSS, FSR or XeSS (2.0.1) | The names of the files in its folder | No |
| The overlay drawn inside games (1.9.6) | Coreloom's overlay DLL (`native/overlay`, MinHook), loaded with a window hook into eligible 64-bit DirectX 11 and 12 games; it draws the overlay's picture from shared memory into each frame before it's presented | **Yes** |
| Input latency (1.9.5) | Intel PresentMon 2.6.0 (bundled, MIT), for the game in front while it's shown: Windows' graphics, display and input events and NVIDIA's PC Latency markers | **Yes** |
| Keeping the DirectX shader cache | The Disk Cleanup handler's `Autorun` value (`VolumeCaches\D3D Shader Cache`) | Changing it: **yes** |
| The processor's cache layout, background apps' cores (CPU cache optimization) | `GetLogicalProcessorInformationEx` (each L3 cache and its cores); the process list by name; `SetProcessAffinityMask` on the listed background apps you run, as Task Manager's *Set affinity* | No |
| A game's graphics memory (VRAM management) | Windows' *GPU Process Memory* performance counters (what Task Manager shows) | No |
| Drivers and their updates | The device tree's driver properties (configuration manager); the Windows Update Agent's driver offers; NVIDIA's public driver lookup; the DirectX runtime's files in System32 | Installing them: **yes** |
| Installed apps, their sizes and startup entries | The Uninstall registry keys (both views, and this account), the Store's package manager, app folders measured; the Run keys and Startup folders | Uninstalling an app for everyone: **yes** |

On a Mac:

| Area | Source | Administrator needed? |
|---|---|---|
| CPU load per core | The kernel's per-processor tick counters (`host_processor_info`, as Activity Monitor) | No |
| Clocks and power of the CPU clusters, GPU and Neural Engine; system power (Apple silicon) | **IOReport** (the counters `powermetrics` reads) | No |
| Temperatures, fans, battery and adapter power | The **SMC** (System Management Controller) and the HID temperature sensors | No |
| GPU memory, renderer and tiler load, Metal device and its cores | The I/O registry (`IOAccelerator`) and **Metal** | No |
| Memory pressure, app, wired and compressed memory, swap | Mach `host_statistics64`, `vm.swapusage`, the memory-pressure level | No |
| Drives, volumes and activity | IOKit (`IOBlockStorageDriver` statistics), `statfs` and the volumes' own properties | No (macOS doesn't share an SSD's wear with apps) |
| Network throughput | The kernel's 64-bit interface counters, named as System Settings names them | No |
| Bluetooth devices and batteries; USB, Thunderbolt and displays | IOBluetooth, the I/O registry and System Information (`system_profiler`) | No (macOS asks once for Bluetooth) |
| Installed games and their pictures | Steam's and Epic's library files, apps in the Applications folder's Games category, and (for games without a picture) Steam's public store | No |
| Game Mode, Low/High Power Mode | macOS's own settings (`pmset`) | Changing the power mode: **your password**, asked by macOS (once, for High Power Mode automation) |
| The Gaming boosts' readings (1.9.4) | The memory-pressure level and swap (`sysctl`), the thermal state (`NSProcessInfo`), each process's time on performance cores and per QoS class (`proc_pid_rusage`), games' program files (read for MetalFX and their processor type), the displays (CoreGraphics, `NSScreen`), the Rosetta flag of running processes, the running apps (`NSWorkspace`) and their GPU time (the I/O registry) | No. Quitting an app asks it as its Quit command would |
| The desktop picture on the Overview's MacBook | `NSWorkspace` (which picture is on the main screen), converted once to a PNG with macOS's `sips` and kept in Coreloom's own folder; never sent anywhere. A picture in Desktop, Documents, Downloads, iCloud Drive or another app's folder is read only after you choose *Show it* in Customize | No (macOS may ask once for those folders) |

**About PawnIO.** Reading CPU temperature and motherboard sensors on modern Windows needs a kernel driver.
LibreHardwareMonitor uses [PawnIO](https://pawnio.eu), a signed, open-source driver. Coreloom **never installs
it**. If you want those sensors:

1. Install PawnIO yourself from its website.
2. Restart Coreloom. It always runs as administrator, so nothing else is needed.

Without it, everything else still works and the affected cards explain what's missing.

## Requirements

- **Windows:** Windows 11 x64, version 23H2 or later (the versions .NET 10 supports). Windows 10 may work, but it
  isn't a supported or tested target. Mica needs Windows 11 22H2 or later.
- **Mac:** macOS 14 Sonoma or later (the versions .NET 10 supports: 14 Sonoma, 15 Sequoia and 26 Tahoe), on Apple
  silicon (M1 and later) or an Intel processor. There is a download for each.
- Nothing else: every download is self-contained and includes the .NET runtime.
- To build from source: the [.NET 10 SDK](https://dotnet.microsoft.com/download). Inno Setup 6 is
  optional and only needed to build the Windows installer.

## Install

### Mac

1. Download the disk image for your Mac: [Apple silicon](https://github.com/jerryubah/Coreloom/releases/latest/download/Coreloom-macOS-Apple-Silicon.dmg)
   (M1 and later) or [Intel](https://github.com/jerryubah/Coreloom/releases/latest/download/Coreloom-macOS-Intel.dmg).
   Not sure which? *Apple menu › About This Mac* says *Chip: Apple M…* on Apple silicon and *Processor: … Intel* on Intel.
2. Open it and drag **Coreloom** onto **Applications**.
3. Open Coreloom from Applications. Coreloom is open source and isn't sold through the App Store or signed with a
   paid Apple developer certificate, so the first time macOS says it *could not verify* Coreloom: click *Done*,
   open **System Settings › Privacy & Security**, scroll down and click **Open Anyway** (then *Open*). macOS
   remembers it; you won't be asked again, and updates installed from inside Coreloom don't ask either.
   (If you prefer the Terminal: `xattr -dr com.apple.quarantine /Applications/Coreloom.app` does the same.)

Coreloom then sits in the menu bar and the Dock. *Coreloom › Check for Updates…* (or the menu bar item) installs a
new version right away; otherwise updates download in the background and install the next time Coreloom starts
or while the Mac is idle.

To verify a download, compare `shasum -a 256 Coreloom-*.dmg` with `SHA256SUMS.txt` from the same release.

**Uninstall.** Quit Coreloom (⌘Q) and move it from Applications to the Trash. Turning off *Open at login* first
removes its login item; otherwise remove it in *System Settings › General › Login Items*. Your settings are in
`~/Library/Application Support/Coreloom` and the logs in `~/Library/Logs/Coreloom`; delete them too for a clean
removal.

### Windows

Download from the [Releases](../../releases) page:

- **`Coreloom-x.y.z-win-x64-Setup.exe`** (recommended).
  - Installs per-user to `%LOCALAPPDATA%\Programs\Coreloom` with no administrator prompt (Coreloom itself
    asks for administrator approval each time you start it by hand; see below).
  - Adds a Start menu entry.
  - Updates in place from inside Coreloom.
- **`Coreloom-x.y.z-win-x64-Portable.zip`**: unzip anywhere and run `Coreloom.exe`. Settings and logs stay in a
  `Data` folder next to it. Updates in place from inside Coreloom too (the `Data` folder is kept).

To verify a download, run the following and compare the result with `SHA256SUMS.txt` from the same
release:

```powershell
Get-FileHash .\Coreloom-x.y.z-win-x64-Setup.exe -Algorithm SHA256
```

**Uninstall.** Use *Settings → Apps → Installed apps → Coreloom → Uninstall*. This removes the program, the
logon entry, downloaded updates and logs. Your settings in `%APPDATA%\Coreloom` are kept; delete that folder
too for a clean removal. If you enabled *Start with Windows*, the uninstaller also removes the
*Coreloom startup* scheduled task (this asks for administrator approval once).

**Administrator rights.** Coreloom always runs as administrator: Windows shows its normal approval prompt each
time you start it by hand. *Settings → Desktop → Start with Windows* registers a Task Scheduler task with the
highest privileges instead of a Run entry, so it starts at sign-in **without** a prompt. Running as
administrator is what lets the PawnIO driver expose CPU temperature, package power and motherboard sensors, and
NVIDIA's NVML take the graphics card's clock, power and fan settings; Coreloom changes those only when you choose a
tuning, and never writes to firmware.

**Upgrading from Vigil.** Coreloom is Vigil under a new name. The first start copies your `settings.json` from
`%APPDATA%\Vigil` (the old folder is left alone). Uninstall Vigil separately if you installed it, and turn on
*Start with Windows* again in Coreloom if you had it on.

## Build from source

On Windows:

```powershell
git clone https://github.com/jerryubah/Coreloom.git
cd Coreloom
./build/build.ps1                     # restore, build (Debug), run unit tests
dotnet run --project src/Coreloom.App    # start the app
```

More build commands:

```powershell
./build/build.ps1 -Configuration Release -Publish        # self-contained build in artifacts/publish/win-x64
./build/build.ps1 -Version 1.0.0 -Package                # + installer, portable zip, SHA256SUMS.txt in artifacts/release
./build/build.ps1 -NoLhm                                 # build without LibreHardwareMonitor (NVML + Windows sensors only)
```

You can also open `Coreloom.sln` in Visual Studio 2026 (version 18.0 or later; earlier versions don't support
the .NET 10 SDK) or a current JetBrains Rider, then run **Coreloom.App**.

To enable update checks in your own builds, pass `-Repository owner/name` (CI does this automatically from
the GitHub repository). Without it, update checks are disabled.

On a Mac (Apple silicon or Intel, with the .NET 10 SDK):

```bash
dotnet run --project src/Coreloom.Mac                                  # start the Mac app from source
dotnet test tests/Coreloom.Hardware.Mac.Tests                         # the macOS back-end's tests (reads this Mac)
bash build/mac/bundle.sh --arch arm64 --version 1.6.0                 # Coreloom.app, the update zip and the disk image in artifacts/mac
bash build/mac/verify-app.sh arm64 artifacts/mac-verify               # package, check, install, open every page and photograph it
```

`Coreloom.Mac.sln` holds the Mac app, its back-end and the shared projects. `--repository owner/name` (bundle.sh)
turns on update checks, like `-Repository` on Windows. `tools/Coreloom.MacShots` draws every Mac page with sample
data on any system (`dotnet run --project tools/Coreloom.MacShots -- out`).

## Diagnostics: CoreloomDiag

`CoreloomDiag.exe` ships next to `Coreloom.exe`. It runs the same sensor engine headless and writes a Markdown
report covering:

- detected hardware and capabilities;
- every metric with its source and provenance;
- unavailable sensors and the reason for each;
- per-provider timing;
- Coreloom's own CPU and memory overhead.

```powershell
CoreloomDiag.exe --samples 30 --interval 1000 --compare --out coreloom-report.md
```

`--compare` samples `nvidia-smi` side by side with NVML and reports the differences. `--lhm-report` appends
LibreHardwareMonitor's own report. See [docs/TESTING-ON-YOUR-PC.md](docs/TESTING-ON-YOUR-PC.md).

## Privacy and safety

- **The graphics card is tuned only when you choose.** Overclocking & Undervolting (2.0.0) changes the NVIDIA card's
  clock offsets, clock cap, power limit and fans through NVML (the documented interface nvidia-smi uses) only when you
  apply a preset, a search's or the undervolt's result or your own values; it never sets a voltage, keeps the power
  limit inside the range the card's firmware reports, stops at +500 MHz core and +3,000 MHz memory (a search at +300
  and +2,000), puts back what you had when a test is stopped or Coreloom closes during one, and puts the fans back under
  the card's own control when Coreloom closes. Reset to stock undoes it all; after Windows restarts only a proven tuning
  comes back. The curve is only read (NVAPI). Nothing else is written to hardware or the BIOS, no driver is installed behind your back, and the AMD processor card stays
  read-only: power limits, PBO and Curve Optimizer are shown, never changed.
- **The Gaming page changes settings only when you flip a switch.** Each switch sets one documented Windows setting
  (the registry values and `powercfg` commands Windows' own Settings use) or one NVIDIA driver setting (as the NVIDIA
  Control Panel does), shows its state and can be turned off again. Intelligent VRAM management, once on, only reads
  Windows' graphics-memory counters while one of your games is in front. CPU cache optimization, once on, changes only
  the cores of the background apps on its list (browsers, chat, music, cloud sync, launchers' web helpers, live
  wallpapers) while one of your games plays, never the game's, Windows' own processes or an app whose cores you chose,
  and gives them every core back when the game closes, when you turn it off or when Coreloom closes.
  Intelligent CPU core scheduling, once on, only reads AMD's 3D
  V-Cache driver and its preferences (it never changes them or restarts its service) and changes a game's cores only
  for a test you start or a profile you kept, the way Task Manager's *Set affinity* does; turning it off or closing
  Coreloom gives those games Windows' choice back. **Nothing is added to a game** unless you turn on the experimental
  *Draw inside games* (off since 1.9.7): then Coreloom's small overlay DLL is loaded only into 64-bit DirectX 11 and
  12 games from your library or a game store's folder that ship no anti-cheat (Easy Anti-Cheat, BattlEye, Riot
  Vanguard, FACEIT and others are never touched), a minute after they start, and draws only the overlay's picture into
  the game's frames; a game closing unexpectedly with it inside turns the switch off again. Frame rates, and
  since 2.0.1 the game's resolution, graphics memory and pipelines, come
  from Windows' graphics events (the input latency reading from Intel's PresentMon, which runs only while it's shown), and games start through their own launchers as you, not as administrator. The overlay's hotkey listens with raw input (since 1.9.5), so no keyboard hook
  sits in your games' input.
- **The Devices page changes something only when you click.** Connect, Disconnect, the Bluetooth switch and Eject do
  what Windows' own buttons do; nothing is unpaired or reconfigured.
- **Drivers and Applications change nothing until you choose.** Drivers installs only the updates you tick (Windows
  Update's own installer, NVIDIA's package silently, or Microsoft's DirectX web installer); Applications uninstalls an
  app only after you confirm, with the app's own uninstaller, and turning a startup app off uses the same switch as
  Task Manager.
- **Smart Optimize changes only what you ask it to.** It deletes files only inside known junk folders (never through
  links, never files younger than a day in temp folders, never files in use), turns startup apps off with the same
  switch Task Manager uses (turn them back on any time), and uses Windows' own tools for everything else: Microsoft
  Defender for scans and threats, the shell for the Recycle Bin, defrag.exe for drives. Freeing memory asks Windows
  to trim other apps' working sets (they page back in as needed); it skips the app in front, Coreloom and the Windows
  processes the desktop needs, and never ends a process.
- **No telemetry.** Coreloom makes network requests only for the update check to `api.github.com` and the update
  download from GitHub (both can be turned off in *Settings → Updates*), to `speed.cloudflare.com` when you start
  an internet speed test, and, for games that have no picture on your PC, to fetch one: Epic's picture servers
  (`cdn1.epicgames.com` and the links in the Epic launcher's catalog) and Steam's public store (a search on
  `store.steampowered.com` with the game's name, the game's pictures from `api.steampowered.com`, and the picture
  servers `shared.akamai.steamstatic.com` and `cdn.cloudflare.steamstatic.com`). Pictures are kept on your PC; a game
  nothing is found for is looked up again after a week. No hardware data is included.
- **Coreloom Connect stays on your network.** Only when you turn it on in *Settings › Connect*, Coreloom answers
  phones on your own network (port 47101, private addresses only) and shows its readings to the phones you've
  paired, encrypted. Nothing is sent to the internet, and a phone can't change anything on your computer.
- **Always elevated on Windows, never on a Mac.** On Windows Coreloom runs as administrator so the sensor driver can
  be read and Smart Optimize can clean system folders, but it never installs drivers or services and can't be
  controlled from anywhere else (Coreloom Connect only lets paired phones look). On a Mac it runs as you; the few changes that need your password ask for it through macOS's
  own dialog when you click them.
- **On a Mac, the same rules.** The Gaming page's switches set macOS's own settings (`pmset`) and turn
  off again; Coreloom's own boosts only read, except the background application governor, which quits the apps you
  tick (politely, and reopens them after the game), and High Power Mode automation, which sets only the charger's
  power mode; Smart Optimize deletes only inside your own Library's caches and logs (and what you tick) and empties
  the Trash through Finder; login items are switched with `launchctl`, as System Settings does. Network requests
  are the same as on Windows: GitHub for updates, Cloudflare for a speed test you start, and Steam's and Epic's
  picture servers for games without a picture.
- **Alert thresholds are reminders, not safety limits.** Check your hardware vendor's specifications;
  modern CPUs and GPUs protect themselves by throttling.

## Repository layout

```
src/
  Coreloom.Core/          platform-neutral engine: metrics, history, downsampling, alerts, settings, formatting, updater
  Coreloom.Hardware/      Windows providers: NVML, PDH, storage, network, SMBIOS, processes, LibreHardwareMonitor adapter
  Coreloom.Hardware.Mac/  macOS providers: IOReport, SMC, HID sensors, Mach statistics, IOKit storage, Metal benchmark
  Coreloom.ViewModels/    MVVM presentation layer shared by both apps (no UI types; unit-tested)
  Coreloom.App/           Windows app (WPF): theme, chart controls, pages, tray, startup, single instance
  Coreloom.Mac/           Mac app (Avalonia): the same pages, menu bar item, menus, in-game overlay, updater
  Coreloom.Phone/         the phone app (Coreloom Connect), served by Coreloom to paired phones on your network
  Coreloom.Diagnostics/   CoreloomDiag command-line diagnostic tool
tests/                 xUnit v3 tests for Core, Hardware (Windows and Mac) and ViewModels
tools/                 PageShots (Windows) and MacShots (Mac): every page drawn with sample data; ConnectDemo:
                       Coreloom Connect with sample readings, to try the phone app
installer/Coreloom.iss    Inno Setup script
build/                 build.ps1 (Windows), mac/bundle.sh and mac/verify-app.sh (Mac), release notes, checks;
                       backdrops/ draws the suggested background pictures; site/ and readme/ make the pictures of the app
assets/                icons, the suggested background pictures (backdrops/), device pictures, README pictures
site/                  the download page (GitHub Pages)
docs/                  architecture, testing, releasing, troubleshooting, verification report
```

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the design.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Bug reports with a CoreloomDiag report attached are very welcome.

## License

[MIT](LICENSE) © 2026 Jerry Ubah. Third-party components and their licenses are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

NVIDIA, GeForce and RTX are trademarks of NVIDIA Corporation. AMD, Ryzen and Radeon are trademarks of
Advanced Micro Devices, Inc. Intel is a trademark of Intel Corporation. Apple, Mac, macOS, Metal and Apple
silicon are trademarks of Apple Inc. Windows is a trademark of Microsoft Corporation. Coreloom is not affiliated
with or endorsed by these companies, and it does not bundle their logos.
