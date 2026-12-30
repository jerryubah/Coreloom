# Testing Coreloom on your PC

Coreloom was written and unit-tested in a Linux build environment that had no Windows, no GPU and no
access to NuGet. The Windows app has **not been built or run yet** (see [VERIFICATION.md](VERIFICATION.md)).
This checklist takes you from a fresh clone to a verified build on the target machine:

- Windows 11 x64
- PNY GeForce RTX 5090
- AMD Ryzen 9 9950X3D
- 64 GB RAM
- ASRock X870E Nova WiFi

Plan for about an hour. Note anything that doesn't match the **Expect** lines; that's exactly what needs
fixing.

## 0. Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0): `dotnet --version` should print 10.0.1xx.
- Git.
- Optional, for comparison: [HWiNFO64](https://www.hwinfo.com/) (sensors-only mode) and the NVIDIA app
  overlay.
- Optional, for CPU temperature and motherboard sensors: [PawnIO](https://pawnio.eu). Install it only if
  you want those sensors; Coreloom works without it.
- Optional, for building the installer: [Inno Setup 6](https://jrsoftware.org/isinfo.php).

## 1. Build and run the tests

```powershell
git clone https://github.com/<you>/Coreloom.git
cd Coreloom
./build/build.ps1
```

**Expect:** the restore, build and all tests succeed. On Windows, the integration tests in
`Coreloom.Hardware.Tests` really run, against PDH, storage, SMBIOS, NVML and processes on your machine. On
Linux they are skipped.

If the build fails, copy the first error and stop here; everything else depends on it. The most likely
spots are listed in [VERIFICATION.md](VERIFICATION.md#highest-risk-areas).

## 2. CoreloomDiag as a standard user

Run this from a normal (non-administrator) terminal:

```powershell
dotnet run --project src/Coreloom.Diagnostics -c Release -- --samples 30 --compare --out diag-standard.md
```

**Expect:**

- **GPU**: utilization, temperature, core and memory clock, VRAM used/total, power, power limit, fan %,
  P-state and clock-limit reasons are all present from **NVML**. Hot spot, memory junction, fan RPM and
  voltage come from LibreHardwareMonitor, or show as unavailable with a reason.
- **`--compare` section**: NVML and `nvidia-smi` agree on temperature (±1 °C), clocks (±1 bin), power
  (±5 %) and memory.
- **CPU**: utilization and the derived clock are present. Temperature, package power and per-core clocks
  show as unavailable, with the reason "requires administrator rights and the PawnIO driver".
- **Memory**: 64 GB total. Modules are listed from SMBIOS.
- **Storage**: every disk is listed with read/write throughput, and NVMe temperature where Windows exposes
  it to standard users.
- **Network**: the active adapter is the one with your default gateway.
- **Overhead**: the "Overhead while sampling" line prints Coreloom's own CPU use. The design budget is well
  under 1 % of total CPU at a 1 s interval. Please report what you see.

## 3. CoreloomDiag as administrator, with PawnIO installed

Run this from an elevated terminal:

```powershell
dotnet run --project src/Coreloom.Diagnostics -c Release -- --samples 30 --lhm-report --out diag-admin.md
```

**Expect:**

- CPU temperature from LibreHardwareMonitor's "Core (Tctl/Tdie)" sensor.
- CCD1 and CCD2 temperatures.
- Package power and per-core clocks.
- Motherboard fans, voltages and temperatures.

Compare a few values with HWiNFO64. The **Manual comparison checklist** section of the report lists the
tolerances to expect. If CPU temperature is still missing, look in the `--lhm-report` section for the
sensor names LibreHardwareMonitor actually reports. The mapping lives in
`src/Coreloom.Hardware/SensorMapping.cs` and may need a name added.

> The `--lhm-report` section is LibreHardwareMonitor's raw output and can include drive or memory serial
> numbers. Review it before sharing.

## 4. The app

```powershell
dotnet run --project src/Coreloom.App -c Release
```

Work through each area and tick what works.

**Startup splash** (use the built `Coreloom.exe`, the installed copy and the portable zip at least once each)

- [ ] Double-click `Coreloom.exe` and accept the UAC prompt: the dark Coreloom splash (icon, "Coreloom",
      "SYSTEM PERFORMANCE", a thin moving blue line) appears centred on the monitor with your mouse pointer and
      fades in gently. No white or black flash before it.
- [ ] The splash fades into the dashboard; the dashboard never appears empty, white or half-drawn first.
- [ ] While the splash is up, the taskbar shows no extra Coreloom button and Alt+Tab doesn't list the splash.
      Afterwards there is exactly one Coreloom taskbar button, with the Coreloom icon.
- [ ] Cold start (first launch after a reboot) and warm start (launch again right after exiting): the splash shows
      in both, stays up at least a moment on the fast one, and doesn't hang around after the window is ready.
      The log has two `Startup` lines with the timings; note them.
- [ ] Display scaling 125 %, 150 % and 200 % (*Settings → System → Display → Scale*): the icon and text are sharp
      and nothing is cut off.
- [ ] Two monitors: start Coreloom with the mouse on each monitor; the splash follows the mouse. (If the dashboard
      was last open on the other monitor, the handoff happens across monitors; that is expected.)
- [ ] Windows *Settings → Accessibility → Visual effects → Animation effects* off, or Coreloom's *Reduce motion*
      on: the splash appears without the fade/rise, the line is still (not moving) and the hand-off has no fade.
- [ ] Windows in light mode and dark mode: the splash stays dark (brand design); the dashboard follows its theme.
- [ ] With Coreloom already running, start it again: no splash; the running window comes to the front.
- [ ] `Coreloom.exe --minimized`, and *Start with Windows* with *Start minimized*: no splash; Coreloom goes straight
      to the notification area. Opening it from the tray shows the window without a splash.
- [ ] After closing Coreloom (tray → Exit), Task Manager (Details) shows no Coreloom process left behind.
- [ ] Start Menu and desktop shortcuts from the installer launch with the splash as well.

**Window and appearance**

- [ ] The window opens on Coreloom's gradient (dark blue and violet lights), behind the sidebar too; the sidebar and
      every card are frosted glass that shows the blurred part of the background behind it (1.8.2).
- [ ] Minimize, maximize and close work. Hovering maximize shows the Windows 11 Snap Layouts flyout.
- [ ] A maximized window has no clipped edges.
- [ ] The sidebar collapses with its button, and on its own below about 980 px window width.
- [ ] *Settings → Appearance*: light/dark/system themes animate. Accent swatches and a custom hex like
      `#FF5C8A` apply everywhere. *Reduce motion* stops the animations.
- [ ] *Settings → Appearance → Background* (1.8.2): each gradient, color and picture fills the whole window at once,
      and the cards' glass takes on its colors. *Coreloom* follows the accent. *Choose…* takes a picture of yours (try a
      large photo); *Picture opacity* and *Frosted glass blur* change it as you drag. Scroll a page: the glass keeps showing
      the part of the background behind each card (it doesn't scroll with the card). Resize and maximize the window: the
      background fills it again within a moment. *Mica* (Windows 11 22H2 or later) shows the desktop's tint through the
      whole window, with smooth text. The light theme shows a pale version of each. Restart: the choice is kept.
- [ ] (1.8.3) Gaming and Smart Optimize: the banner is lit softly from its top edge and the light stays behind the
      text; the dial sits exactly in the middle of its tile, its numbers under the arc's ends, its light rising from
      the tile's bottom. *Smart Scan* runs a comet along the dial and colors it with the result. *Boost now*, *Smart
      Scan*, *Clean up and optimize*, *Run both*, *Install update* and the sidebar's *New update available* are charcoal
      glass with white text, brighter on hover. The cards' graph fills fade out at the bottom and at both ends, with no
      hard edge.
- [ ] (1.8.3) Turn the in-game overlay on, then change the background, accent or theme in *Settings → Appearance*:
      the overlay keeps no outline or grey border (before, Windows 11 drew one after such a change).
- [ ] (1.8.4) Every text button on every page (*Check again*, *Choose automatically*, *Start test*, *Clear filters*,
      *Customize*, *Remove…*) is the same charcoal glass with white text, in dark and light themes; icon buttons (×,
      refresh) are unchanged. The drive and internet speed tests are plain glass with no colored glow.
- [ ] (1.8.5) Main actions in cards are filled with your accent again: *Connect* on a Bluetooth card (its
      *Disconnect* stays glass), *Pair a new device*, *Play*, *Clean selected*, *Free up memory*, *Run benchmark*,
      *Save*, *Done*. Banner buttons (*Boost now*, *Smart Scan*, *Install update*) stay glass. The internet and drive
      speed tests and the Memory page's top card (the memory ring) have the Gaming banner's light from the top edge,
      and the speed tests' *Start test* is glass like *Boost now*.
- [ ] (1.9.0, 1.9.1) The look, at your scaling and in both themes: Inter and JetBrains Mono as in 1.8.6, with the
      1.8.6 corners on buttons, badges, status tags, the range picker and the search box (nothing short is a round
      pill); cards are dark glass with a hairline rim and still glow in their colour, more under the pointer; the
      current page in the sidebar is the soft bar with the thin accent line at its left, and Drivers shows its count
      of updates beside its name; *Connect*, *Boost now* and *Check for updates* are the deeper blue; the gauges are
      the tick rings with their gradient and glow, the orb inside on the cards.
- [ ] (1.9.2) Switches are your accent colour when on, not green. The Memory card's ring, the Overview's memory ring
      and every drive's ring (Overview and Storage) are tick dials with the gradient, coloured green → blue → orange →
      red as they fill. Buttons keep the 1.8.6 corners with 1.9.0's colours: secondary ones a light glass pill colour
      with a hairline rim, lighter under the pointer, giving a little when pressed; *Skip this version* only a rim; main
      actions, the banners' buttons and the sidebar's *New update available* filled with the accent, white text.
      Green readings and checks are the earlier teal-green. In *Settings › Updates*, the version number in *What's new*
      is a light, clear blue that reads on the dark card.
- [ ] (1.9.2) *Settings › Appearance › Sidebar*: *Solid color*, *Liquid glass*, *Frosted glass* (the standard) and
      *Translucent blend* change the sidebar at once (try them over a bright picture of your own: liquid glass shows it
      lightly blurred behind a bright rim, translucent shows it sharp, solid hides it). *Drop shadow* goes from none to
      about twice the standard, *Blur strength* from nearly clear to twice the cards' blur (greyed out for solid and
      translucent); *Reset shadow and blur* puts both in the middle. Restart: the choice is kept.
- [ ] (1.9.1) Gaming › Intelligent CPU core scheduling › Details: every check has a colour, none grey. With Ultimate
      Performance or High performance the *Power plan* line is green (CPU cache optimization keeps the game on the
      cache cores itself); with Balanced it's green too; with another plan it's blue; a stopped AMD service is yellow,
      a missing driver red.
- [ ] (1.9.0) Motion: open another page and the one you leave blurs away while the next clears from a blur, its cards
      rising into place one after another; the title types itself in; a chart draws its line in from the left when
      its page appears; an export error shows as a light pill rising from the bottom. *Settings › Appearance › Reduce
      motion* turns every one of these off.
- [ ] (2.0.0) **Getting the test version.** *Settings › Updates › Include pre-release versions* on, then *Check for
      updates*: it offers 2.0.0-beta.1. Close MSI Afterburner first (or at least don't apply its overclock): two tools
      setting the same offsets fight over them.
- [ ] (2.1.0) **What you had proven is there.** Gaming › Overclocking & Undervolting: *Balanced overclock* is *In use* with
      the score your target was proven at, and *Performance overclock* reads *Proven* if you ran the stability test on it.
- [ ] (2.1.0) **An undervolt at your target.** With *400,000* set and the 30-minute test, choose *Find settings* on *Quiet
      undervolt* and leave the PC alone, about 50 minutes. The banner shows each step with its score and watts. At the
      end the tile has a score at or above 400,000 and the watts under full load, or says how close it got and why.
      Compare the watts with GPU-Z's *Board Power Draw* while a heavy game runs: it stays at or under the preset's power
      limit. Please send *Settings › Logs* (Tuning) either way: it's what shows how your chip behaves.
- [ ] (2.1.0) **Switching presets.** With two or more found, *Apply* changes over in a moment, without a test, and GPU-Z
      shows the new offsets and power limit. The benchmark on the Benchmarking page scores at or above the target with
      each one.
- [ ] (2.1.0) **Raising the target.** Type a target above a preset's score: its tile says *Under your target* and offers
      *Find again*. Type the old one: it's *Proven* again.
- [ ] (2.0.0) **The driver takes Coreloom's offsets.** Gaming › Overclocking & Undervolting: apply *Balanced overclock*.
      GPU-Z (Advanced, or the sensors' GPU Clock) or Afterburner shows the core and memory offsets, and *Settings › Logs*
      (Tuning) has *NVML controls for …* with the ranges and *Applied …: the driver reports …*. If the driver reports
      0 for an offset Coreloom set, please send that log.
- [ ] (2.0.0) **The score target.** Run the Benchmarking page's GPU benchmark at stock once (the target box shows how far
      the target is from that score). Type *400,000*, keep the 60-minute test and choose *Find settings* on *Balanced overclock*, then leave the
      PC alone (no games, no video) until it ends, about 20–40 minutes of steps plus the hour. Afterwards the card reads
      *Proven* with the three hot scores, or says why 400,000 wasn't reached (the activity log and *Settings › Logs*,
      Tuning, list every step with its score). Please send the log either way.
- [ ] (2.0.0) **The score holds on the Benchmarking page.** With the proven settings on, run the GPU benchmark there
      three times: each run is at 400,000 or above (the search aims a little above it so a warm card still makes it).
- [ ] (2.0.0) **Hours of games.** Play as you normally would for a few evenings, including Shadow of the Tomb Raider with
      ReShade. The banner's *… of games since* line counts up. A crash that wasn't the card shows in the
      activity log as *Not the overclock* and changes nothing; a driver reset (a black screen for a moment, *Display*
      4101 in Event Viewer) steps back one notch, once, with *Undo*.
- [ ] (2.0.0) **After a restart.** Restart Windows: the proven tuning comes back by itself (GPU-Z shows the offsets
      again). Apply a preset, don't prove it, restart: the card stays at stock and the page says why.
- [ ] (2.0.0) **Stop and the 95 °C guard.** Start *Find settings* and choose *Stop* in the middle: the card goes back to
      what you had. The long test stops by itself if the core stays at 95 °C (it shouldn't get there with working fans),
      and puts back what you had too.
- [ ] (2.0.0) **Closing Coreloom in the middle of a test.** Start *Find settings*, wait for a step with an offset on the
      card (the step line names it), then *Exit* from the tray: GPU-Z shows the offsets go back to what you had before
      Coreloom closes, and the activity log says *Coreloom closed during the search, so it put back …*.
- [ ] (2.0.0) **The PC sleeps again afterwards.** After a search or a long test, the PC goes to sleep on its usual
      schedule (`powercfg /requests` in a terminal lists nothing from Coreloom).
- [ ] (2.0.1) **Compact and Expanded in your games.** With the overlay on, a game opens with the Compact panel. Ctrl + End
      switches to Expanded and back. The overlay covers nothing you need, and its text is readable at your resolution.
- [ ] (2.0.1) **Rendered resolution.** With DLSS Quality at 3840×2160, the line reads about *2560×1440 to 3840×2160*.
      Change the DLSS mode and it follows within a few seconds. With DLAA or no upscaling it's one resolution.
- [ ] (2.0.1) **Real FPS with DLSS frame generation.** At 2×, the big number is about twice the real one and the line says
      *DLSS 2×*; at 4× it says *DLSS 4×*. With frame generation off, the real number goes away. The big number is the same
      as NVIDIA's own overlay shows.
- [ ] (2.0.1) **Graphics memory.** *VRAM* is close to what Task Manager shows for the game (*Details › Dedicated GPU
      memory*). *Pipelines* goes up while a game compiles shaders.
- [ ] (2.0.1) **No cost you can see.** Play the same spot with the overlay off, Compact and Expanded, and compare the game's
      own frame rate. Watch for a hitch about 4 s after a game starts drawing (when Coreloom asks Windows for the list of
      what the game has loaded); there shouldn't be one.
- [ ] (2.0.1) **Games with anti-cheat** open and run as before with Expanded on. Readings they don't allow show a dash.
- [ ] (1.9.9) **Your cooler on the Processor page.** The health card reads *CPU cooler spinning … (CPU Fan #1)*. Choose
      *Cooler › Liquid cooler*: it reads *Liquid cooler running* with the speed on the CPU fan header, and the note under
      the picker says it's often the pump's. With the cooler's cables on separate headers (pump on AIO_PUMP), *Automatic*
      finds the liquid cooler and shows *Pump running* and *Radiator fans*. The overlay's Processor item is *Cooler speed*.
- [ ] (1.9.9) **Go back to an earlier version.** *Settings › Updates › Other versions › Show versions* lists 1.9.9 down
      to 1.6.0 with dates and sizes. *Install* on 1.9.8 asks first; *Go back to 1.9.8* closes Coreloom, installs 1.9.8
      and opens it with your settings (sidebar, background, Game Boost switches). In 1.9.8, *Settings › Updates* says
      you're up to date until you choose *Check for updates*, which offers 1.9.9 again; install it and the settings 1.9.8
      doesn't know (your cooler choice) are back. Try it on the installed copy and on a portable copy, and on a Mac.
- [ ] (1.9.8) **FPS matches the game.** With the overlay on in Shadow of the Tomb Raider (with ReShade/RenoDX) and in
      another game or two, the overlay's FPS is the number the game's or ReShade's own counter shows (e.g. 104, not
      208). *Settings › Logs* (Overlay) has a line every 15 s with the present calls counted and left out; please send it
      if the numbers differ. *Real FPS* is no longer offered.
- [ ] (1.9.8) **Gaming page layout.** The *In-game overlay* row sits in the Game Boost banner under the four tiles, and
      the banner's two halves are the same height. (1.9.8's Overclocking & Undervolting rows went in 1.9.9 and came
      back, rebuilt, in 2.0.0.)
- [ ] (1.9.7) **Games open and run with the overlay on.** After updating, *Customize › Draw inside games
      (experimental)* is off; start the games that crashed with 1.9.6 with the overlay on: they open and run, and the
      overlay shows as its own window over them.
- [ ] (1.9.6, now only with *Draw inside games* turned on) **The overlay drawn inside games.** With the overlay on, start a DirectX 11 or 12 game from your library
      (borderless or exclusive fullscreen). Within a few seconds the card under *In-game overlay* on the Gaming page reads
      *Drawing inside …: no window over it*, and the overlay shows in the game's own picture (also in exclusive
      fullscreen). Compare the frame rate with the overlay off: there should be no difference you can measure. A game
      with anti-cheat (Valorant, Fortnite, Apex) says *it has anti-cheat* and gets the overlay's own window; *Customize ›
      Draw inside games* off gives every game the window. *Settings › Logs* (Overlay) says how the DLL was loaded.
- [ ] (1.9.6) **Frame-time graph width.** With FPS, Real FPS and Input latency shown, the graph under the FPS line
      reaches the right end of the overlay's widest line, in the game and in the preview; S, M and L change its height.
- [ ] (1.9.6) **Real FPS.** In a game with DLSS Frame Generation at 2×, the overlay reads e.g. *60 real · 2× FG* beside
      about 120 FPS (with 4× multi frame generation, *30 real · 4× FG* beside 120). The log line *Real FPS in …* every
      15 s says what each source saw (shown FPS, Reflex markers, PresentMon); please send it if the numbers look wrong.
- [ ] (1.9.6) *Maximum graphics card performance* is back in Game Boost: on, the NVIDIA Control Panel's *Power
      management mode* reads *Prefer maximum performance*; off, the default. If 1.9.5's *Reflex low latency* had set
      *Low Latency Mode: Ultra*, it reads *Off* (the default) after updating.
- [ ] (1.9.5) **The overlay in your games.** With the overlay on, play a game you know the frame rate of with the
      overlay off (borderless or windowed): the difference should be small, much less than 1.9.4's 7–8 FPS. Then in
      a game set to exclusive fullscreen: the overlay steps aside (no flicker, no drop to the desktop, no crash) and
      comes back when you Alt+Tab out; *Show over exclusive-fullscreen games* brings it back over that game. The End
      key still shows and hides it from inside games, and typing isn't slowed.
- [ ] (1.9.5) **Real FPS and input latency.** Turn on *Real FPS (frame generation)* and *Input latency* in the
      overlay's settings. In a game with DLSS Frame Generation (or FSR/XeSS frame generation, or AMD Fluid Motion
      Frames), the overlay shows e.g. *72 real · 2× FG* next to about twice that FPS; with frame generation off, real
      equals FPS. In a Reflex game the latency shows at once (NVIDIA's PC Latency; compare with NVIDIA's own overlay);
      in other games it appears after a few key presses or mouse moves. Turn both off: no `PresentMon.exe` is left in
      Task Manager. *Settings › Logs* should not say PresentMon "now runs without display tracking" (that is meant for
      virtual machines without display events; on a real PC it would mean no PC Latency).
- [ ] (1.9.5) **Reflex low latency.** On an NVIDIA PC, Game Boost has *Reflex low latency* where *Maximum graphics card
      performance* was. Turn it on: the NVIDIA Control Panel's *Low Latency Mode* reads *Ultra*; off: *Off* (the
      driver's default). *Details* lists your games that ship Reflex. If *Power management mode* was *Prefer maximum
      performance*, it is back to the driver's default after updating.
- [ ] (1.9.4) The Overview's PC is a little smaller than the card is tall, with even room above, below and to its
      left, at 100–200 % scaling; the fans and the text on the pump screen and card still sit where they should.
- [ ] (1.9.3) The Overview's PC is the new render (glass side, three fans on top and three below, the pump screen and
      the card): no dark background or floor around it, no see-through patches inside the case, nothing cut off at the
      feet. *Customize* recolours its lights (Blue, Purple, Red, Green, Rainbow, your accent); the fans turn with your
      fan speeds and stop turning with *Reduce motion*; the pump screen shows your CPU temperature and the card your
      graphics card's name, both inside their shapes at your scaling.
- [ ] (1.9.3) *Settings › Appearance › Gradient noise*: at the far left the grain over Game Boost's banner, the speed
      tests and *What's new* is gone; at the far right it's clearly grainier; *Reset noise* puts it in the middle.
      Restart: kept. In the header, the selected range (60s/5m/15m/1h) sits on a lighter raised shape you can see on
      your background, and the Live badge is exactly as tall as the range picker.
- [ ] (1.9.2) The splash is the earlier one again: flowing ribbons of blue light on deep navy, the icon on its halo,
      "Coreloom" with "loom" in blue, a glowing loading bar with moving stripes. Nothing cut off at 100–200 % scaling.
- [ ] (1.9.0) Had the default accent before? It is the deeper blue now (*Settings › Appearance › Accent color*, the
      first swatch); the old blue is the second, *Sky*. An accent you had chosen is unchanged.

**Overview**

- [ ] The header shows your motherboard name as the title (for example *ASRock X870E Nova WiFi*), the graphics card
      underneath, and the specs: processor, cores, memory (size, type and speed, modules), storage, graphics memory,
      driver, Windows version and BIOS. Values match *Settings → Diagnostics* and Task Manager.
- [ ] The PC picture shows your GPU model on the card and the CPU temperature on the pump screen, both crisp and
      sitting where the render's text was.
- [ ] *Customize* opens a card over the Overview (no page change). Its *PC lighting* swatches change the glow behind
      it: Blue, Purple, Red, Green, Rainbow (cycles slowly through the colors) and Accent color (follows *Settings →
      Appearance*). The choice is kept after a restart.
- [ ] The card closes with its X, *Done*, Esc or a click outside it.
- [ ] The fans turn. Hover the picture: the tooltip says which fan readings they follow. Speed up your fans (a stress
      test or a fan curve) and the picture's fans speed up within a few seconds, their blades blurring more as they go
      faster. Without fan readings the tooltip says so and the fans idle.
- [ ] *Settings → Appearance → Reduce motion* stops the fans. Minimizing, closing to the tray or switching pages
      stops all animation (Task Manager: Coreloom's GPU use drops to about zero).
- [ ] (Optional) Save a render of your build as `pc.png` in `%AppData%\Coreloom`, restart, and check it replaces the
      picture (no color dots) and looks sharp; delete it to get the render back.
- [ ] Narrow the window: the two spec columns stack into one and nothing overlaps.
- [ ] The six cards show live values with gauges and sparklines.
- [ ] The numbers match the NVIDIA overlay and Task Manager within the usual tolerances.
- [ ] *Customize*: hiding and reordering cards and the min/max/avg switch update the dashboard behind the card right
      away and persist after a restart. *Reset layout* brings back every card in the default order and size.
      *Settings* no longer has a *Dashboard* section.
- [ ] *Customize › Show the PC picture* off: the picture goes, the text moves left and the lighting colors grey out.
      On again: it's back with its lighting and fans. The choice is kept after a restart.
- [ ] Default layout in a wide window: six summary cards in a row, then rows of three panels, as before.
- [ ] Hover a card: a grip appears at the top and a corner mark at the bottom right. Drag a card (from the grip or
      anywhere that isn't a control): it follows the mouse with a shadow, a dashed outline shows where it will land,
      the other cards glide out of the way, and on release it snaps into place. The order is kept after a restart.
- [ ] Drag a summary card among the panels and a panel among the summary cards: both work.
- [ ] Drag a card's corner: the card grows and shrinks in whole grid steps, with a dashed outline following the
      mouse, and the cards around it reflow. Make a chart full width and a card taller; the chart and the sparkline
      grow with them, and the storage list shows more drives when its card is taller.
- [ ] Esc during a drag or resize puts everything back. Holding a card near the top or bottom of the page scrolls it.
- [ ] Right-click a card: *Wider*, *Narrower*, *Taller*, *Shorter*, *Reset size* and *Hide card* work, and the ones
      that can't apply are greyed out.
- [ ] Clicking the chart legend, scrolling the storage list and hovering charts still work and don't start a drag.
- [ ] Narrow the window: the grid goes to 4, then 2, then 1 column, without overlaps; widen it again and your sizes
      come back.
- [ ] The page scroll bar (Overview, GPU, CPU, Memory, Storage, Network) can be grabbed without the resize arrow
      appearing, also when maximized. Pointing at it widens it; using the mouse wheel over it slims it again until the
      mouse moves. Dragging the window's right edge still resizes the window.

**Health**

- [ ] The Overview shows a *System health* card under the summary cards (also after updating from 1.2.7), with the
      graphics card, processor, and memory and drives side by side. It says *Checking…* for a few seconds after start.
- [ ] The Graphics and Processor pages show a health card under the gauges. A cool, idle PC reads *Excellent*; without
      PawnIO the processor reads *Good* with "Temperature not available".
- [ ] Under a long stress test the graphics card stays *Excellent* unless it gets warm (it then says *Good* and
      "Running warm"). Clock slowdowns from heat show up there; power-limit slowdowns don't.
- [ ] The health card can be moved, resized and hidden like the other dashboard cards.
- [ ] The Overview's card shows four parts: graphics card, processor, memory and storage. The Memory and Storage
      pages have their own health card (memory use and virtual memory; free space, drive wear and drive temperature).

**Gauge colors**

- [ ] Every gauge (Overview summary cards, the Graphics, Processor and Memory page gauges) is green when idle or cool,
      blue in the normal range, orange when heavy and red at the limit. Under a stress test the color glides from one
      to the next with the arc; it doesn't jump.
- [ ] The memory donuts (Memory page, Overview) and the drive rings and bars (Storage page, Overview) use the same
      colors: green for plenty free, red for nearly full.
- [ ] Switching between dark and light themes recolors the gauges right away.

**Memory page layout**

- [ ] The four tiles next to the memory donut fill the card's height, two by two, all the same size; in a narrower
      window the tiles move under the donut. The charts and the two bottom cards line up in equal heights.

**Drive speed test (Storage page)**

- [ ] Pick a drive and *1 GB*, then *Start test*: a progress bar, the read or write gauge moving with the live speed
      and the running row breathing. It takes about half a minute.
- [ ] Results resemble CrystalDiskMark's SEQ1M Q8T1, RND4K Q32T1 and RND4K Q1T1 on the same drive (within roughly
      10–20 %). An NVMe drive reads green, a SATA SSD blue, a hard drive orange or red.
- [ ] *Cancel* stops within a second or two; no `coreloom-*.tmp` file is left in the temp folder or in
      `X:\Coreloom benchmark` (the folder is removed again).
- [ ] A drive with less free space than the test needs says so instead of starting.

**Internet speed test (Network page)**

- [ ] *Start test*: ping and jitter first, then the gauge follows the download and then the upload speed. The results
      resemble speed.cloudflare.com's in a browser. The server line shows Cloudflare, the location and your provider.
- [ ] Unplug the network or turn off Wi-Fi and start a test: a short explanation instead of a hang.

**Devices**

- [ ] *Devices* sits below *Storage* in the sidebar. The Bluetooth card shows the adapter on, with counts that match
      Windows' *Bluetooth & devices* page.
- [ ] Every paired Bluetooth device has a card with the right icon (headphones, mouse, controller…), *Connected* or *Not
      connected*, and the battery where Windows shows one. Connected devices come first; others say when they were last
      connected.
- [ ] Headphones: switch them to your phone, then press *Connect* on the card. They come back to the PC within about 15
      seconds (sound plays on them). *Disconnect* drops them; Windows' *Bluetooth & devices* agrees.
- [ ] A keyboard, mouse or controller: *Disconnect* drops it; *Connect* either reconnects or explains what to do.
- [ ] Turn a device off and on: its card changes within a second or two, without pressing *Refresh*.
- [ ] The Bluetooth switch turns Bluetooth off and on (Windows' switch follows). *Pair a new device* opens Bluetooth
      settings.
- [ ] *Wired and USB devices* lists your keyboard, mouse, monitors, webcam, USB drives… with sensible names and groups,
      and nothing from inside the PC. Plug in a USB drive: it appears within ~15 s; *Eject* says it can be unplugged, and
      with a file open from it, says it's in use.
- [ ] Search narrows both lists; the × clears it. The box is wide; clicking in it hides the grey hint and the cursor
      blinks right after the magnifier, where typing starts; clicking anywhere outside the box (or Esc) stops typing in it.
- [ ] "Bluetooth devices" and "Wired and USB devices" are larger headings with a subtitle, above the group names.
- [ ] The Bluetooth switch sits right next to "Bluetooth / Bluetooth is on".
- [ ] Wired groups are columns on the same grid as the Bluetooth cards (left edges line up), stacking under each other
      to fill the width. Only real gamepads are under *Controllers*; RGB/LED controllers and lights are under
      *Lighting*; USB controller cards aren't listed; no device shows a garbled name.
- [ ] Cards are compact (roughly 270–330 px wide) and keep that width as you resize the window or search; they wrap
      onto new rows instead of stretching. Long names end in "…" and show in full on hover.
- [ ] (1.8.6) Hover the rename pencil on a Bluetooth card, and the × on the Gaming and Benchmarking details cards: the
      grey hover square is whole, not cut off on its right.

**Drivers (1.8.6)**

- [ ] *Drivers* sits below *Devices* in the sidebar. The first visit reads the drivers and checks for updates once
      (it can take a minute: Windows Update is the slow one).
- [ ] The groups match Device Manager: your graphics card under *Graphics* with NVIDIA's own number (e.g. 581.57) and
      Windows' version, audio, network, Bluetooth, storage, USB, *Chipset and system*… Several alike devices show once
      with ×n. Compare a few versions and dates with Device Manager › the device › Driver.
- [ ] *Show Windows' own drivers* adds the Microsoft and "(Standard …)" ones; the line under the list says how many were
      hidden. Search finds a driver by device, maker or group.
- [ ] Updates: what Windows Update offers here should match *Settings › Windows Update › Advanced options › Optional
      updates › Driver updates*. With an NVIDIA card, a newer Game Ready driver shows as *From NVIDIA* with its release
      notes; when you're on the newest, it doesn't show.
- [ ] Untick all but one Windows Update driver and *Update 1 driver*: it says *Downloading…*, *Installing…*, then
      *Installed* (green) or why not (red); Device Manager shows the new version afterwards.
- [ ] (If you have an NVIDIA card and a newer driver is offered.) Install it from Coreloom: the screen goes dark for a
      moment, NVIDIA's settings are kept, and the version updates. Or press *Open the NVIDIA app* instead: the NVIDIA app
      opens (not as administrator).
- [ ] If DirectX files are missing (a fresh Windows), *DirectX End-User Runtime* is offered; installing it adds
      `xinput1_3.dll` and `d3dx9_43.dll` to `C:\Windows\System32`.

**Applications (1.8.6)**

- [ ] *Applications* sits above *Smart Optimize*. The list matches *Settings › Apps › Installed apps* (no updates or
      system parts), largest first, with sizes close to Settings'. Folders without a size are measured after a moment.
- [ ] *Desktop*, *Microsoft Store* and *Startup* filter the list; the order menu and search work. Under *Startup*, each
      app's switch matches Task Manager › Startup apps, and turning one off there turns it off here after *Refresh*.
- [ ] *Uninstall* on something small you don't need: it asks first; *Cancel* does nothing; *Uninstall* opens the app's
      own uninstaller, and the line says *Uninstalled* once it's done (or that it's still installed if you cancel the
      uninstaller). A Store app is removed without a window.

**Smart Optimize**

- [ ] *Smart Optimize* sits above *Performance History* in the sidebar.
- [ ] The four cards stack in two columns (Cleanup over Free up memory, Protection over Speed up) with no large empty
      areas inside them; the two columns end at the same height; Speed up shows more startup apps when it has room.
      Narrow the window: they become one column.
- [ ] The banner shows your accent as a gradient (try another accent in Settings: it follows), with a lit, glowing ring
      before the first scan and no word repeated under "Ready when you are". Light theme looks right too.
- [ ] *Smart Scan*: the ring fills while the comet circles; the four tiles fill in one after another (Cleanup,
      Protection, Memory, Speed). The headline shows how much junk was found.
- [ ] Compare the Cleanup sizes with Disk Cleanup / Storage Sense where they overlap. *Clean up and optimize* frees
      about that much (files in use are skipped and said so), trims memory and flushes DNS; the tiles get checks.
- [ ] The Recycle Bin, shader caches, thumbnail cache and Update downloads are unticked by default; ticking the Recycle
      Bin and cleaning empties it.
- [ ] Protection matches Windows Security (real-time protection, definitions version and age, last scan). *Quick
      scan* runs (a few minutes), *Stop scan* stops it, *Update definitions* works. With another antivirus installed,
      the card names it.
- [ ] (Optional) Download the EICAR test file: Protection shows *Threats found* and *Remove threats* clears it.
- [ ] *Free up RAM* reports what it freed; the game or app in front isn't trimmed.
- [ ] Startup apps match Task Manager's *Startup apps*; switching one off here shows *Disabled* there (and back).
- [ ] *Flush DNS cache* and *Optimize drives* report success.

**Design overhaul (1.4.1)**

- [ ] Every card, button, field, menu, tooltip and the sidebar has smooth squircle corners (no hard tangent where the
      corner meets the edge), at 100, 125, 150 and 200 % scaling; no jagged or doubled edges, no clipped content.
- [ ] Dark theme: the background is near-black but not black, cards a step lighter, text easy to read. Light theme
      still looks right.
- [ ] The Overview's summary cards, the PC header, Memory/Storage/Health panels, the page gauge cards, the speed test
      and benchmark cards, the Smart Optimize, Gaming and Devices banners and the frame limiter glow faintly in their
      color from the bottom. Moving the pointer over them lights the edge near the pointer in that color, following it
      smoothly, brighter near the edge, fading out when the pointer leaves; the content never glows, and nothing lags.
- [ ] The sidebar floats with a gap all round, rounded and glassy with a bright rim, on the same background as the
      pages; collapsing it (button or a narrow window) still works.
- [ ] System health (1.8.2) is as tall as what it says, with no empty space under it. Make it narrower (right-click ›
      Narrower) and put it beside a chart: it takes the chart's height and its parts spread into fewer columns.
- [ ] Gauges are tick rings: lit ticks brighten toward a glowing head, colors still green/blue/orange/red, values
      glide. The page gauge cards and speed gauges have a soft orb inside. Spinners are still smooth arcs.
- [ ] Every switch: pressing swells the knob into a glass lens; releasing slides it across with a little overshoot.
      Keyboard (Space) still toggles; disabled switches are dimmed.
- [ ] Devices and Gaming search: clicking the box drops the panel (*Start typing…*); typing lists *Show all matches*
      and the best results with icons; Up/Down, Enter and clicking pick one (the box fills with its name and the page
      shows it); × clears; Esc or clicking elsewhere closes the panel; Ctrl+K and Ctrl+F jump to the box.
- [ ] Scrolling with the wheel and touchpad glides on every page; a list inside a page (startup apps, specifications)
      scrolls first, then the page. Dragging the scroll bar or using the keyboard is still immediate.
- [ ] Text: page titles and big numbers look clean (not blocky); small text stays sharp with ClearType.
- [ ] Splash: 16:9 with flowing light, the dark-mode icon with the dark theme (the white-tile icon with the light theme),
      the striped bar moving on through *Reading system information…* and *Opening dashboard…*, then fading into the
      app. With Reduce motion, no flowing light or stripes.
- [ ] Dark theme: the window, taskbar and tray icons and the sidebar/About logos are the dark-mode icon; switching to
      the light theme swaps them back at once.

**Design fixes (1.4.2)**

- [ ] Collapse the sidebar (button, or a narrow window): every icon is whole and centered in its button; the logo and
      the expand button line up with them; an update badge, if showing, shows its whole icon.
- [ ] Hover the cards that glow (dashboard summary cards, the PC header, page gauge cards, banners, frame limiter): the
      edge lights in the color already inside the card (green Graphics, blue Processor, your accent on the banners),
      as a soft glow just outside the edge with a bright line on it; no purple or second shade; it doesn't flicker
      when the pointer crosses to a neighbouring card, and buttons right next to a card still click.
- [ ] Temperatures: on Graphics and Processor, and the dashboard's GPU and CPU temperature cards, an idle PC shows a
      blue gauge and glow; under load it turns teal-green, then amber-orange near the warning level and red at the
      limit, fading between them. Other gauges keep the green/blue/orange/red scale. Check the light theme too.
- [ ] Gaming › Frame limiter: open *Apply to*, then turn the mouse wheel over the list and over the page: the list stays
      attached right under its box and the page doesn't move (a long list scrolls itself). Same with the limit picker
      and a Settings picker.
- [ ] Devices and Gaming search: type a letter; the list is exactly as wide as the search box, directly under it,
      centered (also with *Settings › Devices › Pen and Windows Ink* / *Tablet settings* set to right-handed, if the PC
      has it). Scrolling the page with the list open keeps it under the box.
- [ ] Dark theme: the Start menu entry, the desktop shortcut (if installed) and Coreloom pinned to the taskbar show the
      dark-mode icon after a few seconds (a pinned taskbar button may need sign-out or *Restart Explorer* to redraw);
      switching to the light theme puts the usual icon back. A shortcut you gave a custom icon keeps it.

**Overlay and boosts (1.4.3)**

- [ ] No search box (Devices, Gaming) shows a *Ctrl K* badge any more; Ctrl+K and Ctrl+F still jump to the box.
- [ ] The renamed *Frame limiter*: the Gaming card, its notes and messages, the sidebar search and the overlay settings
      say *Frame limiter* (nothing says *Frame pacer*).
- [ ] The in-game overlay has no outline: just the smoked glass, with the same corners and look as the preview in its
      settings (compare them side by side at a few opacities and both themes).
- [ ] The frame-time graph in a game glides smoothly and reacts at once: it moves on evenly (not in steps), a camera
      flick or a loading hitch shows as a spike within a moment, and the line follows small changes in frame time.
      It looks the same as the preview (line, fill, amber/red spikes, dashed limiter line) and follows the overlay's
      color and opacity. Move the overlay to another corner or monitor: the graph moves with it, exactly in place.
- [ ] Performance with the overlay on: play a demanding game for a few minutes with the overlay off, then on (same
      scene): average FPS and 1% low stay within run-to-run variation, frame times stay as flat (the game's own graph,
      or NVIDIA's/CapFrameX if you have one), and there is no new hitching. Task Manager › Details: *Coreloom.exe*
      shows *Below normal* priority while the game is in front and *Normal* again when Coreloom is in front.
      The log (*Settings › Diagnostics › Open log folder*) says "Frame-time graph drawing on its own thread (precise
      timer)".
- [ ] Gaming › Boosts: each card shows a category pill (*Latency*, *Performance*, *Frame stability*, *Smoothness* in
      green, *Visual fidelity*); the three new cards also show a *Recommended* line and what they don't do.
- [ ] *G-SYNC & adaptive refresh* (NVIDIA, G-SYNC or G-SYNC Compatible display): on sets NVIDIA Control Panel ›
      *Set up G-SYNC* to *Enable for windowed and full screen mode*; the recommendation names your frame limit and refresh rate (e.g. 237 FPS on 240 Hz). Off puts it back to
      full screen only. With G-SYNC switched off for the display in the control panel, the card says so. On a display
      without variable refresh, the card explains it can't be used.
- [ ] *NVIDIA shader cache*: pick 10 GB / 100 GB / Unlimited in *Size*, switch it on: NVIDIA Control Panel ›
      *Shader Cache Size* shows that size; *Limit now* under the picker matches. Changing the size while it's on
      applies at once. Off puts *Shader Cache Size* back to *Driver Default*.
- [ ] (Auto HDR was a boost from 1.4.3 to 1.4.6; since 1.4.7 it's set in Windows' *Settings › Display › Graphics*.)

**New in 1.5.1**

- [ ] Benchmarking: the Processor and Graphics card cards show your latest run's score, its parts and "Latest run ·
      date, time", with no *Your best* badge. Run the CPU benchmark again: the card shows the new score even if it's
      lower, and the **Best** badge in *Results* stays on the highest one.
- [ ] GPU scores are ten times higher: your earlier RTX 5090 result (about 37,000) now reads about 370,000 on the card,
      in the results list and in its details (each test's points too; the fps, GFLOPS and GB/s stay the same). A new
      GPU run lands in the same range.

**New in 1.5.0**

- [ ] A **Benchmarking** page in the sidebar, under Gaming. The Processor card names your processor and the Graphics
      card card your RTX 5090 (with a list to pick from if Windows shows more than one card).
- [ ] *Run benchmark* on the Processor card: the card shows the test it's on ("Ray tracing", "Multi-core · 32
      threads"), a progress bar and live clock, temperature and power; after about a minute the score appears with
      *Your best*, and a *CPU benchmark* row with a **Best** badge appears under *Results*. Run it again: the badge
      stays on the higher score, and the card says how the latest compares ("97 % of your best").
- [ ] *Run benchmark* on the Graphics card card: about 20–30 seconds; the GPU's clock and power climb in its tiles while
      it runs. Nothing flashes on screen (the tests draw off-screen). *Run both* runs the two back to back. *Cancel*
      stops a run and saves nothing.
- [ ] Click a result: every test with its rate and points (single- and multi-core for the CPU); *Clocks, voltages and
      overclocking* with the fastest core clock, boost, *Precision Boost Overdrive* ("Likely on" with PBO enabled in
      the BIOS, "Off (stock limits)" without), peak power and core voltage; for the GPU its peak clock against the
      rated maximum and the power limit against the default (raise it in MSI Afterburner or the NVIDIA app and run
      again: *Raised* with the percentage). *During the run* lists lowest, average and highest readings, and *System*
      your parts, driver, memory speed and BIOS. *Delete result* removes it (the badge moves to the next best). Esc, ×
      or clicking outside closes it.
- [ ] *Stress test*: pick *Processor*, *1 min*, *Start stress test*. The tiles show time left, stability (after two
      loops), errors and the processor's temperature, clock and power; a bar appears for each 5-second loop. It
      should end with *Passed* on a stable PC and save a *Stress test · Processor* row. Try *Graphics card* and *Both*
      too; *Stop* ends a run early (nothing is saved before the first loop). With an unstable overclock or undervolt it
      should stop with *Failed* and the error.
- [ ] Filters above the results (*Processor*, *Graphics card*, *Stress tests*) show one kind. Results are still there
      after restarting Coreloom (they're in `%AppData%\Coreloom\benchmarks.json`).

**New in 1.4.9**

- [ ] Gaming: the ring counts every boost, 9 on your PC: with all nine switches on it says 9/9. Turn one off (say
      Ultimate Performance): 8/9 and "1 boost can make your games smoother"; turn it back on: 9/9 again.
- [ ] *Boost now* turns on every boost that's off, Ultimate Performance included. Hovering Ultimate Performance on the
      Ryzen X3D still says how it affects core parking.
- [ ] Core scheduling's *Details*: the *Power plan* pill shows "Ultimate Performance" in grey, not red (hover it for
      why Balanced suits AMD's driver).

**New in 1.4.8**

- [ ] Gaming › *Performance boosts*: three rows of three cards; the cards in each row start and end on the same line,
      and the section ends on one straight line. Ultimate Performance has no yellow line (hover it on a Ryzen X3D for
      why Balanced works better). In a narrower window (two columns) the last card spans both.
- [ ] *Frame limiter* and *Shader cache* end on the same line: the pacing row and the cache list reach the bottom. No
      note under the cache list (it's on the ⓘ next to *On this PC*).
- [ ] No *CPU core scheduling* card on the page. *Details* on the *Intelligent CPU core scheduling* boost opens it over
      the page (Esc, × or clicking outside closes it). *Test a game* there, then play: the boost card says the round
      ("Testing Cyberpunk 2077: round 2 of 4.") and, after a clear gain, "Open Details to keep it."
- [ ] Memory: the donut card and the tiles end on one line; *Top processes* and *Modules* end on one line, with the
      process list showing more apps when the modules card is taller.
- [ ] Processor: *Top processes by CPU* and *Specifications* end on one line (more processes when the specifications
      are longer). Storage: two drives side by side end on one line (the shorter one's chart is taller). Smart
      Optimize: both columns end on one line. Graphics and Processor: the two *All sensors* cards end on one line.
      Devices: Bluetooth cards in a row are the same height.

**New in 1.4.7**

*Cards that fit their content*

- [ ] Memory: the usage card and the reading tiles, *Top processes* and *Modules* are each as tall as their own
      content (no empty space at the bottom of the shorter one). Two modules that both say "DIMM 1" now say
      "DIMM 1 · Channel A" and "DIMM 1 · Channel B".
- [ ] Gaming: the boost cards stack in columns, each as tall as its text; the frame limiter, shader cache and CPU core
      scheduling cards fit their content (core scheduling sits under the shader cache in the right column).
- [ ] Storage, Smart Optimize (only *Speed up* may grow, showing more startup apps), Devices (Bluetooth cards) and the
      Processor page: no card stretched to its neighbour's height.

*Processor page*

- [ ] On an AMD PC, the *AMD processor* card is right above *Cores*: the architecture badge (hover for the CPUID
      signature), reading tiles, one "Not reported here: …" line (hover for why), and five one-line tuning rows with a
      pill each (hover for the details). It reads "Read-only: Coreloom never changes limits, clocks or voltages."

*Frame limiter*

- [ ] The card is shorter: how it works is behind the ⓘ next to the title, the adaptive pacing method behind its ⓘ,
      why a limit on the limit picker's tooltip and what *Apply to* covers on that picker's tooltip; pacing is one row
      (FPS, 1% low, "even", grade).

*In-game overlay (please try in a game)*

- [ ] Graphics › overlay settings › *Show*: one row per line (FPS, GPU, CPU, RAM) with its readings as chips and an
      S / M / L size for the line; little empty space.
- [ ] *Position*: nine places including the middle; *Fine-tune X/Y* moves it a few pixels at a time; *Reset
      fine-tuning* puts it back on the place.
- [ ] *Move on screen* (or Shift + the overlay hotkey, Shift+End by default) in a game: the overlay shows a dashed
      outline, a corner grip and *Done*. Drag it somewhere; drag the grip to make it bigger or smaller (text, graph and
      spacing follow); S/M/L next to each line resizes that line. *Done* (or the hotkey again) keeps it there; it's
      still there after restarting Coreloom.
- [ ] *A place for each game* on: move the overlay in game A, then start game B (its own place, or the general one)
      and back to A (A's place). Each game shows as a chip with × to forget it.
- [ ] *Size*: Compact, Standard, Expanded change the whole overlay; the *Scale* slider sets your own; *Follow the
      screen* makes it larger on a 1440p or 4K display than on 1080p (and the same physical size across Windows'
      scaling settings).
- [ ] The overlay still lets clicks through to the game except while moving it.

*Intelligent CPU core scheduling (please try on the Ryzen 9 9950X3D)*

- [ ] Gaming › *Performance boosts*: *Auto HDR* is gone; *Intelligent CPU core scheduling* (Frame stability, Ryzen
      X3D) is in its place. On a single-CCD or all-alike processor it says there's nothing to choose between.
- [ ] Its card (under the shader cache): "2 CCDs · 3D V-Cache on one", *Cache cores 8 cores · 96 MB L3* and
      *Frequency cores 8 cores · 32 MB L3*, and pills for the AMD 3D V-Cache driver and service, AMD's preference,
      Game Mode and the power plan (hover each). Compare with AMD's chipset driver being installed and
      `sc query amd3dvcache` in a terminal.
- [ ] With *Ultimate Performance* on: its pill is red and the Ultimate Performance boost says it's better off here;
      *Boost now* leaves it alone.
- [ ] Turn core scheduling on and play a game: after ~5 s the card shows each CCD's share of the load and says e.g.
      "Cyberpunk 2077: 85 % of the load on the cache cores" (green). Task Manager › Performance › CPU (logical
      processors) should agree: the second CCD mostly idle/parked.
- [ ] *Test a game*, then play the game normally for about 2½ minutes (same area, no menus): the card counts the
      rounds ("Round 2 of 4 · cache cores · 18 s left"). Task Manager › Details › the game › *Set affinity* shows CPU
      0–15 ticked during the cache rounds and all CPUs otherwise. At the end it either offers *Keep* with the gain, or
      says there was no clear gain. Note what it says.
- [ ] *Keep*: the game shows as a chip; next time it starts, its affinity is CPU 0–15 (unless AMD's driver already
      keeps it on the cache cores, which the card then says). × removes it.
- [ ] Turn core scheduling off: the game's affinity goes back to all CPUs.
- [ ] A game with anti-cheat (e.g. Valorant, Fortnite): a test says Windows refused to change its cores, and nothing
      else happens.

**New in 1.4.6**

*Memory clean-up and logs*

- [ ] Smart Optimize › *Free up RAM*: after it runs, *Process details* lists every process with PID, memory before and
      after and what was reclaimed (trimmed), or why it was skipped (the app in front, Coreloom, Windows' own) or
      failed (e.g. access denied for a protected process). The filter switches between all, trimmed, skipped and
      failed; the totals line says "ended 0" (Coreloom never ends a process).
- [ ] *Open logs* on that card opens *Settings › Logs* filtered to the memory entries; each line has a timestamp.
- [ ] *Settings › Logs*: search finds text in messages; the level and category boxes filter; *Clear filters* resets them;
      *Copy* puts the shown lines on the clipboard; *Open logs* opens the log folder. *Settings › Diagnostics* has
      *View logs*.

*Games added by hand*

- [ ] Gaming › *Add game*: pick a game's .exe (try one Coreloom didn't find, e.g. an itch.io or emulator game). The
      card suggests a name; change it, pick a picture or *Use icon* (the program's icon), and save. The game shows with
      "Added by you", in the list and the grid, and *Play* starts it.
- [ ] *Edit* on its card changes the name, program or picture; *Remove from my games* takes it out (and its own
      frame limit).
- [ ] While it runs, it shows as playing, the overlay counts its frames, and *Apply to* › the game sets a limit for
      its program (check in the NVIDIA Control Panel › Manage 3D settings › Program settings).

*Lighter while gaming (please measure on the Ryzen 4000 / GTX 1650 PC)*

- [ ] *Settings › Monitoring*: *Sensor refresh interval* offers 0.25 s, 0.5 s, 1 s, 2 s (lighter) and 5 s (lightest);
      *Lighter monitoring while gaming* is on, with its interval (1 s, 2 s or 5 s).
- [ ] With a game in front, the status bar shows the slower interval and "lighter while gaming"; the log says "Game
      in front: … lighter monitoring". Alt-Tab out: the interval comes back.
- [ ] *Settings › Diagnostics* shows what each part costs (sensor reading, window and overlay text, overlay graph,
      overlay frame counter) and the interval in effect.
- [ ] Overhead, in the same in-game benchmark or a fixed spot, three runs each, noting average FPS and 1% low
      (from the game, CapFrameX or PresentMon, not from Coreloom's own overlay):
      1. Coreloom closed (also from the tray);
      2. Coreloom running in the tray, overlay off;
      3. Coreloom with the overlay on (FPS and graph);
      4. as 3 with *Lighter monitoring while gaming* off and the refresh interval at 0.5 s (the heaviest setting).
      Send the numbers with a screenshot of *Diagnostics* taken during run 3.

*AMD processor card*

- [ ] On an AMD PC, Processor shows *AMD processor* with the architecture and codename (e.g. "Zen 2 · Renoir" for a
      Ryzen 4000), the type (laptop or desktop) and "Family … · model … · stepping …"; instruction sets and features
      as chips. Specifications list CPUID, instruction sets and features (on Intel too).
- [ ] The readings it reports show as tiles (as administrator with PawnIO: package power, and PPT, TDC, EDC, SoC,
      fabric and memory clocks on models whose SMU table LibreHardwareMonitor knows); the others are listed under
      *Not reported* with why.
- [ ] *Limits and tuning*: a desktop with a known model shows "Stock PPT … W"; a laptop says the maker sets the
      limits. After a heavy all-core load for a minute (a render or compile), PBO says "Looks off" or "Likely on".
      Curve Optimizer, Eco mode and manual clocks are unavailable, with where to change them; nothing can be changed.
- [ ] Every processor: *Boost* (over 100 % while boosting) and *Performance limit* (100 % "Not held back"; lower on
      battery or when hot) tiles.

*Adaptive frame pacing (NVIDIA)*

- [ ] Gaming › *Frame limiter*: *Adaptive frame pacing* with "Top pick", "Frame stability · 1% lows · Smoothness" and
      its description, off.
- [ ] Turn it on and play a library game for a minute or two: the status counts "Measuring: … of 45 seconds of play",
      then says it set the game's limit (e.g. "Set Cyberpunk 2077's limit to 90 FPS"), and the chip under *Apply to*
      shows "90 FPS · adaptive". The log (*Gaming*) has each step.
- [ ] Either the frame rate settles at the limit within ~15 s, or the status says the limit applies from the game's
      next start; restart the game and check it is limited.
- [ ] Under *Apply to* › the game, *Frame generation in …* (2×, 3×, 4×) changes the limits it picks (whole rendered
      frames; at least 80 FPS with 2×).
- [ ] A game you gave a limit yourself: the status says adaptive pacing leaves it alone.
- [ ] Turn it off: its limits are removed (chip gone, NVIDIA Control Panel back to the all-games limit).
- [ ] Without an NVIDIA driver: it suggests a limit to set in AMD Software instead of setting one.

**Fixes (1.4.5)**

- [ ] On the desktop (no game in front, FPS "—"), the overlay shows the graph's place as a flat line under the FPS line.
- [ ] In a game, the frame-time graph shows and glides under the FPS line, the same look as the preview; it follows
      the overlay when it moves to another corner or monitor.
- [ ] With the frame limiter on, there's no green pill with the limit next to FPS any more.

**Fixes (1.4.4)**

- [ ] Gaming › *G-SYNC & adaptive refresh* with G-SYNC on: no yellow warning under the card.
- [ ] Devices and Gaming search: clicking the empty box shows just *Start typing…* (no second line about Ctrl+K).
- [ ] Gaming › Your games: Assassin's Creed and any other game that showed initials gets its cover (or the store's wide
      picture) within a few seconds of opening the page, with *Finding pictures for your games…* showing meanwhile
      if it takes a moment. The pictures stay after a restart (they're in `%LOCALAPPDATA%\Coreloom\Artwork`). A game
      that isn't on Steam (e.g. Valorant) keeps its initials.

**Gaming**

- [ ] (2.1.0) Ten boosts, all the same size: two rows of five in a large window, five rows of two in a smaller one, never
      a row that isn't full. No *Ultimate Performance power plan* and no *Maximum graphics card performance*. If one was
      on, your earlier power plan is active again (Control Panel › Power Options) and the NVIDIA Control Panel's *Power
      management mode* is back at its default; *Settings › Logs* (Gaming) says so once.
- [ ] (1.8.4, 1.8.5) No frame limiter section. The NVIDIA shader cache's size is at the bottom of its card (the driver's
      current limit when you point at it). Nothing on a boost is yellow: notes, *Restart to finish* and *Not available*
      are in the card's usual colors. The banner's tiles read Games, Display, **VRR** (On when G-SYNC is on) and
      Driver. If you had adaptive pacing on, its per-game limits are gone from the NVIDIA Control Panel after Gaming
      first opens; a limit you set yourself is still there (*Max Frame Rate*).
- [ ] (1.8.4) *Keep shader caches*: switching it on sets `Autorun` to 0 under
      `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\D3D Shader Cache` (regedit), off sets it
      back to 1. Its line shows the caches' total; hover it for each cache.
- [ ] (1.8.5) CPU cache optimization: on a processor with one L3 cache (most Intel chips, a one-CCD Ryzen) it says
      *Not available* and why. On a two-CCD Ryzen, switch it on, open Chrome or Edge, Discord and Spotify, and play a
      library game. With a non-X3D Ryzen (or an X3D on Ultimate / High Performance) the boost says *Keeping N
      background apps off …* within a few seconds; in Task Manager › Details › right-click Chrome › *Set affinity*
      only the other CCD's processors are ticked, and the game's are all ticked. On an X3D with AMD's driver and the
      Balanced plan it says it leaves things to AMD and changes nothing. 30 seconds after you quit the game (or when
      you switch it off, or close Coreloom) the apps have every processor again. *Details* lists each CCD with its L3,
      which one the game has, and the apps moved. Note any app that kept fewer processors afterwards.
- [ ] (1.8.4) VRAM management: switch it on and play a library game for a few minutes. The boost says *Watching
      game: x of y GB in use*, close to Task Manager's *Dedicated GPU memory*; after you quit, it shows the result and
      *Details* has the game's recommendation. A heavy game at its highest textures on a smaller card should say
      *Tight* or *Too full*.
- [ ] *Gaming* sits right above *Graphics* in the sidebar; *Settings › Updates* is now the last item in Settings, below
      *About* (the update dot still shows there, and the sidebar's update badge still opens it).
- [ ] *Your games* lists the games installed with each launcher you use (Steam, Epic, GOG, Xbox / Game Pass, Ubisoft,
      EA, Battle.net, Riot). Nothing that isn't a game (Steamworks redistributables, Proton, SteamVR, Unreal Engine,
      dedicated servers) and no DLC as separate entries. Note any game that is missing or doubled.
- [ ] Steam games show their library art in both views; others show their cover, banner, icon or initials. *List*
      and *Grid* switch views (kept after a restart); search, and *Recently played / Name / Size* order, work.
- [ ] Games without a picture (Ubisoft, EA, Battle.net, Riot, GOG, Epic without a cover) get one by themselves a few
      seconds after the page opens, without asking; note any game that shows another game's picture (it should rather
      keep its initials).
- [ ] *Play* starts the game through its launcher and the game is **not** elevated (Task Manager › Details ›
      *Elevated* column says No). The folder button opens the game's folder.
- [ ] With a library game running and the page open: the banner shows *Now playing* with its FPS (close to the
      overlay's), and the game's card or cover is marked *Playing*.
- [ ] Boosts: each switch matches Windows (Settings › Display › Graphics for HAGS and windowed games, Control Panel
      Settings › Gaming for Game Mode and *Record what happened*) and the NVIDIA Control Panel (*Shader Cache Size*, *Set
      up G-SYNC*). Flip each on and off and check it there.
- [ ] HAGS shows *Restart to finish* after switching it, and *On*/*Off* correctly after the restart.
- [ ] *Boost now* turns on every switch that was off and says how many; the ring counts the boosts this PC can use
      (10/10 on a two-CCD Ryzen with an NVIDIA card, 8/8 with one L3 and no core choice).
- [ ] Shader cache: the switch matches *Shader Cache Size* (10 GB or more) in the NVIDIA Control Panel; the sizes look
      plausible next to `%LOCALAPPDATA%\NVIDIA\DXCache` and `D3DSCache`. After a driver update the notice appears once
      and *Got it* hides it.
- [ ] On a PC without an NVIDIA card: the power mode, shader-cache and G-SYNC switches explain why they can't be used,
      and the VRR tile shows a dash.

**In-game overlay**

- [ ] (1.4.1, 1.4.3) The overlay is a rounded glass panel without an outline; FPS is bigger and bold; a frame-time graph sits
      under the FPS line (after it in the one-line layout) and moves smoothly; stutters show as amber/red spikes. With
      the frame limiter limiting the game (all games or its own limit), a dashed green line on the graph shows the
      limit (since 1.4.5 there is no green mark next to FPS). The graph can be turned off in the overlay's settings, where the preview shows
      a sample trace.
- [ ] *Graphics*: the *In-game overlay* switch sits on the same line as *Clock limits*; the clock limits text wraps when
      the window is narrow. The switch turns the overlay on and off, and the End badge shows the hotkey.
- [ ] Turned on, the overlay appears in the top-left corner with FPS, GPU, CPU and RAM lines and a rounded, see-through
      background. It never takes focus, clicks pass through it, and it's not in the taskbar or Alt+Tab.
- [ ] Start a DirectX 11 or 12 game (windowed or borderless): FPS, frame time and 1% low match the game's own counter
      or the NVIDIA overlay within a few percent. Alt+Tab to the desktop: FPS turns to "—".
- [ ] Try a Vulkan game and an exclusive-fullscreen game; note whether FPS and the overlay show.
- [ ] Press End in the game: the overlay hides; again: it shows. The game still receives End. Before the overlay was
      ever turned on, End did nothing.
- [ ] *Customize*: every checkbox, position (eight cells), layout, slider, color dot and hex box changes the preview and
      the real overlay right away; the choices are kept after a restart. *Reset look* restores the defaults but keeps
      the switch and hotkey.
- [ ] Hotkey: click the hotkey button, press Ctrl+Shift+O; it shows "Ctrl + Shift + O" and works in a game. Esc while
      waiting cancels; *None* turns the hotkey off; *End* brings it back.
- [ ] With two monitors, the overlay follows the game to the monitor it runs on, and keeps its distance from the edge
      at different scaling.
- [ ] With the overlay on, Coreloom's CPU use stays low (Settings › Diagnostics), and turning it off stops the
      "Coreloom-FrameRate" trace session (`logman query -ets` doesn't list it).

**Detail pages**

- [ ] The GPU, CPU, Memory, Storage and Network pages are populated, and *Raw sensors* lists
      LibreHardwareMonitor's sensors.
- [ ] *GPU*: the Specifications card sits next to *VRAM usage* with the same height; its list scrolls inside the card,
      and once it reaches the end the wheel scrolls the page.
- [ ] *GPU* and *Processor*: long sensor lists show as two columns of similar height (a split group continues as
      "…, continued"); in a narrow window they stack. The *Raw sensors* switch still works.
- [ ] Nothing is shown under *Settings* at the bottom of the sidebar.
- [ ] Hovering a chart shows the crosshair and tooltip, and the 60s/5m/15m/1h selector and pause work.
- [ ] *Performance History*: picking metrics stacks the charts, hover is synchronized, and *Export CSV*
      writes a file.

**Vendor marks**

- [ ] The *Processor* page shows an *AMD* mark next to the CPU name, and the *GPU* page shows an *NVIDIA* mark next
      to the GPU name. Without logo files these are plain-text badges; that is expected.
- [ ] (Optional) Put `nvidia.png` and `amd.png` (official logos you downloaded, transparent PNG) in
      `%AppData%\Coreloom\Vendors`, restart, and check they replace the badges and read well in dark and light
      themes. Add `-on-dark` / `-on-light` versions if one theme is hard to read.

**Tray**

- [ ] The tray tooltip shows CPU/GPU/RAM.
- [ ] Right-click shows Open, Pause, Settings, Check for updates and Exit.
- [ ] Minimizing and closing hide to the tray (by default). *Exit* quits.

**Single instance and startup**

- [ ] Starting Coreloom a second time brings the first window forward instead of opening a second copy.
- [ ] *Settings → Desktop → Start with Windows*: after signing out and back in, Coreloom starts (minimized if
      chosen).
- [ ] Starting Coreloom by hand shows the Windows administrator prompt once; *Settings → Diagnostics* says
      "Running as administrator".
- [ ] With *Start with Windows* on, a *Coreloom startup* task exists in Task Scheduler (Run level: highest).
      After signing out and back in, Coreloom starts **without** a UAC prompt.
- [ ] Turning *Start with Windows* off removes that task, and no *Vigil* entry remains under
      *Settings → Apps → Startup*.
- [ ] If you used Vigil before: the first start imports your settings from `%APPDATA%\Vigil`.

**Memory and speed (leave it running)**

- [ ] Open *Settings → Diagnostics* and note the working set, managed heap and handle count. Click through every
      page twice, then leave Coreloom open for an hour: the managed heap should settle and the handle count
      should stay flat. Steady growth is a leak: export a diagnostic report and send it.
- [ ] Coreloom's CPU use in *Settings › Diagnostics* stays around 1 % or less at a 1 s interval; it should drop to about zero
      while the window is minimized to the tray.
- [ ] Page switches feel instant and charts keep scrolling smoothly. The log's first lines show the animation
      rate in use (for example "animation 240 fps").

**Icon**

- [ ] `Coreloom.exe` shows the Coreloom icon in File Explorer, the taskbar, Alt+Tab and the tray. If an old icon
      shows, run a freshly named copy or restart Explorer; Windows caches icons.

**Alerts**

- [ ] *Settings → Alerts*: add a rule, for example GPU temperature above 30 °C for 5 seconds.
- [ ] A Windows notification appears.
- [ ] The notification doesn't repeat until the value drops back and the cooldown passes.

**Sleep and drivers**

- [ ] Sleep and resume the PC. Values continue within about 10 seconds.
- [ ] (Optional) Update or reinstall the NVIDIA driver while Coreloom runs. GPU values come back by themselves.
      *Settings → Diagnostics* shows NVML recovering.

**Overhead**

- [ ] With the dashboard open, Coreloom's own usage in *Settings › Diagnostics* stays low (note the numbers).
- [ ] When minimized, Task Manager shows Coreloom's CPU close to zero.

## 5. Installer and portable build

```powershell
./build/build.ps1 -Version 1.0.0-beta.1 -Package
```

**Expect:** `artifacts/release` contains these files:

- `Coreloom-1.0.0-beta.1-win-x64-Setup.exe` (needs Inno Setup)
- `...-Portable.zip`
- `SHA256SUMS.txt`

Then check the following:

- [ ] The installer runs without an administrator prompt, installs to
      `%LOCALAPPDATA%\Programs\Coreloom` and starts Coreloom (Windows shows its administrator prompt for the app).
- [ ] The installer, the Start menu entry, the desktop shortcut and the uninstall entry show the Coreloom icon.
- [ ] Uninstalling from *Settings → Apps* removes the program (and, after one administrator prompt, the
      *Coreloom startup* task) and keeps your settings.
- [ ] Unzipping the portable build elsewhere and running it creates a `Data` folder next to `Coreloom.exe`.

## 6. Automatic updates (after publishing two releases)

Both kinds of copy update themselves: an **installed** copy (from `Coreloom-<version>-win-x64-Setup.exe`) runs the
new installer, a **portable** copy (the unzipped `…-Portable.zip`) unpacks the new zip and copies it over its own
folder. Test both. First check that each release has its files: the release page should list `…-Setup.exe`,
`…-Portable.zip` and `SHA256SUMS.txt`. If a release only shows "Source code", open *Actions → Release → Run
workflow*, enter its tag (e.g. `v1.0.0`) and run it; the files are added to the release.

**Getting onto the first version with *Install update*.** Versions up to 1.1.0 can't do this yet:

- An installed 1.0.0 or 1.1.0 updates itself with its own button (*Download and install* or *Restart to update*).
- A portable 1.0.0 or 1.1.0 only links to GitHub. Update it by hand once: download the new `…-Portable.zip`, exit
  Coreloom from the tray, and extract the zip over the old folder, replacing files (the `Data` folder with your
  settings stays). From then on it updates itself.

**Install update in action.** Use pre-releases so nobody else sees the test versions (only copies with *Include
pre-release versions* on do), and delete them afterwards.

1. In each copy, open *Settings → Updates*. **Expect:** *You're up to date*, *Update automatically* on.
2. Turn on *Include pre-release versions* and turn *Update automatically* **off** (so you can see the button before
   anything downloads).
3. Add a `## [<next version>-test.1]` section (e.g. `1.2.1-test.1`) to `CHANGELOG.md` with a sentence and a few
   bullets (see RELEASING.md), commit, then tag and push `v<that version>`. Wait for the Release workflow to finish.
4. Click *Check for updates*.

**Expect:**

- [ ] *Coreloom <version> is available*, then a *What's new* card with your sentence and bullets and two buttons:
      **Install update** and *Skip this version*. Nothing links to GitHub.
- [ ] The sidebar badge says *Update available*, and the tray menu has *Install update to <version>*.
- [ ] **Install update**: a progress bar while it downloads and verifies, then *Coreloom will close and reopen in a
      moment*. Coreloom closes and comes back by itself on the new version with the *Coreloom was updated to …*
      banner. *Settings → About* shows the new version.
      - Installed copy: a small Setup progress window appears in between.
      - Portable copy: the splash appears with *Updating Coreloom to <version>*.
- [ ] Portable copy: your settings (theme, dashboard layout) are unchanged, `portable.txt` is still there, and a
      few seconds after it reopens there's no `.coreloom-update` folder next to `Coreloom.exe` (it's hidden; turn on
      hidden items in Explorer to check).
- [ ] The tray item works too: publish another test version, then right-click the tray icon → *Install update to …*.

Then the automatic paths, with *Update automatically* back on (publish another pre-release for each):

- [ ] **At the next start:** let it download, then exit Coreloom from the tray and start it again. It installs
      before the dashboard opens and comes back on its own.
- [ ] **While idle:** let it download, close the window to the tray and leave the PC alone for about 20 minutes
      (no games or renders running). Coreloom updates and returns to the tray; a notification says it was updated.
- [ ] *Skip this version* hides the badge, and the skipped version isn't offered again by automatic checks.

When you're done, delete the test pre-releases (and their tags) on GitHub and turn *Include pre-release versions*
off again.

## 7. What to send back

Send the following:

- `diag-standard.md` and `diag-admin.md` (computer and user names are already redacted).
- The checklist above, with failures marked.
- Screenshots of anything that looks wrong.
- The log folder: *Settings → Diagnostics → Open log folder*.

## 8. On a Mac

GitHub's Macs check every build of Coreloom for Mac, but they are virtual machines without sensors. On a real Mac
(Apple silicon or Intel, macOS 14 or later), these are worth trying, in this order:

1. **Install.** Download the disk image for your Mac from the README's buttons, drag Coreloom into Applications and
   open it. macOS should say it could not verify Coreloom; *System Settings › Privacy & Security › Open Anyway*
   opens it, and it opens without asking from then on.
2. **Readings.** Overview, Processor and Graphics: on Apple silicon the performance and efficiency cores' clocks,
   CPU, GPU and Neural Engine power, the whole Mac's power, temperatures and (on Macs with fans) fan speeds should
   all have values. Compare utilization with Activity Monitor and memory with its Memory tab (binary units).
   Run `sudo powermetrics --samplers cpu_power,gpu_power -n 1` to compare the power figures. Make the window
   narrow and wide: the Overview's top card should always show every spec, in one or two columns (fixed in 1.6.1).
3. **Window, menu bar and Dock.** The close, minimize and zoom buttons sit inside the sidebar's glass at its top
   left, with the collapse button on their line at the right (1.8.1); they still close, minimize and zoom, with the
   sidebar wide and narrow, after resizing the window and after full screen. The menu bar item's readings, *Pause*,
   *Settings…*, *Quit*; closing the window keeps Coreloom in the menu bar (and hides its Dock icon if that's on);
   clicking the Dock icon brings the window back.
4. **Menu bar readings (1.8.1).** *Settings › Menu bar*: turn on a few modules. Each should appear in the menu bar as
   its own item, white on a dark menu bar and black on a light one, keep its width as the reading changes, and
   update every second. ⌘-drag one to move it; click one for *Open Coreloom*, *Menu Bar Settings…* and *Quit*.
5. **Your desktop picture (1.8.1).** On a MacBook or iMac, the Overview's picture shows your own desktop picture.
   Change the wallpaper: the picture follows within half a minute. With a wallpaper kept in Downloads, Customize
   says so and offers *Show it*; macOS may then ask once. *Show my desktop picture* off brings back Coreloom's.
6. **Devices.** *Allow Bluetooth…* should bring up macOS's prompt; after *Allow*, your accessories and (for Apple's
   own) their batteries appear. Connect and disconnect one. Rename one with the pencil (1.8.1): Enter keeps the
   name, Esc cancels, an empty name goes back to the device's own, and macOS's Bluetooth settings keep its name.
7. **Gaming.** Your Steam and Epic games appear with pictures; *Play* starts one through its launcher. Turn on the
   Metal HUD and start a Metal game: Apple's overlay shows. *Full power on the charger* asks for your password.
8. **The in-game overlay.** ⌥⌘O over a full-screen app or game; Customize on the Graphics page. With the overlay on,
   turn readings on and off on the Graphics page (1.8.3): the readings change in place, never stretched or squeezed,
   and stay in their corner; try each corner, a bigger size and *Move on screen*.
9. **Benchmarks.** Run the CPU and GPU benchmarks and a 1-minute stress test. Compute scores are ten times what
   1.8.0 showed, and results saved before are converted (1.8.1).
10. **Backgrounds (1.8.2).** *Settings › Appearance › Background*: a gradient, a color, each picture and one of your
   own (a HEIC from Photos too); the sidebar and cards frost what's behind them as you scroll. *Translucent* shows the
   desktop through the whole window. Resize the window and switch to full screen: the background fills it again.
11. **Banners and buttons (1.8.3).** Gaming and Smart Optimize: the light from the top edge stays behind the text, the
   dial sits in the middle of its tile, and *Smart Scan* runs a comet along the dial. Every main button (*Boost now*,
   *Smart Scan*, *Install update*, *New update available*) reads clearly: white text on charcoal glass.
12. **Buttons and speed tests (1.8.4, 1.8.5).** *Connect* on a Bluetooth card, *Pair a new device*, *Play* and the
   other main buttons in cards are filled with your accent; *Disconnect*, *Refresh* and the banners' buttons are
   charcoal glass. The drive and internet speed tests and the Memory page's top card have the Gaming banner's light
   from the top edge.
13. **Smooth gradients (1.8.6).** Over the Coreloom gradient and over a picture, look closely at the glass cards, the
   banners' light, the dials' glow and the graphs' fills: no blocks or steps, in dark and light. (A very faint grain
   over the window is what keeps them smooth.)
14. **The look (1.9.0–1.9.2).** Inter and the 1.8.6 corners, the sidebar's bar with its accent line, tick-ring gauges
   with their gradient (the memory and drive rings too since 1.9.2), switches in your accent colour, buttons in 1.9.0's
   colours (light glass for secondary actions, the accent for main ones and *New update available*), dark glass cards
   with a hairline rim that still glow in their colour; pages blur away and rise in card by card, titles type
   themselves in, charts draw their lines in. *Reduce motion* turns the motion off. On a Retina screen, nothing looks
   soft or misaligned.
   *Settings › Appearance › Sidebar* (1.9.2): the four surfaces, *Drop shadow* and *Blur strength* change the sidebar at
   once, over the Coreloom gradient and over a picture; restart and the choice is kept.
   *Settings › Appearance › Gradient noise* (1.9.3): from the far left (no grain, over the banners or the window) to
   the far right (twice the grain); the header's selected range on its lighter shape, the Live badge as tall as the
   picker.
15. **Glow and icons (1.9.4).** Move the pointer along the edge of any glowing card (the Overview's cards, the Graphics,
   Processor, Memory, Storage and Devices pages): the light around the edge fades out softly, with no straight edge
   where it stops, also at the corners. The icons in the cards' tiles sit in the middle, the thermometer too, and look
   the same size. The Overview's Mac picture has no coloured glow behind it.
16. **The Mac's Gaming boosts (1.9.4).** On the Gaming page, the eight new cards (High Power Mode automation … the
   background application governor) and no Metal Performance HUD. Turn each on and open its *Details*:
   - *High Power Mode automation* on a MacBook Pro (or another Mac) with High Power Mode: macOS asks for your password
     once. Start a game on the charger: within a few seconds *System Settings › Battery* (or `pmset -g custom`) shows
     High Power under *Power Adapter*; quit it and about a minute later your earlier mode is back. On battery nothing
     changes. Turn the switch off: the password is asked again and `/etc/sudoers.d/coreloom-powermode` is gone. On a
     Mac without High Power Mode the card says so and can't be turned on.
   - *Unified memory pressure guard*: with a game and a few big apps open, the pressure, compressed memory and swap
     match Activity Monitor's Memory tab, and the apps it suggests quitting are the big ones (never the game).
   - *Thermal headroom optimizer*: during a long session the headroom changes as the Mac warms (on a MacBook Air most).
   - *Performance core workload monitor*: with a game running, the apps listed and their share on performance cores
     look plausible next to Activity Monitor's CPU tab; a busy browser shows as competing.
   - *MetalFX graphics optimizer*: a game you know uses MetalFX (its graphics settings offer MetalFX upscaling or frame
     generation) is listed with those features; a game without it shows *Not used*.
   - *ProMotion & display pipeline optimizer*: each display's name, refresh rate (ProMotion on a MacBook Pro), HDR and
     resolution match System Settings › Displays; setting the refresh rate to 60 Hz brings the suggestion back.
   - *Native Apple silicon detection*: an Intel-only game or app shows as *Intel (Rosetta 2)*.
   - *Background application governor*: tick an app, *Quit ticked apps*: it quits (an app with unsaved work asks
     first and stays). Keep a couple of apps for a game, start that game: they quit; quit the game: about ten seconds
     later they reopen in the background. Turning the governor off reopens anything it quit.
   - If you had turned on the Metal Performance HUD in 1.9.3, it's off after updating.
17. **Updates.** When a newer version is out, Settings has a red dot and the sidebar's *New update available* button
   opens *Settings › Updates*. Once a newer version is out, *Coreloom › Check for Updates…* downloads it; *Install update* quits
   Coreloom, replaces it and opens the new version (`~/Library/Logs/Coreloom/update.log` says what happened).

Send back screenshots of anything that reads wrong, with the report from *Settings › Diagnostics › Export
diagnostic report*.

## 9. Your phone (Coreloom Connect, 1.7.0; the Overlay tab, 1.8.0)

Coreloom Connect has been tested against its real server in a phone-sized browser, and on GitHub's Windows and Mac
machines over loopback, but not with a real phone on a real home network. With your PC or Mac and your phone on
the same Wi-Fi:

1. **Turn it on.** *Settings › Connect*, flip the switch. On Windows, Coreloom adds the *Coreloom Connect* firewall
   rule (`netsh advfirewall firewall show rule name="Coreloom Connect"` lists it); if the card says your network is
   *Public*, use *Network settings* to set it to *Private*. On a Mac with the firewall on, macOS may ask whether
   Coreloom may accept incoming connections: allow it.
2. **Pair with the camera.** Point the iPhone's Camera (or Android's camera or Google Lens) at the QR code and tap
   the link. Coreloom opens in the browser, already paired, and the desktop lists the phone as *Connected now*.
3. **Pair with the code.** On a second phone (or after *More › Forget this computer*), type the address shown in
   *Settings › Connect* into the browser, enter the six-digit code and a name. A wrong code says so; five wrong codes
   replace the code on the desktop.
4. **Readings.** Compare the Overview's GPU and CPU gauges, temperatures and power with the desktop: they should
   match within a second or two. Visit Graphics, Processor (every core) and More (memory is at its top).
5. **Add to Home Screen.** iPhone: *More › Add to Home Screen*, then Share › *Add to Home Screen*. Android: ⋮ ›
   *Add to Home screen*. Open it from the icon: it should open full screen and connect without pairing again.
6. **Coming and going.** Lock the phone for a minute and unlock it; turn Wi-Fi off and on; quit and reopen Coreloom
   on the computer. The phone should show *Reconnecting…* and then *Live* again by itself.
7. **The Overlay tab (1.8.0).** Start a game on the PC and open *Overlay* on the phone: the game's name, its FPS and
   frame time, and the frame-time graph should move with the game, with the readings the in-game overlay shows.
   Turn the in-game overlay off on the PC: the phone's keeps going. Tap readings under *Show* to add or remove
   them (the PC's overlay doesn't change), then *Same as my computer*. Tap the full-screen button and turn the phone
   sideways; leave it for a few minutes: the screen should stay on. On a Mac the tab shows readings without a frame
   rate.
8. **Messages and updates (1.8.0).** A wrong pairing code's message and the *Reconnecting…* banner should leave after
   five seconds. When the computer has a newer Coreloom, the phone shows a bar saying so; × closes it for that
   version.
9. **Removing.** *Remove…* next to the phone in *Settings › Connect*: the phone should say it was removed and offer to pair again.
   Turning Connect off should make the phone show that it can't reach the computer (and, on Windows, remove the
   firewall rule).

Send back the phone's model, its browser and its version, and screenshots of anything that looks wrong or reads
differently from the desktop.
