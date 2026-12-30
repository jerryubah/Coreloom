# Changelog

All notable changes to Coreloom (formerly Vigil) are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/). The release workflow copies the section that matches the tag
into the GitHub release notes, so keep each version's heading in the form `## [x.y.z]`.

## [2.0.2] - 2026-12-30

Overclocking & Undervolting on Windows gets presets that all aim for your score target, undervolts included, and a new layout. The Gaming page has ten boosts now.

### Highlights

- **Every preset reaches for your score target (Windows, NVIDIA).** The presets were fixed values up to now, and said nothing about your score. Now each one finds its own settings on your card that reach the target, then proves them with the long stability test:
  - **Quiet undervolt** looks for the least power that does it. It starts at 70 % of your card's power limit, gets the speed back with a lower voltage and faster memory, and allows a little more power only when that isn't enough, up to 90 %.
  - **Efficient undervolt** does the same from 85 to 95 % with gentler settings, further from your card's limits.
  - **Balanced overclock** is the smallest overclock at your card's own power limit. It's what *Find settings* did in 2.0.0.
  - **Performance overclock** doesn't stop at the target. It finds the most your card holds.
- **You see what each one costs in power.** Coreloom measures the watts under full load during the long test, so a preset shows them beside its score, with the difference to stock.
- **Found once, applied at once.** A preset that has found its settings goes on your card with one press, without another test. Raise the target and it offers to find new ones.
- **A new layout for the section.** One banner with your score on a dial, the target and your stock score marked on it, the target box and how your card runs now. Under it four equal preset tiles, then the stabilizer, the restart setting and the latest activity in one strip.
- **Ten boosts in even tiles.** *Ultimate Performance power plan* and *Maximum graphics card performance* are gone from the Gaming page. The other ten are the same size, five in a row or two in a smaller window, and each has one line that tells you what it found.

### In detail

- The searches have been tested with a simulated card so far. On your card nothing counts as proven until it has passed the long test there, and *Reset to stock* undoes it all.
- Settings you've already proven are kept. Your score target's result becomes *Balanced overclock*, and a proven overclock above it that also reaches the target becomes *Performance overclock*.
- If one of the two removed boosts was on, Coreloom puts back what you had, once: the power plan that was active before *Ultimate Performance*, and the NVIDIA driver's default power mode.
- An undervolt never lets the clock go higher than your card's own highest at stock, plus 45 MHz for each step of extra power it needed. Coreloom still never sets a voltage, and the power limit stays inside the range your card's firmware allows.
- Whether an undervolt reaches your target depends on your card and the target. If it can't, the preset proves the most it found and says how close it got.
- A preset takes the length of the stability test plus about 15 to 20 minutes to find.
- *Automatic undervolt* and *Stock* are gone from the presets: the undervolt presets do the first one's work with your score in mind, and *Reset to stock* is in the banner. On a card whose power limit can't be changed, the automatic undervolt is in *Curves & fans*.
- The activity log has the last search step by step, with the score and the watts of each one.
- The dial's panel in the Game Boost banner is narrower, in line with the new section's.

## [2.0.1] - 2026-12-23

The in-game overlay gets two new views on Windows, Compact and Expanded, and tells you much more about the game you're playing.

### Highlights

- **Compact and Expanded.** Compact is a small panel: your frame rate and the real one, the resolution the game renders at and shows, the frame time, 1% low, and the graph along its bottom edge. Expanded adds 0.1% low and the longest frame of the last minute, a graph with marks for its frame times, rows for your graphics card, processor, memory and the game, what fills the game's graphics memory, and its pipelines. Ctrl + the overlay's hotkey (Ctrl + End) switches between them while you play. Your overlay from before is still there as *Lines*, with everything you chose for it.
- **Real FPS is back.** While a game uses frame generation, the overlay shows the frames the game renders itself beside the frames you see, with the factor and what makes them, like *DLSS 2×*. Without frame generation there's one number, not the same one twice.
- **Rendered and shown resolution.** *2288×960 to 3440×1440* tells you what upscaling starts from.
- **What the game uses.** Its share of the processor, its busiest thread, its memory, the graphics memory it holds and what fills it (textures, render targets, geometry, ray tracing, streamed textures, copies), Windows' budget for it, shared memory, and how many pipelines are ready.
- **Suggestions, if you want them.** Off by default. Turned on, the overlay says what holds your frame rate back, like *GPU is the limit*, and one thing to change.

### In detail

- After the update the overlay opens in Compact. To get your lines back, choose *Customize › View › Lines*.
- Each view keeps its own readings. You can add any reading to any view: GPU, CPU and RAM readings sit beside each other on one row per part, without bars.
- All of it is read from outside the game: Windows' own Direct3D events, the graphics kernel, the process list and the names of the files in the game's folder. Nothing is added to the game.
- Some games say less. Vulkan and OpenGL games show no resolution, kinds of memory or pipelines. A game that hides itself behind anti-cheat may not show Windows' budget. A reading Coreloom can't get shows a dash or is left out, never a guess.
- The rendered resolution is worked out from the game's depth buffers, because no game reports it. A game that renders in an unusual way can show none.
- *Copied per frame* is what your graphics card received over PCI Express for each frame the game rendered. It needs an NVIDIA card.
- With *Draw inside games* on, the frame-time graph sat 6 pixels too far up and left. It's in place now.
- The hotkey also works with macro keys that press and let go at once, together with Shift or Ctrl.
- The preview in the overlay's settings shows a sample game, so you can see a view without starting one.
- On a Mac and on your phone, the overlay is as it was.

## [2.0.0] - 2026-12-21

Overclocking & Undervolting is back on Windows, rebuilt around a score target, a long stability test and a stabilizer that only reacts to the graphics card.

### Highlights

- **A score target (Windows, NVIDIA).** Type the GPU benchmark score you want, like *400,000*, and choose *Find settings*. Coreloom warms your card up, then raises the core and memory clocks in turns, checking each step with its stress test and measuring it with the Benchmarking page's own benchmark. It stops at the smallest overclock that reaches the target. A step that doesn't make the card faster isn't kept. If the target is out of reach, Coreloom says why, and proves the most it found so you still get your card's best stable settings.
- **Proven before you play.** The settings it finds get a long stability test, an hour by default (30 minutes or 2 hours if you like). Every answer is checked and the driver is watched, then the card is measured three times while it's hot. A tuning that passes shows *Proven*, and only a proven tuning comes back after Windows restarts. A preset or your own values can be proven too, with *Run stability test*.
- **A stabilizer that only reacts to the card.** It steps the tuning back one notch only when the card itself fails: a driver reset, a game crashing inside NVIDIA's graphics driver or losing its graphics device, or the PC stopping with a graphics error or in the middle of a game. Other crashes, like a mod or an overlay taking a game down, are logged as *not the overclock*, and nothing changes. One fault is one step, however many events Windows logs for it, and a step never raises anything.
- **Every step can be undone.** The activity log says why each step happened and what it changed, with *Undo* on the latest one. If a step takes your card under your target, it says so, with the score the search measured there.
- **Your earlier overclock is kept as a preset.** If 1.9.6–1.9.8 left a tuning in your settings, 2.0.0 puts the card back to stock once and keeps the values as a preset (*From Performance overclock*, say), because they never passed a stability test.

### In detail

- 2.0.0 is 2.0.0-beta.1, the test version from December 21, now for everyone. If you have the test version, this update only changes its number.
- The search raises the core 30 MHz and the memory 250 MHz at a time, and stops at +300 MHz core and +2,000 MHz memory. A target more than 15 % above your card's current score isn't tried, because overclocking gives a graphics card a few percent.
- A memory step that moves less data than the one before is the memory correcting its own errors, so the search keeps the step before it. A core step that adds no speed (power or heat holding the card back) isn't kept either. If raising the clocks changes nothing at all, Coreloom says the driver may not be applying them.
- The long test keeps the PC from sleeping while it runs, and stops if the card stays at 95 °C. You can stop a search or a test at any time, and Coreloom puts back what you had. A test that stops for heat puts back what you had too: nothing unproven stays on the card.
- Closing Coreloom in the middle of a search, a check or the automatic undervolt puts back what was on the card before it, before Coreloom exits. If Coreloom or the PC stops in the middle of one, the next start finds out and puts back what you had (a proven tuning, or stock after a restart).
- What a test puts on the card is saved to disk before the card gets it, and the settings file is written so that a PC that stops at that moment still finds a whole one.
- If the PC stops during a search, the next search on that card tries nothing at or above the point it stopped at.
- *Try one step more* is offered only when it can help: not when the step above already failed the long test, and not when the search had nothing left to raise. If the step doesn't hold, your proven settings come back.
- A fault during a test, like a preset's 20-second check, fails that test and isn't held against the tuning you had before it. A reset of another graphics driver, like a processor's built-in graphics, isn't the NVIDIA card's. Only games count as playing: a video or a browser in full screen doesn't.
- The card shows whether its tuning is proven, how long you've played with it and whether the stabilizer ever stepped it back.
- *Automatic undervolt*, the presets, *Curves & fans* and the fan curve are back as they were in 1.9.8. The automatic overclock that went as high as the card would take is replaced by the score target.
- Nothing changes on a Mac.

## [2.0.0-beta.1] - 2026-12-21

A test version of 2.0.0: Overclocking & Undervolting is back on Windows, rebuilt around a score target, a long stability test and a stabilizer that only reacts to the graphics card.

### Highlights

- **A score target (Windows, NVIDIA).** Type the GPU benchmark score you want, like *400,000*, and choose *Find settings*. Coreloom warms your card up, then raises the core and memory clocks in turns, checking each step with its stress test and measuring it with the Benchmarking page's own benchmark. It stops at the smallest overclock that reaches the target. A step that doesn't make the card faster isn't kept. If the target is out of reach, Coreloom says why, and proves the most it found so you still get your card's best stable settings.
- **Proven before you play.** The settings it finds get a long stability test, an hour by default (30 minutes or 2 hours if you like). Every answer is checked and the driver is watched, then the card is measured three times while it's hot. A tuning that passes shows *Proven*, and only a proven tuning comes back after Windows restarts. A preset or your own values can be proven too, with *Run stability test*.
- **A stabilizer that only reacts to the card.** It steps the tuning back one notch only when the card itself fails: a driver reset, a game crashing inside NVIDIA's graphics driver or losing its graphics device, or the PC stopping with a graphics error or in the middle of a game. Other crashes, like a mod or an overlay taking a game down, are logged as *not the overclock*, and nothing changes. One fault is one step, however many events Windows logs for it, and a step never raises anything.
- **Every step can be undone.** The activity log says why each step happened and what it changed, with *Undo* on the latest one. If a step takes your card under your target, it says so, with the score the search measured there.
- **Your earlier overclock is kept as a preset.** If 1.9.6–1.9.8 left a tuning in your settings, 2.0.0 puts the card back to stock once and keeps the values as a preset (*From Performance overclock*, say), because they never passed a stability test.

### In detail

- This is a pre-release. To get it, turn on *Include pre-release versions* in *Settings › Updates*, then choose *Check for updates*. Everyone else stays on 1.9.9 until 2.0.0 comes out.
- The search raises the core 30 MHz and the memory 250 MHz at a time, and stops at +300 MHz core and +2,000 MHz memory. A target more than 15 % above your card's current score isn't tried, because overclocking gives a graphics card a few percent.
- A memory step that moves less data than the one before is the memory correcting its own errors, so the search keeps the step before it. A core step that adds no speed (power or heat holding the card back) isn't kept either. If raising the clocks changes nothing at all, Coreloom says the driver may not be applying them.
- The long test keeps the PC from sleeping while it runs, and stops if the card stays at 95 °C. You can stop a search or a test at any time, and Coreloom puts back what you had. A test that stops for heat puts back what you had too: nothing unproven stays on the card.
- Closing Coreloom in the middle of a search, a check or the automatic undervolt puts back what was on the card before it, before Coreloom exits. If Coreloom or the PC stops in the middle of one, the next start finds out and puts back what you had (a proven tuning, or stock after a restart).
- What a test puts on the card is saved to disk before the card gets it, and the settings file is written so that a PC that stops at that moment still finds a whole one.
- If the PC stops during a search, the next search on that card tries nothing at or above the point it stopped at.
- *Try one step more* is offered only when it can help: not when the step above already failed the long test, and not when the search had nothing left to raise. If the step doesn't hold, your proven settings come back.
- A fault during a test, like a preset's 20-second check, fails that test and isn't held against the tuning you had before it. A reset of another graphics driver, like a processor's built-in graphics, isn't the NVIDIA card's. Only games count as playing: a video or a browser in full screen doesn't.
- The card shows whether its tuning is proven, how long you've played with it and whether the stabilizer ever stepped it back.
- *Automatic undervolt*, the presets, *Curves & fans* and the fan curve are back as they were in 1.9.8. The automatic overclock that went as high as the card would take is replaced by the score target.
- Nothing changes on a Mac.

## [1.9.9] - 2026-12-19

Overclocking & Undervolting is gone, *Settings › Updates* can install an earlier version, and the processor's health card speaks of your cooler.

### Highlights

- **Overclocking & Undervolting is gone (Windows).** The section, its presets, scans, curves, fan curve and Stabilizer are removed from the Gaming page. If a tuning from 1.9.6–1.9.8 is still on your graphics card (the driver keeps it until Windows restarts), Coreloom puts the card back to stock once when 1.9.9 starts: offsets to zero, no clock cap, the card's default power limit, and its fans under its own control again.
- **Go back to an earlier version.** *Settings › Updates › Other versions* lists every version from 1.6.0 this copy can install. Pick one and Coreloom asks first, then downloads it, checks it against its release's SHA-256 checksums like any update, installs it and opens again. Going back skips the newest version, so automatic updates don't put it straight back; *Check for updates* still offers it.
- **Your settings come back too.** An older version only keeps the settings it knows. Before going back, Coreloom keeps a copy, and when you return to 1.9.9 or newer, it puts back everything the older version left out, along with any changes you made in the meantime.
- **The processor's cooler, not a "CPU fan" (Windows).** The Processor page's health card has a *Cooler* choice: *Automatic*, *Air cooler* or *Liquid cooler*. A liquid cooler on one cable, like Arctic's Liquid Freezer III, sends a single speed to the CPU fan header, which Coreloom can't tell from a fan's, so choose *Liquid cooler* and the card says *Liquid cooler running* instead of *CPU fan spinning*.
- **A pump that stops needs attention.** With a pump on its own header (AIO_PUMP, W_PUMP), Coreloom finds the liquid cooler by itself and shows the pump, the radiator fans and a coolant temperature when the board has one. A pump has no zero-RPM mode, so a stopped pump is flagged even when the processor is cool.

### In detail

- When Coreloom doesn't know your cooler, the card now says *CPU cooler* and names the header the speed comes from (*CPU Fan #1*). The overlay's *Fan speed* in the Processor group is now *Cooler speed*.
- On an ASRock X870E Nova WiFi, Coreloom reads the headers as *CPU Fan #1*, *CPU Fan #2*, *AIO Pump*, *Water Pump* and *Chassis Fan #1–#3*. A header with nothing on it reads 0 RPM, so a pump header only counts once it has turned.
- Coreloom checked every version from 1.6.0 with its own settings code: each one reads the settings a current Coreloom saves. Versions before 1.6.0 aren't offered (1.3.0–1.4.6 can't read some newer settings and would start with defaults).
- The log (*Settings › Logs*, Tuning) says what was put back to stock, if anything. An overclock set by another tool is left alone when Coreloom's own tuning was stock.
- Have 1.9.8 or older? Choose *Check for Updates* (*Settings › Updates* on Windows, the Coreloom menu on a Mac), then *Install update*.

## [1.9.8] - 2026-12-12

FPS counts each frame once, Real FPS is gone, and the Gaming page is rearranged: the overlay sits in the Game Boost banner, and the tuning section is two rows of two.

### Highlights

- **FPS counts each frame once (Windows).** Some games and add-ons make an extra "test" present before every frame (it only asks Windows whether the window can be shown), and a layer such as ReShade can present inside the game's own present. Coreloom counted both, so FPS could read twice the real number, like *208* where the game showed *104*. It now leaves out test presents and presents made inside another one, the way Intel's PresentMon counts.
- ***Real FPS* is gone.** The overlay shows one frame rate, *FPS*. If you had *Real FPS* on, it's simply left out. *Input latency* stays.
- **The overlay in the banner.** The *In-game overlay* row (its hotkey, what it's doing, *Customize* and its switch) is now in the Game Boost banner, under the four tiles, on Windows and on a Mac.
- **Overclocking & Undervolting in two rows (Windows).** Your card and what's applied now sits beside *Automatic*. Below that, the presets are compact rows, with what each one does in its tooltip, beside the *Stabilizer*. The Stabilizer shows only its latest activity; *Check activity log* opens the full list.
- **The card's voltage reads right.** The status line showed *0.001 V*, because Coreloom passed the voltage on in volts where it expected millivolts. It now shows e.g. *0.940 V*.

### In detail

- Every 15 seconds while the overlay counts frames, the log (*Settings › Logs*, Overlay) says the game's FPS and how many present calls were counted, left out as test presents, or left out as presents inside another one. If a reading ever looks wrong, that line shows why.
- If your game crashed several times after you applied a preset, the Stabilizer has stepped it back, and *Check activity log* lists each step. *Reset to stock* undoes any tuning at once.
- Have 1.9.7 or older? Choose *Check for Updates* (*Settings › Updates* on Windows, the Coreloom menu on a Mac), then *Install update*.

## [1.9.7] - 2026-12-12

A fix for games crashing with 1.9.6: the in-game overlay is back in its own window, and drawing it inside games is now an experimental switch that's off.

### Highlights

- **Games no longer crash with the overlay (Windows).** In 1.9.6, Coreloom drew the overlay inside DirectX 11 and 12 games by loading a small part of itself into them, and that made some games crash or not open at all. 1.9.7 turns this off for everyone, so the overlay is its own window on top of your games again and nothing is loaded into any game. Your other overlay settings stay as they were.
- ***Draw inside games* is experimental and off.** You can still turn it on under *Gaming › In-game overlay › Customize*. It now waits until a game has run for a minute before going in, so a game's launcher, splash screen and start-up are never touched. If any game closes unexpectedly with the overlay inside it, Coreloom turns the switch off again by itself.

### In detail

- The overlay's own window is the 1.9.5 overlay with 1.9.6's fixes: *Real FPS* counts the frames the game renders, and the frame-time graph is as wide as the overlay.
- With the window, the overlay can cost frames again in some games, because Windows has to combine the window with the game before showing each frame. Turning off the frame-time graph lowers the cost.
- Mac: the *Background application governor* could read its list of apps while the list was being rebuilt, which could make the Gaming page fail. It now reads a finished copy. Two of the Mac's Game Boost tests could fail on a slow machine; they now wait for the change itself.
- Have 1.9.6 or older? Choose *Check for Updates* (*Settings › Updates* on Windows, the Coreloom menu on a Mac), then *Install update*.

## [1.9.6] - 2026-12-12

An in-game overlay drawn inside the game so it costs no frames, a Real FPS that counts the frames the game renders, a frame-time graph as wide as the overlay, the overlay's settings on the Gaming page, *Maximum graphics card performance* back, and a new Overclocking & Undervolting section.

### Highlights

- **An overlay that costs no frames (Windows).** The overlay is now drawn inside DirectX 11 and 12 games, the way Steam's and MSI Afterburner's overlays are, instead of as a window on top. A window over a game makes Windows combine the two before every frame reaches the screen, and that was the 7–9 FPS you saw. Drawn inside, nothing sits over the game, and it also shows in exclusive fullscreen.
- **Real FPS counts the frames the game renders (Windows).** With frame generation on, *FPS* is what you see and *Real FPS* is what the game renders: 120 FPS with 2× frame generation reads *60 real · 2× FG*. Coreloom now counts the game's own frames from its NVIDIA Reflex markers itself, and FPS counts only the game's main swap chain. In 1.9.5, a game whose generated frames PresentMon missed showed the same number in both.
- **The overlay's settings on the Gaming page.** The *In-game overlay* card and all its settings moved from the Graphics page to the Gaming page. The card also says how the overlay is drawn in the game in front.
- **A frame-time graph as wide as the overlay.** The graph under the FPS line now stretches to the overlay's widest line, so it no longer stops short when FPS, Real FPS and input latency make that line long. Its size setting (S, M, L) sets its height and its shortest width.
- ***Maximum graphics card performance* is back (Windows).** The NVIDIA driver's *Prefer maximum performance* power mode is back in Game Boost, in place of *Reflex low latency*.
- **Overclocking & Undervolting (Windows, NVIDIA).** A new section on the Gaming page has five things. *Presets* for your card: stock, two undervolts and two overclocks, plus your own from results you find online. *Automatic undervolt* and *Automatic overclock* test your card step by step and keep what holds. *Curves & fans* has the voltage/frequency curve with a point you drag, the values behind it, and a fan curve. The *Stabilizer* steps your tuning back after a crash. Coreloom never sets a voltage and never goes past your card's own power limit.

### In detail

- Coreloom's overlay DLL (MinHook, BSD licence) is loaded only into 64-bit DirectX 11 and 12 games that are in your library or a game store's folder. It is never loaded into games with anti-cheat (Easy Anti-Cheat, BattlEye, Riot Vanguard, FACEIT and others), 32-bit games, or anything else. Those keep the overlay's own window. The card on the Gaming page says which way each game gets.
- If a game crashes while the overlay is drawn inside it, that game gets the overlay's own window from then on. The list is under *Customize › Always its own window in*. *Draw inside games* turns the whole thing off.
- Checked on GitHub's Windows machines with a small Direct3D 11 and a Direct3D 12 test game: the overlay was drawn into every frame of both, with nothing on top. There's no graphics card there, so the frame cost on a real one is something to see on your own PC.
- *Real FPS* takes the game's Reflex markers first, then what FSR, XeSS and AFMF frame generation report through PresentMon, then plain FPS. Every 15 seconds the log says what each source saw, so a wrong reading can be traced.
- If 1.9.5's *Reflex low latency* (the driver's Ultra low latency mode) was on, Coreloom puts the driver's defaults back once.
- *Presets* are starting points from results people commonly report for each GeForce RTX 50, 40, 30 and 20 card and GTX 16 card. An undervolt holds your card's usual gaming clock at about 0.90–0.95 V (0.85–0.90 V on RTX 30 cards). Each preset gets a 20-second check on your card when you apply it, and if the check fails your previous tuning comes back.
- *Automatic undervolt* learns the clock your card holds at stock, caps it there and raises the curve under it 30 MHz at a time. *Automatic overclock* raises the core clock 30 MHz at a time, then the memory 250 MHz at a time. It also stops when the memory starts doing less work, which means it is correcting its own errors. Each step runs Coreloom's GPU stress test for 25 seconds, with every answer checked and the driver watched for resets. The result is the last step that held, less one safety step, confirmed with a 60-second test. If the PC crashes during a test, the next start ends the scan there.
- The *Stabilizer* steps back after a driver reset (Windows' *Display* event 4101 or an nvlddmkm error), after an unexpected restart, or after the second game crash with the same tuning. It steps the core clock first and the memory every other time, and goes back to stock when there's nothing left to give back. The history on the card says what it did and why.
- *Curves & fans*: drag the point on the curve to the voltage and clock your card should hold. The curve is raised to pass through it and stays flat after it, the way undervolting guides do it in MSI Afterburner. Memory offsets use Afterburner's numbers, so values from guides work as they are. The fan curve never runs under 70 % from 80 °C, runs at full speed from 87 °C, and goes back to the card's own control when Coreloom closes.
- Everything goes through NVIDIA's NVML, the documented interface nvidia-smi uses. The curve is read through NVAPI with the layout Green Curve (MIT) worked out. Core offsets stop at +500 MHz and memory at +3,000 MHz, inside your card's own ranges. Tuning needs an NVIDIA card whose driver allows it; most laptops don't, and AMD and Intel cards aren't supported yet. The Mac has no section: macOS doesn't let apps tune Apple's chips.
- Not tested on a real graphics card before release: GitHub's machines have none. The rules behind the presets, scans, curves and stabilizer have tests of their own.
- Website: *New in 1.9.6* with the Overclocking & Undervolting section, and new pictures of the app; the README has them too, with *Curves & fans*.
- Have 1.9.5 or older? Choose *Check for Updates* (*Settings › Updates* on Windows, the Coreloom menu on a Mac), then *Install update*.

## [1.9.5] - 2026-12-11

A lighter, safer in-game overlay on Windows, a real FPS counter for frame generation, an input latency reading, and Reflex in place of the maximum-performance power mode.

### Highlights

- **An overlay that costs games less (Windows).** Coreloom's frame counter now asks Windows' graphics runtime for exactly the one event it counts per frame. Until now it asked for everything that runtime can report, and the extra reports were written inside the game, on the game's own threads, every frame. The frame-time graph redraws at most 60 times a second instead of up to 144.
- **No more fighting games for the top of the screen (Windows).** Some games keep putting their own window on top. The overlay used to take the top back every half second, and that tug-of-war could make a game flicker, drop out of fullscreen or crash. Now it takes the top back at most twice, then stays under that game until you switch windows. Over a game in exclusive fullscreen the overlay steps aside and comes back when you leave the game. *Show over exclusive-fullscreen games* in the overlay's settings brings it back there if you want it.
- **Real FPS with frame generation (Windows).** A new overlay reading, *Real FPS (frame generation)*, shows the frames the game renders itself next to the frames you see, for example *72 real · 2× FG* beside 144 FPS. It works with DLSS Frame Generation (through the game's NVIDIA Reflex markers), and with FSR and XeSS frame generation and AMD Fluid Motion Frames (through what they report).
- **Input latency (Windows).** A new *Input latency* reading shows NVIDIA's PC Latency in games with Reflex. In other games it measures the time from your key presses and mouse input to the frame that shows them.
- **Reflex instead of maximum performance (Windows).** *Maximum graphics card performance* is gone from Game Boost. In its place is *Reflex low latency*, which turns on the NVIDIA driver's Ultra low latency mode for games without Reflex of their own. Its *Details* list the games in your library that ship NVIDIA Reflex, so you know where to turn it on.

### In detail

- The two new readings come from Intel's PresentMon (open source, MIT licence, signed by Intel), which ships inside Coreloom. It runs only while one of these readings is on screen, only for the game in front, and with its GPU tracking off. It closes with Coreloom.
- *Real FPS* counts the frames a game renders itself. Coreloom tells them apart from generated frames by the game's Reflex markers or by what the frame generation reports. A game whose frame generation reports neither shows the same number as FPS.
- *Input latency* appears once you play: in games without Reflex it needs keyboard or mouse input to measure. It turns amber at 60 ms and red at 100 ms.
- On a PC that doesn't report when frames reach the screen (virtual machines without a graphics card), PresentMon counts the frames as the game hands them over instead, and PC Latency isn't available.
- Checked on GitHub's Windows machines with a small Direct3D test game: the new frame counter receives a quarter of the events the old one did (only the game's frames), the overlay took the top back twice and then stayed under a game that keeps its window on top, and *Real FPS* read *25 real · 2×* for a game rendering every other frame of 49.
- The hotkey no longer uses a keyboard hook that every key press had to pass through. Windows now sends Coreloom a copy of each key press after the game has it, so nothing is added to the keyboard's path.
- While Coreloom's window is closed, an error no longer opens a dialog on top of whatever you're doing (often a game). The note waits until you open Coreloom.
- *Reflex low latency* sets the same three driver settings as *Low Latency Mode: Ultra* in the NVIDIA Control Panel. Turning it off puts the driver's defaults back. Reflex itself is part of each game, and only the game can turn it on. The driver's mode works in DirectX 11 and older games.
- If *Prefer maximum performance* was on in the NVIDIA driver, Coreloom puts the driver's default power mode back once, so nothing it used to switch is left on without a switch. The NVIDIA Control Panel still offers that mode.
- Website: *New in 1.9.5* and new pictures of the app; the README has them too.
- Have 1.9.4 or older? Choose *Check for Updates* (*Settings › Updates* on Windows, the Coreloom menu on a Mac), then *Install update*.

## [1.9.4] - 2026-11-05

Eight new Game Boost helpers on the Mac, a card glow that fades out instead of stopping at an edge, icons centred in their tiles, and a PC picture with room around it on Windows.

### Highlights

- **Eight new boosts on the Mac.** Game Boost has eight of Coreloom's own switches in place of the Metal Performance HUD: *High Power Mode automation*, the *Unified memory pressure guard*, the *Thermal headroom optimizer*, the *Performance core workload monitor*, the *MetalFX graphics optimizer*, the *ProMotion & display pipeline optimizer*, *Native Apple silicon detection* and the *Background application governor*. Each card says what it found, and *Details* shows the rest.
- **High Power Mode that follows your games (Mac).** On a Mac with High Power Mode, it turns on while a game or a long graphics workload runs on the charger, and your own setting comes back when you stop. macOS asks for your password once, to let Coreloom switch the charger's power mode and nothing else.
- **Background apps, quit for a game (Mac).** The governor lists the apps using the processor, graphics or memory while you play. Tick the ones to quit now, or keep them for a game: they quit each time it starts and reopen in the background when it ends.
- **A glow that fades out, icons in the middle (Mac).** The light around a card under the pointer fades softly all the way out instead of stopping at a hard edge, and every icon sits centred in its tile at the same scale. The Mac picture on the Overview has no glow behind it any more.
- **A smaller PC picture (Windows).** The PC on the Overview is a little smaller, with room around it in its card.

### In detail

- *Unified memory pressure guard*: memory pressure, compressed memory, swap and how fast it grows, and which apps to quit before a game starts to stutter. It recommends; it never quits anything itself.
- *Thermal headroom optimizer*: macOS's thermal state, the temperatures, clocks and fans over a session, how much headroom is left and what helps when heat starts to slow the chip.
- *Performance core workload monitor* (Apple silicon): how much of each app's processor time runs on the performance cores and at which priority (QoS), and which apps compete with your game for them.
- *MetalFX graphics optimizer*: which of your games use MetalFX upscaling, frame interpolation or denoising (read from their program files, which aren't changed), and what to turn on in each. Games have to build MetalFX in themselves.
- *ProMotion & display pipeline optimizer*: each display's refresh rate, ProMotion, HDR, resolution and colour depth, with a suggestion when one runs below its best refresh rate or draws more pixels than its panel has.
- *Native Apple silicon detection* (Apple silicon): games built only for Intel, which run through Rosetta 2, and the Intel apps running now.
- The Metal Performance HUD switch is gone. If you had turned it on, Coreloom turns the HUD off once; you can still turn it on yourself in Terminal with `defaults write -g MetalForceHudEnabled -bool YES`.
- Turning *High Power Mode automation* off puts your power mode back and removes Coreloom's permission (macOS asks for your password again).
- The new boosts are off until you turn them on (*Boost now* turns on all of them).
- Website: *New in 1.9.4* and new pictures of the app; the README has them too.
- Have 1.9.3 or older? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

## [1.9.3] - 2026-11-04

A new picture of the PC on Windows, one slider for the grain over the gradients, and a header in step: the selected range has its shape back and the Live badge is as tall as the picker.

### Highlights

- **A new PC on the Overview (Windows).** The picture beside your specs is a new render of a glass-sided PC, cut out of its background so it sits on your card's glass. Everything it did before still works: it's lit in the colour you choose under *Customize* (Rainbow too), its six fans turn with your real fan speeds, the pump screen shows your CPU temperature and the card shows your graphics card's name.
- **Gradient noise.** *Settings › Appearance › Gradient noise* sets how strong the fine grain is over the lit banners (Game Boost, Smart Optimize, Drivers, Applications), the speed tests, the Memory card, *What's new* and, on a Mac, the whole window: from none, through the standard, to twice as strong. *Reset noise* puts it back in the middle.
- **The selected range shows again.** In the header's range picker (60s, 5m, 15m, 1h), the selected one sits on a raised, lighter shape with a hairline rim that shows over any background, and so does the selected choice in every other picker.
- **A Live badge in line.** The Live badge is now exactly as tall as the range picker beside it, with the same corners.

### In detail

- With the noise at none, very dark gradients can show faint steps on some screens; the standard grain is what keeps them smooth.
- Settings saved by 1.9.2 and older open with the standard grain.
- Website: *New in 1.9.3* and new pictures of the app; the README has them too.
- Have 1.9.2 or older? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

## [1.9.2] - 2026-11-04

Choose what the sidebar is made of. The memory and drive rings join the gradient dials, buttons take the 1.9.0 colours, and the switches, the green and the Windows splash are as they were before 1.9.0.

### Highlights

- **Your sidebar, your way.** *Settings › Appearance › Sidebar* has four surfaces: *Solid color*, *Liquid glass* (clear glass with a bright rim and a highlight that catches the light, the background lightly blurred behind it), *Frosted glass* (the sidebar you know, still the standard) and *Translucent blend* (a see-through tint with no blur, so your background's colours or picture show through sharp). Two sliders beside them: *Drop shadow*, from none to about twice the standard, and *Blur strength*, from nearly clear to twice the cards' blur. *Reset shadow and blur* puts both back in the middle. On Windows and the Mac.
- **Gradient dials for memory and drives.** The Memory card's ring, the Overview's memory ring and every drive's ring on the Overview and the Storage page are the tick dials with their gradient now, like every other reading: green while there's room, then blue, orange and red as they fill. The memory ring on your phone too.
- **The 1.9.0 button colours.** Buttons keep the 1.8.6 corners and take the colours of 1.9.0: secondary actions are a light glass a shade above the card with a hairline rim, lighter under the pointer, and give a little when pressed; the quietest (*Skip this version*) are only the rim; main actions, the banners' *Boost now* and *Smart Scan*, *Install update* and the sidebar's *New update available* are filled with your accent, white text.
- **Accent switches.** A switch that's on is your accent colour again, not green.
- **The earlier green.** Every green (readings that are fine, checks that pass, the live dot, the phone app) is the teal-green from before 1.9.0.
- **A clearer version number.** In *What's new*, the version is a light, clear blue that reads on the dark card instead of sinking into it.
- **The earlier splash on Windows.** Coreloom starts with the flowing ribbons of blue light again, the icon on its halo and the loading bar with moving stripes.

### In detail

- Settings saved by 1.9.1 and older open with *Frosted glass* at the standard shadow and blur, which is the sidebar you had.
- The sidebar's own blur is drawn only when it differs from the cards' (liquid glass, or a blur other than the middle), so the standard sidebar costs nothing extra.
- Website: *New in 1.9.2* and new pictures of the app; the README and the release pages have them too.
- Have 1.9.1 or older? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

## [1.9.1] - 2026-11-04

The type, corners, sidebar highlight and gauges of 1.8.6 are back, by request; the rest of 1.9.0 stays. The core scheduling details are coloured by what they mean.

### Highlights

- **The previous type.** Inter for the interface and JetBrains Mono for readings, with the sizes and weights of 1.8.6; Outfit is gone from both apps and the phone app.
- **The previous corners.** Buttons, badges, status tags, the range picker, the search box, inputs and the toast have their 1.8.6 rounded corners again instead of fully round pills (the short ones read as eyes). Cards keep their 18 pt corners.
- **The sidebar's highlight** is the 1.8.6 one: a soft rounded bar with a thin accent line at its left, white text.
- **The gradient dials are back** on the metric cards, the Overview, the speed tests and the benchmarks: the ring of fine ticks brightening toward the head, with its glow and, on the cards, the orb inside.
- **Core scheduling details in colour.** In Intelligent CPU core scheduling's Details, nothing is grey any more: a check is green when it's fine, blue for something to know, yellow for something to fix, red for what breaks the scheduling. The power plan is green when it works for Coreloom, Balanced included; a plan that stops core parking (High or Ultimate Performance) is fine too, since CPU cache optimization keeps the game on the cache cores itself.

### Kept from 1.9.0

- Cards of dark glass with a hairline rim that still glow in their colour; the deeper blue accent (the old blue stays on offer as *Sky*); green switches; the count beside Drivers in the sidebar; dotted chart grids.
- The motion: the page you leave blurs away and the next rises in card by card, the title types itself in, charts draw their line in, messages rise from the bottom. *Reduce motion* turns it off.
- The Windows splash's scene (soft drifting lights, the pane of dark glass), now with the wordmark in Inter.
- Have 1.9.0 or 1.8.6? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

## [1.9.0] - 2026-11-04

A new look, from the type up. Coreloom is redrawn in one design language on Windows, the Mac and your phone: Outfit for every word and number, cards of dark glass with a hairline rim, pill buttons and switches, thin ring gauges, and pages that settle into place as you open them. Everything is where it was; it just looks and moves differently. Windows gets a new splash in the same look.

### Highlights

- **Outfit.** One geometric typeface everywhere, replacing Inter and the monospaced numbers: readings are big and light, titles medium, captions quiet. Numbers keep their width as they count, so nothing beside them jumps.
- **Cards, buttons and switches.** Cards are dark, nearly opaque glass with a hairline rim; what's behind them shows only as soft colour, and each still glows in its own colour, more so under the pointer. Every button is a pill: the main action in a deeper blue, the rest dark; pickers, badges, status tags and the search box are pills too; switches are round and turn green when on; check boxes are round. The current page in the sidebar is a solid blue pill, and Drivers shows how many updates are waiting beside its name.
- **Thin rings.** The gauges are thin smooth arcs with round ends and a soft light at the head, on the cards, the Overview and the speed tests, instead of rings of ticks. The dials on the Gaming and Smart Optimize banners stay.
- **Motion with a purpose.** Opening a page, the one you leave blurs away and the next one clears from a blur as its cards rise into place one after another; a chart draws its line in from the left; the page's title types itself in; a message rises from the bottom as a light pill. *Reduce motion* turns all of it off.
- **A new splash on Windows.** A near-black canvas with soft, slowly drifting lights, a pane of dark glass with the icon on its halo, the wordmark in Outfit and a thin loading line.
- **The phone app, too.** Coreloom on your phone has the same type, light numbers, thin rings and pill buttons.
- **Website.** New pictures of everything, and the phone on it no longer shows a thin orange edge around its screen.

### In detail

- The default accent is a deeper blue. If you never changed yours, it moves to the new blue once; an accent you chose stays. The old blue is still on offer as *Sky*.
- The frost behind the glass is deeper, and the cards and sidebar sit on it as a neutral, dark fill; the Coreloom gradient and every other background work as before.
- The sidebar, the page headers and every card are where they were in 1.8.6.
- Have 1.8.6? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Anything that reads wrong in the new look (a label that's too faint, a number that jumps, a pill that doesn't fit its text), send a screenshot with the page and your scaling.

## [1.8.6] - 2026-10-31

Two new pages on Windows: Drivers, which finds updates and installs the ones you pick, and Applications, with every app's size, its startup switch and Uninstall. Smooth gradients on the Mac, X buttons that aren't cut off, and a website with room to breathe.

### Highlights

- **Windows: Drivers.** A new page in the sidebar lists every device's driver, grouped and labeled (Graphics, Audio, Network, Bluetooth, Storage, USB, Chipset and system…), with its maker, version and date. Alike devices are counted on one line, and Windows' own drivers are hidden until you show them. *Check for updates* asks Windows Update for your devices' drivers, NVIDIA for a newer graphics driver, and checks the DirectX files older games need. Tick the ones you want, or *Select all*, then *Update*. A new NVIDIA driver installs right in Coreloom, or opens the NVIDIA app if you'd rather install it there.
- **Windows: Applications.** Another new page lists every installed app, desktop and Microsoft Store, with its size, publisher and install date. Filter by *Desktop*, *Microsoft Store* or *Startup*, sort by size, name, date or publisher, and search. Apps that start with Windows have their switch right on their line. *Uninstall* asks first, then runs the app's own uninstaller (Store apps are removed for your account).
- **Windows: no more cut-off X buttons.** The close buttons on the Gaming and Benchmarking details, and the rename button on Devices, reached past their scroll areas, so their hover square was cut off. They sit inside now, and every page picture checks that no icon button is cut.
- **Mac: smooth gradients.** The frosted glass is drawn at four times the detail it could be before, and blurred without steps, so it no longer shows blocks. A faint grain over the window keeps lights, glows and chart fills smooth on any screen, and the dials' glow is soft instead of ringed.
- **Website: room to breathe.** No word is cut off any more (the big gradient headings lost the bottoms of their letters), the hero text keeps its margins on a phone, and the sections have more space between them.

### In detail

- Drivers: Windows Update's offers are matched to your devices by hardware id. An NVIDIA card's driver comes from NVIDIA's own driver lookup (the Game Ready driver, WHQL), downloaded and installed silently, with Windows asking for a restart when one is needed. The graphics driver installs last, since the screen goes dark for a moment while it does. The first visit checks once; *Check for updates* checks again.
- Applications: sizes come from each app's installer, or its folder is measured (for a few seconds at most) when the installer doesn't say. A startup entry belongs to the app whose folder holds the program it starts. After an uninstaller closes, Coreloom checks that the app is really gone.
- Both pages are Windows-only, and nothing is installed or uninstalled until you choose it. Every check, install and uninstall is written to the log.
- Have 1.8.5? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Something not right on the new pages? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot.

## [1.8.5] - 2026-10-30

CPU cache optimization joins the Gaming boosts on Windows, every boost has its switch and nothing on them is yellow, the speed tests get the Gaming banner's light, and main actions such as Connect are filled with your accent again.

### Highlights

- **Windows: CPU cache optimization.** A new boost in DirectStorage's place. Coreloom reads the processor's cache layout, and when it has more than one L3 cache (a Ryzen with two CCDs, say), it keeps background apps such as browsers, chat, music, cloud sync and launchers' web helpers off the cores whose L3 cache your game uses, so the game keeps more of its cache. It can help CPU-bound games, most on processors with large L3 caches. It never moves the game, Windows' own processes, or an app whose cores you chose yourself, and the apps get every core back 30 seconds after the game closes, when you turn it off, or when Coreloom closes. *Details* shows each cache, which one the game has, and the apps moved.
- **Every boost is a switch.** The DirectStorage check is gone; all twelve boosts have a switch, so *Boost now* can turn on everything the ring counts.
- **No yellow on the boosts.** Notes, a restart still to come and why a boost isn't available are now said in the card's own colors, without yellow labels or text.
- **The NVIDIA shader cache's size, beside its switch.** The size moved from the bottom of the card to the top, next to the switch, so the card ends with its text like the others in its row. What the driver has now shows when you point at it.
- **The Gaming banner's light on the speed tests.** The internet and drive speed tests have the Gaming banner's light from their top edge, its bright line and grain. The Memory page has no speed test, so its top card, with the memory ring, gets the light instead.
- **Main actions in your accent again.** *Connect*, *Pair a new device*, *Play*, *Clean selected*, *Free up memory*, *Run benchmark*, *Save* and the other main buttons in cards are filled with your accent again, so they don't look like the glass *Disconnect* or *Refresh* beside them. The banners' buttons (*Boost now*, *Smart Scan*, *Install update*, and the speed tests' *Start test*) stay glass.

### In detail

- CPU cache optimization leaves a Ryzen X3D to AMD while AMD's 3D V-Cache driver parks the other CCD (with the Balanced plan), since moving apps there would wake those cores. With Ultimate Performance or High Performance, or without AMD's driver, the game gets the 3D V-Cache to itself. On processors with equal CCDs it watches for a few seconds to see which CCD the game runs on. When core scheduling keeps a game on a CCD with its profile, cache optimization uses that one.
- Every app it moves, and every one it gives back, is written to the log. It isn't offered where every core shares one L3 cache, or on processors with more than 64 logical processors.
- Have 1.8.4? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Something not right with cache optimization or the buttons? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot.

## [1.8.4] - 2026-10-30

Twelve Gaming boosts on Windows with DirectStorage and graphics memory among them, a VRR tile in place of the frame limit, calmer speed tests, and one dark glass button everywhere.

### Highlights

- **Windows: twelve boosts, no frame limiter.** The Gaming page's frame limiter section is gone, adaptive pacing with it. The shader cache section is now a boost, *Keep shader caches*: it stops Windows' automatic maintenance from deleting the DirectX shader cache, so games don't compile their shaders again after a cleanup. It shows how much is cached, and when a new graphics driver means starting over. The NVIDIA shader cache's size is chosen right under its own boost.
- **Windows: DirectStorage & GPU decompression.** A check of everything DirectStorage needs: a DirectX 12 graphics card with Shader Model 6.0 for GPU decompression, NVMe drives for your games, and Windows 11's BypassIO storage path on them. It finds the games that use it, and Details shows each part and what's in the way. It's a check, not a switch: games use DirectStorage on their own when the PC is ready.
- **Windows: Intelligent VRAM management.** Turn it on and Coreloom watches the graphics memory of the game you're playing. When the game leaves, it says how much was used and whether textures had to move to system memory, and recommends a texture setting for that game. It only reads Windows' counters; nothing in the game changes.
- **VRR in the banner.** The Gaming banner's Frame limit tile now shows whether variable refresh (G-SYNC) is on or off.
- **One button everywhere, and calmer speed tests.** Every button is now the dark glass button with white text from 1.8.3's banners. The drive and internet speed tests are plain glass, without colored glows.

### In detail

- Frame limits set before 1.8.4: adaptive pacing's own limits are removed from the NVIDIA driver the first time Gaming opens, since nothing would change them any more. A limit you set yourself (for all games or one game) stays, and shows in NVIDIA's settings as Max Frame Rate. G-SYNC's recommendation now points there.
- VRAM management judges each game by the most in use on the graphics card while it played. It says *Too full* when the card was at 95 % or more for a tenth of the time, or when 1 GB or more of the game's graphics moved to system memory. It says *Tight* from 88 %. Each game's result is kept, the 40 most recent, and written to the log.
- The DirectStorage check runs after each library scan, at most every ten minutes otherwise, and logs what it found.
- Have 1.8.3? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Something not right with the new boosts or buttons? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot.

## [1.8.3] - 2026-10-29

Banners lit from above, new dials, dark glass buttons you can read, graph fills without edges, no outline around the overlay on Windows, and a Mac readings window that keeps its shape.

### Highlights

- **Banners, reimagined.** The Gaming and Smart Optimize banners are dark glass lit by a soft light from their top edge, which fades out well before the text. A faint grain keeps the light smooth, with no visible steps.
- **New dials.** Each banner's dial now sits in its own tile, centred exactly between the tile's walls. It's a three-quarter arc that brightens from a deeper shade to a lighter one as it fills, with a fine scale inside it, its numbers at both ends, and its light rising from the bottom of the tile. On Smart Optimize a comet runs along it while a scan or clean-up works, and it takes the result's color when that's done.
- **Buttons you can read.** *Boost now*, *Smart Scan*, *Clean up and optimize*, *Run both*, *Install update* and the sidebar's *New update available* are charcoal glass with white text and a soft light of your accent in one corner, instead of the light blue-to-violet gradient that white text got lost in.
- **What's new, in the same light.** The update card in *Settings › Updates* has the banners' light and a glass tile, and shows the version in your accent.
- **Graph fills without edges.** The color under each card's graph now eases away to nothing and fades out at both ends, so it runs into the card's glow instead of stopping at a hard line.
- **Windows: no outline around the in-game overlay.** Changing the theme, accent or background asked Windows for round corners on every Coreloom window, the overlay included, and Windows 11 drew its grey border around it. The overlay is left out now, and tells Windows to draw no border at all.
- **Mac: a readings window that keeps its shape.** Turning readings on and off resized the window each time, and macOS showed the old picture stretched or squeezed while it caught up. The window now only grows, in steps, while it's shown, so it works like the overlay on Windows.

### In detail

- Your accent's gradient is one hue now, from a lighter shade to a deeper one, wherever it still appears (the dots in *What's new*, the version number).
- The dial's numbers: 0 to the number of boosts on Gaming. Smart Optimize's dial is full before the first scan and shows the scan's progress after that.
- Have 1.8.2? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Something still looks off in the new banners? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot.

## [1.8.2] - 2026-10-29

A background of your own behind frosted glass: dark colors, gradients and pictures, yours too, with the sidebar and every card made of the same glass and a softer shadow. And System health is exactly as tall as what it says.

### Highlights

- **Your background, all around.** *Settings › Appearance › Background* fills the whole window, behind the sidebar too, with a dark color (eight to pick from, or any other), a dark gradient (Coreloom's own follows your accent color) or a picture: six of Coreloom's own (Silk, Aurora, Nebula, Dunes, Bloom and Light trails) or one of yours.
- **Frosted glass, the same everywhere.** The sidebar and every card are now one material: frosted glass that shows a blurred copy of the background right behind it. Cards take on the colors of the picture or gradient they sit on, and the look is the same from the sidebar to the last card.
- **Pictures under a frosted layer.** A picture sits under a frosted layer so it never drowns out your readings. *Picture opacity* sets how strongly it shows through, *Frosted glass blur* how much the layer blurs it.
- **System health fits its content.** With its rows to itself, the card is exactly as tall as what it says. Placed beside a taller card, it takes that card's height and spreads its parts out to fill it.
- **A softer shadow.** The glass casts a subtle shadow now, light and close, and only around its edge, so it never darkens the glass itself. Dialogs and a card being dragged lift with a softer shadow too.
- **Storage fills its card.** Under the drives, the Overview's Storage card now graphs reading and writing over time, so it no longer has empty space beside the taller Network card.
- **Translucent (Mac) and Mica (Windows).** Seeing the desktop through the window is now one of the backgrounds, for the whole window rather than the sidebar alone.

### In detail

- Your own picture is copied into Coreloom's settings folder, so it stays when the original moves. On a Mac, HEIC pictures are converted with macOS's own sips. Nothing is sent anywhere.
- The light theme shows a pale version of the background you chose, so it stays light.
- The background is drawn once for the window's size, away from the screen's work, and each card shows its part of it, so scrolling and live charts cost no more than before.
- Insets, text boxes and gauge tracks inside the cards are see-through too, so they sit in the glass instead of on it.
- The website and the README show the new look.
- Have 1.8.1? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Tried your own picture behind the glass? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot if something looks off.

## [1.8.1] - 2026-10-28

Readings in your Mac's menu bar, your own wallpaper on the Overview's MacBook, Bluetooth devices you can rename, and an update that's hard to miss.

### Highlights

- **Mac: readings in the menu bar.** The new *Settings › Menu bar* puts the readings you pick in the menu bar itself, each as its own item: processor and graphics load, memory, their temperatures, the fastest fan, network, storage, battery and power. Each can show its name and a slim bar, and a preview shows them before you look up.
- **Mac: your wallpaper on the MacBook.** The Overview's MacBook is a new, photo-like picture whose screen shows your Mac's own desktop picture, with the screen's light falling on the keyboard. *Customize › Show my desktop picture on the screen* switches back to Coreloom's picture in the lighting color.
- **Mac: one background, a sidebar of glass.** The window's background now runs all around, and the sidebar is a pane of glass on it, back at the top with the close, minimize and zoom buttons inside it. The collapse button sits on their line, and every icon is centered on its title.
- **An update is easy to spot.** When a new version is out, Settings gets a red dot in the sidebar and the button above it says *New update available* in Coreloom's gradient. The *What's new* card in *Settings › Updates* is redesigned: the version up front, then each change at a glance, then *Install update*.
- **Rename your Bluetooth devices.** Click the pencil on a device's card (or right-click the card) and give it a name you'll recognize. Coreloom keeps the name; Windows' and macOS's own Bluetooth settings keep the device's. Leave the name empty to go back to the device's own.
- **Leave a search box with a click.** Clicking anywhere outside a search or text box, the title bar included, or pressing Esc, leaves it, on Windows and on a Mac.

### In detail

- Mac: GPU benchmark compute scores are ten times what they were, so they read like the graphics scores. Results you saved earlier are converted, so comparisons stay fair. Windows scores are unchanged.
- The *Rainbow* lighting swatch shows the whole spectrum, and on a Mac the picture's glow is a rainbow too.
- Mac: the menu bar readings use Coreloom's own readings and refresh with them; macOS colors them for light and dark menu bars, and ⌘-drag puts them in any order. Clicking one opens *Open Coreloom*, *Menu Bar Settings…* and *Quit Coreloom*.
- Mac: the desktop picture is read on your Mac only. A picture kept in Desktop, Documents, Downloads or another app's folder shows once you choose *Show it* in Customize, since macOS asks before an app reads those folders.
- The website shows Coreloom on the computer you're reading it on, Mac or Windows, with the right download first, and the phone app on an iPhone.
- Have 1.8.0? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Tried the menu bar readings or the new MacBook? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with your Mac's model and a screenshot if something looks off.

## [1.8.0] - 2026-10-27

Your in-game overlay on your phone: the phone app's new Overlay tab shows the game's frame rate, its frame-time graph and the readings the in-game overlay shows, even with the in-game overlay off. Errors and warnings now leave by themselves after five seconds, and on a Mac the sidebar sits below the window's buttons.

### Highlights

- **The Overlay tab on your phone.** It replaces the Memory tab (memory is now at the top of the More tab). It shows what the in-game overlay shows, in its colours: the game in front, its FPS and frame time, the frame-time graph with stutters marked, and your graphics card, processor and memory readings. Tap the full-screen button to use the phone as a second screen beside your monitor, upright or sideways; the screen stays on while it's full screen.
- **Your phone, your choice of readings.** The Overlay tab starts with what the in-game overlay shows, and offers every reading this computer has, so the phone can show more (or less) than the screen does. What you choose stays on the phone; *Same as my computer* goes back to the in-game overlay's list.
- **On even when the in-game overlay is off.** The phone's overlay has its own switch. With the in-game overlay off on the computer, the phone still shows the frame rate and readings.
- **Update notice on the phone.** When your computer has a newer Coreloom, a bar at the top of the phone app says so (install it on the computer, in *Settings › Updates*). After the computer has updated, the bar offers *Reload* to bring the phone app up to date too. × closes it for that version.
- **Messages leave after five seconds.** Errors and warnings no longer stay on screen: a switch Windows refused, a failed update check, a device that couldn't connect, a benchmark that stopped, Connect's firewall note, the limited-readings banner and the like disappear after five seconds, on Windows, on a Mac and on the phone. What something *is* stays (a "Restart to finish" status, a gauge that has no reading). Messages that used to open a dialog, such as *Export failed*, now show over the page and leave too.
- **Mac: the sidebar sits below the window's buttons.** The close, minimize and zoom buttons no longer overlap the sidebar, wide or narrow; the sidebar's collapse button moved next to the Coreloom name.

### In detail

- The computer measures the frame rate only while a phone shows its Overlay tab, and sends it twice a second with each frame's time, so the phone's graph moves as the game drew. On Windows it's measured from the graphics events Windows already records, as the in-game overlay does; nothing is added to games. A Mac can't measure another app's frame rate, so there the Overlay tab shows readings only.
- Phones still only read. Choosing readings on the phone changes nothing on the computer.
- The CPU page's note about missing sensors, the Gaming page's driver notice and the low-battery banner on Devices each show for five seconds when they apply; the driver notice counts as seen afterwards.
- Have 1.7.0? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*. Then reload Coreloom on your phone (the phone's new bar offers it).

### Feedback

Tried the Overlay tab with a game? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with the game, your phone and its browser, and a screenshot if something looks off.

## [1.7.0] - 2026-10-27

Coreloom on your phone: see your PC's or Mac's temperatures, load and power live on your phone, over your own network. Turn it on in the new *Settings › Connect*, scan the QR code with your phone's camera, and that's it: no app store, no account, no cloud.

### Highlights

- **Coreloom on your phone.** Your computer's readings in Coreloom's own design on an iPhone, Android phone or tablet: an Overview with the GPU and CPU gauges and health check, then Graphics, Processor (every core), Memory and More (drives, network, battery and your computer's specs), with two-minute live charts and light and dark themes. It's served by Coreloom itself and opens in the phone's browser; *Add to Home Screen* keeps an icon that opens it full screen.
- **Settings › Connect.** One switch lets phones connect. While the section is open it shows a QR code that pairs a phone the moment it's scanned, or a six-digit pairing code to type with the address. Paired phones are listed with when each last connected, and *Remove* unpairs one.
- **Private by design.** Connect answers only on private networks like your home Wi-Fi, and only phones you've paired. Pairing uses a one-time key exchange, and every reading is encrypted between your computer and your phone; nothing goes through the internet or any server. Phones can only look: nothing on your computer can be changed from a phone.

### In detail

- Connect is off until you turn it on. Pairing is open only while *Settings › Connect* is showing, each code and QR link works once, and a code changes every five minutes; five wrong tries replace it, and ten in a minute pause pairing for a minute.
- Windows: turning Connect on adds one Windows Defender Firewall rule, *Coreloom Connect*, for Coreloom on private and domain networks only (never public ones); turning Connect off or uninstalling Coreloom removes it. If your network is set to Public, Settings › Connect says so and opens Windows' network settings.
- Mac: no permission is needed to let phones connect. If the macOS firewall is on, macOS may ask once whether Coreloom may accept incoming connections.
- Coreloom listens on port 47101. While no phone is watching, Coreloom doesn't prepare any readings for one.
- Have 1.6.x? Choose *Check for Updates* (the Coreloom menu on a Mac, *Settings › Updates* on Windows), then *Install update*.

### Feedback

Tried it on your phone? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with the phone and browser you used, and a screenshot if something looks off.

## [1.6.1] - 2026-10-25

On a Mac, the Overview's top card now always fits your Mac's specs.

### Highlights

- **The Overview fits on smaller Mac screens.** In a narrower window, the card with your Mac's picture and specs kept the height it had before the specs came in, so the last specs ran under the cards below it. It now grows to fit them, at any window size.

### In detail

- Have 1.6.0? Choose *Check for Updates…* in the Coreloom menu (or let the automatic check find it), then click *Install update* in *Settings › Updates*, or simply quit and reopen Coreloom.
- Windows: nothing changes in the app.

### Feedback

Something not right on your Mac? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and the report from *Settings › Diagnostics › Export diagnostic report*.

## [1.6.0] - 2026-10-25

Coreloom now runs on the Mac, on Apple silicon and Intel with macOS 14 Sonoma or later. Every page of the Windows app is made for the Mac: its readings, its menu bar and Dock, its settings and its words. Download it from the README's buttons or the new website, drag it into Applications, and it keeps itself up to date like the Windows app.

### Highlights

- **A native Mac app.** The same pages and dashboard as on Windows, on macOS's own AppKit and Metal: a window with the traffic lights in its sidebar, a full app menu (⌘, for Settings, ⌘1–⌘9 for the pages, ⌃⌘S for the sidebar, Hide, Minimize, Zoom and Full Screen), a menu bar item with live readings, an icon on Apple's icon grid, and light, dark or the Mac's own appearance.
- **The Mac's own readings.** Apple silicon's performance and efficiency cores and their clocks, the GPU's load, renderer and tiler, the power of the CPU, GPU, Neural Engine and the whole Mac (IOReport), temperatures and fans (the SMC and the temperature sensors), memory pressure with app, wired and compressed memory and swap, batteries, drives and network. On Intel Macs, the SMC's temperatures, fans and power. Memory reads in binary units, as Activity Monitor shows it; storage in decimal units, as Finder does.
- **A picture of your Mac.** The Overview's header shows a MacBook, iMac, Mac mini, Mac Studio or Mac Pro, whichever yours is, lit in the color you pick (no Apple logo is drawn).
- **Gaming on a Mac.** Your Steam, Epic Games and Applications-folder games as cards or covers with Play, games added by hand (pick the app), and Game Boost with the switches that matter on a Mac: Game Mode, full power on the charger (Low Power Mode off, High Power Mode on where your Mac has it), keeping the Mac awake while a game runs, and Apple's Metal Performance HUD. Metal's shader caches are listed, and a macOS update that makes games compile them again is pointed out.
- **The in-game overlay on a Mac** shows Coreloom's readings over full-screen apps and games (⌥⌘O, or from the Graphics page), with what it shows, where and how big, as on Windows. Nothing is added to games, so it shows readings rather than a frame rate; Apple's Metal HUD shows that.
- **Benchmarks on Metal.** The CPU benchmark, the GPU benchmark's graphics and compute tests on Metal, and the stress test, with every result saved.
- **Smart Optimize for macOS.** App caches, logs, temporary files, Xcode's build files, shader caches, old installers in Downloads and the Trash; XProtect, Gatekeeper, System Integrity Protection, FileVault and the firewall; freeing inactive memory; login items; and refreshing the DNS cache.
- **Devices.** Bluetooth accessories with their batteries, connect, disconnect and the Bluetooth switch, and what's plugged in by USB, Thunderbolt or display cable, with Eject for drives. macOS asks once whether Coreloom may use Bluetooth, when you click *Allow Bluetooth*.
- **Updates on a Mac.** *Check for Updates…* in the Coreloom menu and the menu bar item. Updates download in the background, are checked against the release's SHA-256 checksums and their code signature, and replace the app after Coreloom quits; the old copy is put back if anything fails.
- **Download buttons and a website.** The README has a button for each Mac and for Windows, and [jerryubah.github.io/Coreloom](https://jerryubah.github.io/Coreloom/) picks the right download for your computer. Both always get the newest version.

### In detail

- Settings on a Mac: *Open at login* (a standard login item), *Open in the menu bar at login*, *Keep running in the menu bar*, *Hide the Dock icon while the window is closed*, readings in the menu bar menu, a translucent sidebar, and units like macOS's.
- Mac defaults on the first launch: the Mac's appearance, units like macOS's, CPU and GPU temperature alerts suited to Apple silicon (105 °C and 100 °C) or Intel (97 °C and 100 °C), and the readings that make sense on a Mac in the in-game overlay.
- Coreloom for Mac runs as you, with no helper, kernel extension or driver. Freeing memory, the DNS cache and the power mode ask for your password through macOS's own dialog, only when you click them.
- Coreloom for Mac isn't signed with a paid Apple developer certificate yet, so the first time you open it macOS asks you to confirm it in *System Settings › Privacy & Security* (*Open Anyway*). Updates installed from inside Coreloom don't ask again.
- Every release's Mac apps are built, signed, packaged, installed, opened on every page and photographed on GitHub's Apple silicon and Intel Macs before it's published. Those Macs are virtual machines without temperature, power or fan sensors, so real Mac hardware is the part least tried so far: reports are very welcome.
- Windows: nothing changes in the app. The release now also carries `Coreloom-Windows-Setup.exe`, the same installer under a name that always points at the newest version.

### Feedback

Something not right on your Mac? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and the report from *Settings › Diagnostics › Export diagnostic report*.

## [1.5.1] - 2026-10-22

The Benchmarking page's cards show your latest run, and GPU scores move to a bigger scale.

### Highlights

- **The cards show your latest run.** The big number on the Processor and Graphics card cards, and the parts under it, are now from the run you did most recently, so you see a new result as soon as it finishes. The *Your best* badge is gone from the cards; the **Best** badge stays on your highest CPU and GPU scores in the results list.
- **A bigger GPU scale.** Each GPU test now scores 10,000 points at its reference rate instead of 1,000, so GPU scores are ten times higher: an RTX 5090 that scored about 37,000 now scores about 370,000, the range Geekbench's GPU (OpenCL) scores are in. The CPU scale doesn't change.

### In detail

- GPU results saved by 1.5.0 are shown on the new scale (their score, its graphics and compute parts and each test's points are multiplied by ten; the measured rates stay as they were), so old and new runs compare fairly and the Best badge goes to the right one.
- CPU scores and stress test results don't change.
- Scores are still Coreloom's own: compare them with your own runs rather than with other benchmark apps.

### Feedback

Something not right? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.5.0] - 2026-10-22

A new **Benchmarking** page: benchmark your processor and graphics card, keep every result with a Best badge on your top scores, open any result for its clocks, voltages and overclocking, and stress test your hardware.

### Highlights

- **CPU benchmark.** Eight tests of everyday and demanding work, in the spirit of Geekbench: file compression, text processing, cryptography (SHA-256 and AES), navigation (shortest routes on a map), ray tracing, machine learning (matrix multiplication with AVX), a photo filter and physics. Each runs first on one core, then on every thread at once, for a **single-core** and a **multi-core** score. Memory bandwidth and latency are measured too. It takes about a minute.
- **GPU benchmark.** Five tests on your graphics card, in the spirit of 3DMark: two graphics tests (a surface lit by 64 moving lights at 1440p, and a ray-marched 3D scene with soft shadows at 1080p) and three compute tests (FP32 arithmetic, memory bandwidth, an N-body physics step), for a **GPU score** with **graphics** and **compute** parts. It draws off-screen on Coreloom's own Direct3D 11 device; with more than one graphics card you pick which. *Run both* runs the two benchmarks back to back.
- **Every result saved, the best one badged.** Results are kept on your PC, newest first, with a filter for CPU, GPU and stress tests. The highest CPU score and the highest GPU score wear a **Best** badge (it moves when you beat it), and each card at the top shows your best score, its parts, and how your latest run compares.
- **Details for every result.** Click a result for each test's rate and points (single- and multi-core for the CPU), the clocks, temperatures, power and voltages during the run (lowest, average, highest), and what they say about how the hardware was set up: the fastest core clock and boost, whether **Precision Boost Overdrive** looks on (from power going past AMD's stock limit), peak power, core voltage, whether anything held the processor back; and for the graphics card its peak core and memory clocks against the card's rated maximums, its **power limit against the default** (raised, default or lowered), voltage and what limited its clocks. Settings beyond stock are marked *Raised*. Plus the PC it ran on (processor, graphics card and driver, memory and speed, motherboard, BIOS, Windows).
- **Stress test.** Load the processor, the graphics card or both for 1, 5, 15, 30 or 60 minutes or until you stop. Every answer is checked against the first one, so a calculation error (an unstable overclock or undervolt) is caught; the run is split into loops and, as in 3DMark, passes with no errors and at least 97 % stability (the slowest loop against the fastest). Live temperatures, clocks, errors and loop bars while it runs; the result is saved with its verdict and readings.

### In detail

- Scores are Coreloom's own scale: each test scores 1,000 points at a reference rate and the overall scores are geometric means, so every test counts the same. The CPU reference is one core of the 2.8 GHz Intel Xeon Coreloom is built on (a GitHub build machine's Ice Lake core scores about 1,700 single-core). The GPU reference is an estimate for an entry-level gaming card (about 2.5 TFLOPS and 110 GB/s) worked out from each test's arithmetic; it hasn't been checked against real cards yet. Compare scores with your own runs, not with other benchmark apps.
- Leave the PC alone during a stress test: other work slows it down and counts against its stability.
- The stress test stops on its own at the first calculation error, if the graphics driver resets, or if the processor stays at 100 °C or the graphics card at 95 °C for five seconds. Processors and graphics cards also protect themselves by slowing down.
- Coreloom only reads clocks, voltages and power limits; it never changes them. Nothing is added to games, and nothing is drawn on screen by the GPU tests.
- Results are saved in `benchmarks.json` in Coreloom's settings folder (up to 200, always keeping the best of each kind).

### Feedback

Scores that look off, or a stress test that fails on a PC you know is stable? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with the result's details and a CoreloomDiag report.

## [1.4.9] - 2026-10-17

The Gaming page's boost count matches its switches, and core scheduling's power plan note is no longer red.

### Highlights

- **The ring counts every boost.** With all nine performance boosts on, the ring now reads 9/9 (it read 8/8 because Ultimate Performance wasn't counted on a Ryzen X3D). The count follows every switch as you turn it on or off, and *Boost now* turns on every boost that's off, Ultimate Performance included.
- **A grey power plan note.** In core scheduling's *Details*, the *Power plan* pill shows your plan in grey instead of red. Hover it, or the Ultimate Performance card, for how that plan affects AMD's core parking on a Ryzen X3D.

### Feedback

Something not right? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.4.8] - 2026-10-17

A tidier Gaming page and pages whose cards line up: rows of cards now start and end on one line, the CPU core scheduling card moved into its boost's Details, and the extra lines under Ultimate Performance and the shader cache are gone.

### Highlights

- **Performance boosts in clean rows.** The nine boosts sit in three rows of three; the cards in each row start and end on the same line, and the section ends on one straight line. In a narrower window (two columns) the last card spans the row so the bottom stays straight.
- **No yellow line under Ultimate Performance.** On a multi-CCD Ryzen X3D its advice (Balanced keeps AMD's core parking working) now shows when you hover the card, and *Boost now* still leaves it alone.
- **Frame limiter and shader cache end together.** The two cards are the same height: the frame limiter's pacing row and the shader cache list both reach the bottom. The note under the cache list moved to the ⓘ next to *On this PC*.
- **CPU core scheduling lives in its boost.** The separate card under the frame limiter is gone. *Details* on the *Intelligent CPU core scheduling* boost opens everything it had (the cores and where the game runs, AMD's checks, *Test a game*, and the games kept on chosen cores) as a card over the page. While a test runs, the boost says which round it's on, and when a result is ready it says so.
- **Cards that line up on every page.** Cards side by side now end on one line, and the extra room goes to content that can use it instead of empty space: the process lists on the Processor and Memory pages show more apps, a drive's chart grows so its volumes line up, the Memory tiles share the donut card's height, and both columns of Smart Optimize, the two halves of *All sensors* and the Bluetooth cards in a row end together.

### In detail

- The boost descriptions were trimmed so the rows are about the same height before anything is stretched.
- A new developer tool draws Coreloom's pages with sample data on GitHub's Windows machines, so their layout can be checked as rendered by WPF before a release; it isn't part of the app.

### Feedback

Something not lined up on your screen? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and your window size and scaling.

## [1.4.7] - 2026-10-17

Intelligent CPU core scheduling for Ryzen X3D in place of Auto HDR, an overlay you can move and resize in the game, cards that fit their content, a compact AMD card and a leaner frame limiter.

### Highlights

- **Intelligent CPU core scheduling.** A new performance boost, in place of Auto HDR. It works out which cores suit games: on a multi-CCD Ryzen X3D such as the 9950X3D, the CCD with the 3D V-Cache ("cache cores") and the one that clocks higher ("frequency cores"); on hybrid processors, the performance and efficiency cores. Its card (under the shader cache) shows the cores, how much of the game's load each group carries while you play ("Cyberpunk 2077: 85 % of the load on the cache cores"), and checks what AMD's own scheduling needs: the 3D V-Cache driver and service from AMD's chipset driver, AMD's preference, Game Mode and a power plan that lets cores park. *Test a game* plays your next game 30 seconds at a time on Windows' choice and on the cache cores, four rounds, and offers a profile for that game only when the cache cores are clearly and consistently better (at least 3 % more FPS, or 5 % better 1% lows); you choose to keep it. Kept profiles apply when the game starts, and never against AMD's driver: not for a game AMD has its own preference for, not when its cores were chosen elsewhere, not when AMD's driver already keeps it on the cache cores, and never on the frequency cores. Turning it off, or closing Coreloom, gives those games Windows' choice back.
- **Move and resize the overlay in the game.** *Move on screen* in the overlay settings, or Shift + the overlay hotkey (Shift+End by default), shows an outline: drag the overlay anywhere, drag its corner to make it bigger or smaller, and use S / M / L next to each line to size that line on its own. Where you drop it is kept, also after a restart. Nine places (now with the middle), fine-tuning of X and Y, and, if you like, a place for each game.
- **Overlay sizes.** Compact, Standard, Expanded or your own scale; text, the graph and spacing follow, and *Follow the screen* keeps the overlay the same size relative to your display on 1080p, 1440p and 4K and across Windows' scaling.
- **A tidier Show section.** The overlay's readings are chips in one row per line, each line with its size, instead of a long list of checkboxes.
- **Cards fit their content.** On every page, a card is as tall as what it holds instead of being stretched to its neighbour's height: Memory, Gaming, Storage, Smart Optimize, Devices and the Processor page. Only a card whose content can use the room (Smart Optimize's *Speed up*, which then lists more startup apps) grows.
- **A compact AMD card, above Cores.** The Processor page's AMD card moved right above the per-core table and lost most of its text: the architecture as a badge (CPUID signature on hover), the readings as tiles, the readings your processor doesn't report on one line (why on hover), and the five tuning controls as one-line rows with a status pill (details on hover).
- **A leaner frame limiter.** How it works, the adaptive pacing method, why a limit and what *Apply to* covers moved to ⓘ tooltips; the pacing of the game you're playing is one row. The card is much shorter, and the core scheduling card fills the column beside it under the shader cache.

### In detail

- Core scheduling only reads AMD's 3D V-Cache driver (the `amd3dvcache` driver and `amd3dvcacheSvc` service, and the preferences under `HKLM\SYSTEM\CurrentControlSet\Services\amd3dvcache\Preferences`); it never changes them or restarts the service. A game's cores are set from outside the game, the way Task Manager's *Set affinity* does; nothing is added to the game. If Windows or the game's anti-cheat refuses, the card says so and nothing else happens. Each step is written to the log (*Gaming*).
- Where the load sits comes from Windows' per-processor counters (the ones Task Manager uses) while a game is in front, so it's a good guide rather than an exact count of the game's own threads.
- On a multi-CCD Ryzen X3D with AMD's driver installed, the *Ultimate Performance* boost now says it's better left off (it stops the core parking AMD's driver uses to keep games on the cache cores), and *Boost now* leaves it alone.
- Auto HDR is no longer a boost; turn it on in Windows' *Settings › Display › Graphics*. Coreloom leaves the setting as it was.
- Two memory modules that report the same slot (many AMD boards call one slot in each channel "DIMM 1") are now named with their channel, e.g. "DIMM 1 · Channel A".
- Overlay places are kept per game by program file name; a place saved while moving the overlay from Coreloom's own window goes to the last game that was in front.

### What wasn't measured

- Core scheduling's test and profiles haven't been run on a real Ryzen 9 9950X3D or in real games here; the layout reading, the load shares, AMD's checks, the A/B test's rules and the profile handling are tested against built Windows topology data and a simulated driver. How much a game gains on the cache cores varies by game, which is why profiles are only offered after a test in that game.
- Dragging and resizing the overlay, and the new sizes on 1440p/4K and at different Windows scaling, haven't been tried on a Windows PC here.

### Feedback

Something not right? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report, or copy the lines from *Settings › Logs*.

## [1.4.6] - 2026-10-17

Adaptive frame pacing, games you add yourself, a log viewer with every process the memory clean-up touched, lighter monitoring while you play, and a detailed AMD processor card.

### Highlights

- **Adaptive frame pacing (Top pick).** A new switch at the top of Gaming › *Frame limiter*: "an intelligent engine that monitors actual frame times and automatically finds a stable FPS target for each game" (frame stability · 1% lows · smoothness). While a library game plays, Coreloom measures every frame, finds the frame rate the game holds with steady 1% lows over the last two minutes, and sets that game's own limit in the NVIDIA driver. It moves a step at a time (at most 15 % down, 10 % up, and only up when the graphics card has room), never back to a limit the game couldn't hold, and not again until a change shows in the frames. It stays just under your refresh rate with G-SYNC or FreeSync, and with frame generation (set per game: 2×, 3×, 4×) it keeps whole rendered frames and at least 40 of them a second. It's off until you turn it on, leaves alone any game you gave a limit yourself, and turning it off removes the limits it set. Without an NVIDIA driver it suggests a limit instead.
- **Add games by hand.** *Add game* on the Gaming page: pick the game's .exe, give it a name (one is suggested), a picture or the program's icon, and optional launch options. It shows as "Added by you", is recognised when it runs, gets the overlay's frame counter and its own frame limit like any other game, and can be edited or removed.
- **See every process the memory clean-up touched.** *Free up RAM* now lists each process with its PID, memory before and after and what was reclaimed, or why it was skipped or failed, with a trimmed / skipped / failed filter. Coreloom only trims; it never ends a process, and the totals say so.
- **A log viewer.** *Settings › Logs* (or *Open logs* on the memory card, or *View logs* in Diagnostics): every entry with its time, a search box, level and category filters, and copy and open-folder buttons.
- **Lighter while you play.** With a game in front, Coreloom reads sensors less often (every 2 s by default; 1 s, 2 s or 5 s, and never slower than 1 s while the overlay shows readings), at low priority, gives the game priority and stops redrawing its window behind the game. The sensor refresh interval is now labelled from 0.25 s to 5 s (lightest), and *Settings › Diagnostics* shows what each part of Coreloom costs: sensor reading, the window, the overlay's graph and its frame counter.
- **AMD processor details.** The Processor page gains an *AMD processor* card: architecture and codename (Zen to Zen 5, e.g. "Zen 2 · Renoir"), laptop or desktop, the CPUID family and model, and instruction sets and features. Where the processor reports them: PPT, TDC, EDC, cores/SoC power, SoC voltage and current, fabric, memory-controller and memory clocks, SoC and I/O-die temperatures; the others are listed with why. *Limits and tuning* shows AMD's stock power limit for desktop models, says whether Precision Boost Overdrive looks on (from package power over the last hour), and shows Curve Optimizer, Eco mode and manual clocks as unavailable with where to change them. It's read-only: Coreloom never changes processor tuning.
- **Boost and throttling on every processor.** New *Boost* (how far above base the processor runs) and *Performance limit* (under 100 % when power, heat or Windows' power policy holds it back) readings, and the processor's instruction sets and features under Specifications.

### In detail

- Adaptive pacing reads frames the same way as the overlay (Windows' graphics events; nothing is added to games) and only while it's on and a game is in front. Loading screens and pauses are left out. Each limit it sets, each session's result and why are written to the log (*Gaming*), and the limit shows as "· adaptive" under *Apply to*. Whether the driver applies a changed limit to a game that's already running depends on the game; when the frames don't show it, adaptive pacing waits for the game's next start.
- Memory clean-up skips the app in front, Coreloom and the Windows processes the desktop needs before opening them, and names the reason when Windows refuses (for example a protected process). Every process is also written to the log.
- AMD readings come from LibreHardwareMonitor (as administrator with PawnIO); which ones exist depends on the processor and its BIOS. Ryzen 4000 processors get package power, clocks and temperatures, but LibreHardwareMonitor has no SMU table for them, so TDC, EDC and PPT show as not reported. The stock limit is AMD's 1.35 × TDP for desktop models; laptop limits are set by the laptop's maker and aren't reported to Windows.
- Games added by hand are matched by their exact program first, and never by a broad folder such as the Desktop or Downloads.

### What wasn't measured

- The effect on frame rates with and without Coreloom on a lower-end PC (Ryzen 4000, GTX 1650) couldn't be measured here; *Settings › Diagnostics* now shows the numbers, and [TESTING-ON-YOUR-PC.md](docs/TESTING-ON-YOUR-PC.md) has the steps to compare.
- Adaptive pacing, the AMD card and the new memory list are tested against recorded and simulated data, not yet on real games and Ryzen processors.

### Feedback

Something not right? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report, or copy the lines from *Settings › Logs*.

## [1.4.5] - 2026-10-16

The frame-time graph is back in the in-game overlay, and the frame limiter's mark next to FPS is gone.

### Highlights

- **The frame-time graph shows again.** Since 1.4.3 the graph is drawn in a small see-through window of its own laid over the overlay, so it can glide at your display's pace. That window was being filled in a way Windows accepts but doesn't put on screen, so the graph never appeared. It now shows, smooth and in place, and moves with the overlay.
- **The graph's place always shows.** With no game in front (FPS "—"), the graph is a flat line under the FPS line instead of being nearly invisible, so you can see where it is and that it's on.
- **No frame limiter mark.** The small green pill with the limit next to FPS is gone. When a game is limited, the limit still shows as the dashed green line on the graph.

### In detail

- The fix was found and checked with a new test on GitHub's Windows machines that puts a window set up like the overlay on screen, draws the graph's window over it from another thread, and reads the pixels back: before the fix the overlay's color showed through where the graph should be; after it, the graph's pixels are on screen, also after the overlay moves.

### Feedback

Something still not where it should be? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.4.4] - 2026-10-16

Covers for every game without asking, no G-SYNC warning while G-SYNC is on, and a quieter search box.

### Highlights

- **Covers for every game, automatically.** A game that has no picture on your PC (most Ubisoft, EA, Battle.net, Riot and GOG games) now gets one by itself when the Gaming page scans your games: from its store's own pictures, else from Steam's store, where most of these games are sold too. There's no *Download covers* question any more. A game Steam doesn't have keeps its initials rather than getting another game's picture.
- **No G-SYNC warning while G-SYNC is on.** The yellow "G-SYNC looks switched off for your display" line under the G-SYNC boost is gone; the display report it relied on said "off" even with G-SYNC switched on.
- **A quieter search box.** The list under an empty search box now shows only *Start typing…*, without the Ctrl+K line. Ctrl+K and Ctrl+F still jump to the box.

### In detail

- Only the game's name (or its Steam app number) is sent: a search on `store.steampowered.com`, the game's pictures from `api.steampowered.com`, and the pictures themselves from Steam's picture servers. Names have to match exactly, apart from capitals, ™ and ®, apostrophes, punctuation, accents and the edition ("Deluxe Edition", "GOTY"), so a DLC or another game of the series is never taken for it.
- The tall 600 × 900 cover comes first; when a game has none, Steam's wide store picture is used instead. Newer games keep their pictures under addresses with a code in them, which Coreloom now asks the store for, so recent releases get their covers too.
- Pictures are saved in `%LOCALAPPDATA%\Coreloom\Artwork` and reused. A game nothing is found for is looked up again after a week; when the internet can't be reached, it simply tries again next time.

### Feedback

Something still not where it should be? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.4.3] - 2026-10-16

A smoother, lighter in-game overlay and three new boosts: the frame-time graph now glides at your display's pace and reacts at once, the overlay drops its outline and stays out of your game's way, the frame pacer is now the frame limiter, and the Boosts section adds G-SYNC, a sized NVIDIA shader cache and Auto HDR.

### Highlights

- **A fluid frame-time graph.** The overlay's graph used to step along at a low, uneven rate. It now draws on a thread of its own, on a precise timer, at an even share of your display's refresh rate (120 times a second on a 240 Hz display), with every frame placed at the moment it was shown, so it glides smoothly and a spike shows up the moment it happens. It looks exactly like the preview in the overlay's settings.
- **Out of your game's way.** The overlay is drawn on the processor, never on the graphics card the game is using; the graph's thread and the frame-rate reader run at low priority and allocate nothing as they go; while a game is in front, Coreloom as a whole steps down to below-normal priority so the game's threads always come first; and the overlay only re-asserts itself on top when another window actually covers it.
- **No outline on the overlay.** The overlay is just the smoked glass now, the same as its preview, without the light rim around it.
- **Frame limiter.** The frame pacer is renamed *Frame limiter* everywhere: the Gaming page, its messages, search and the overlay's settings.
- **G-SYNC & adaptive refresh.** A new boost (NVIDIA) turns on G-SYNC for fullscreen and windowed games, so the display's refresh follows the frames the graphics card sends: no tearing and less stutter. It recommends keeping your frame limit just under the refresh rate (for example 237 FPS on a 240 Hz display), says when G-SYNC is switched off for your display in the NVIDIA Control Panel, and isn't offered on a display without variable refresh. It improves how frames are shown, not the frame rate itself.
- **NVIDIA shader cache, sized.** The shader cache boost now has a size: 10 GB (recommended), 100 GB for a big game library, or Unlimited, with the limit currently set shown under the picker. A bigger cache keeps compiled shaders between sessions, so fewer stutters come back; it doesn't remove every shader stutter or raise the average frame rate.
- **Auto HDR.** A new switch (Windows 11, HDR display) gives SDR games HDR brightness and color. Use a game's own HDR when it has one, and don't stack it with RTX HDR. As it changes how games look rather than how they run, *Boost now* leaves it alone and it isn't counted with the boosts.
- **Clearer boosts.** Every boost card now shows what it helps with (*Latency*, *Performance*, *Frame stability*, *Smoothness*, *Visual fidelity*), and the new ones also show a recommendation and what they don't do.
- **No Ctrl K badge.** The search boxes no longer show the *Ctrl K* badge. Ctrl+K and Ctrl+F still jump to the search box.

### In detail

- G-SYNC is set in the NVIDIA driver's global profile (the same settings as *Set up G-SYNC* and *Enable G-SYNC globally*), along with Windows 11's *Optimizations for windowed games* variable-refresh setting; turning the boost off puts the driver back to its default, fullscreen only.
- The shader cache size is the driver's *Shader Cache Size* setting. The boost counts as on when a size of 10 GB or more is set, and turning it off puts back the driver's default. Changing the size while it's on applies it at once.
- Auto HDR is Windows' own setting (*Settings › Display › Graphics*). Coreloom checks for an HDR display and asks you to turn HDR on when it's off.
- On a PC whose precise timer still wakes late (some virtual machines), the graph asks Windows for a 1 ms timer for Coreloom while it draws, as games do.
- The graph's own window is see-through to clicks, never takes focus, and is never in the taskbar or Alt+Tab, like the overlay. Nothing is injected into games.

### Feedback

Something still not where it should be? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.4.2] - 2026-10-15

Polish for the new design: temperatures take their own colors, the edge glow matches each card, the collapsed sidebar shows its icons in full, dropdowns stay with their box, the search list sits centered under the search box, and Coreloom's shortcuts switch to the dark-mode icon too.

### Highlights

- **Temperatures in their own colors.** Temperature gauges and cards now show how warm a reading is, like a thermometer: a blue gradient when cool, teal-green when normal, amber to orange when warm and orange to red when hot. The card's glow, its sparkline and its icon take the same color, and it fades smoothly from one to the next as the temperature changes. This covers the Graphics and Processor temperature cards and the GPU and CPU temperature cards on the dashboard.
- **An edge glow in the card's own color.** Hovering a card lights its edge in the color already glowing inside it (green for graphics, blue for a cool temperature, your accent on the banners), as a soft glow spreading just outside the edge with a bright line on it. The second, shifted shade is gone, so the hero card no longer glows purple.
- **Collapsed sidebar icons in full.** With the sidebar collapsed, every icon sits centered in its button instead of being cut off on the right, and the logo, the expand button and the update badge line up with them.
- **Dropdowns stay put.** While a dropdown list is open (the frame pacer's *Apply to* and every other picker), the page under it no longer scrolls: the wheel scrolls the list itself when it is long, and otherwise does nothing. If the page moves another way, the list moves with its box, and closes once the box scrolls out of view.
- **Search list centered.** The quick-search list on the Devices and Gaming pages now sits exactly under the search box, the same width and centered, whatever Windows' left- or right-handed menu setting is.
- **Dark-mode icon on your shortcuts.** With the dark theme on, Coreloom's Start menu entry, desktop shortcut and pinned taskbar button show the dark-mode icon too, and go back to the usual icon with the light theme.

### In detail

- Windows draws a shortcut's icon from the shortcut itself, so Coreloom points its own shortcuts (named *Coreloom* and starting this copy of Coreloom.exe) at `coreloom-dark.ico`, which now installs next to the app. A shortcut you gave an icon of your own is left alone. Explorer is told to redraw them; a pinned taskbar button can take until Explorer next refreshes its icons.
- An update reinstalls the shortcuts with the usual icon; Coreloom switches them back as it starts.
- With *Reduce motion* on, a temperature's color changes without fading.

### Feedback

Something still not where it should be? [Open an issue](https://github.com/jerryubah/Coreloom/issues) with a screenshot and a CoreloomDiag report.

## [1.4.1] - 2026-10-15

A design overhaul: smooth squircle cards that glow in their own colors, a darker dark mode, a floating glass sidebar, tick-ring gauges, liquid toggles, quick search and eased scrolling, crisper text, an animated splash with a dark-mode icon, and a redesigned in-game overlay with a frame-time graph. The frame pacer can now limit one game on its own.

### Highlights

- **Squircle cards everywhere.** Every card, tile, button, field, menu and pop-up has smooth, continuously curved corners (the same corner Apple uses), drawn the same way everywhere.
- **Cards that glow.** Cards with data light up in their own color from below, with a lit lower edge and a glassy top rim: the processor card in blue, graphics in green, memory in violet, health in its status color, the page banners in your accent. Move the pointer over one and its edge lights up where the pointer is, in two shades, following it smoothly and growing brighter as you near the edge. Only the edge glows, never the content.
- **Darker dark mode.** The background is now near-black (not black), with cards, fields and tracks a step deeper, and secondary text a touch brighter so it stays easy to read.
- **Floating glass sidebar.** The sidebar floats in from the window's edges as a pane of liquid glass: a squircle with a bright rim along its top and bottom corners, over two soft lights in your accent colors (and Windows' Mica, when it's on).
- **Gauges as glowing tick rings.** Every gauge is a ring of fine ticks: lit ones brighten toward the head, which reaches a little further and glows, and the bigger gauges have a soft orb of light inside. They keep the green, blue, orange and red scale and still glide with the reading.
- **Liquid toggles.** Press a switch and its knob swells into a clear glass lens over the track; let go and it flows across with a springy overshoot as the track fills with your accent.
- **Quick search.** The search boxes on the Devices and Gaming pages drop a panel down as you type: *Show all matches* plus the best few results with their icon and details. Use the arrow keys and Enter, or click; Ctrl+K or Ctrl+F jumps to the search box from anywhere on the page.
- **Smooth scrolling.** Scrolling with the mouse wheel or touchpad glides and eases into place everywhere, and lists inside a page scroll before the page does.
- **Animated splash and dark-mode icon.** The startup splash is now 16:9, with ribbons of blue light flowing across deep navy, the icon on a breathing halo, the wordmark and a glowing striped loading bar that moves on with each startup step. A new dark-mode icon (the mark on a dark glass tile with a blue rim) replaces the light one in the window, taskbar, tray, sidebar, About page and splash whenever the dark theme is on.
- **Per-game frame limits.** The frame pacer has an *Apply to* picker: keep one limit for all games, or pick a game to give it a limit of its own, set in the NVIDIA driver's profile for that game's program. Games with their own limit show as chips under the picker, where × removes the limit again.
- **In-game overlay redesign.** The overlay is a squircle of smoked glass with a light rim, the FPS number is bigger and bold, a new frame-time graph under it shows how evenly frames arrive (stutters show as amber or red spikes), and a small green mark with the limit appears while the frame pacer limits the game in front, with the pacer's target as a dashed line on the graph.

### In detail

- Text is crisper: large text (titles, headline numbers, the splash) is laid out with its true glyph shapes, the pages sit on an opaque layer so text keeps ClearType, and the sidebar's text is smoothed in grayscale where Mica shows through it.
- Headline numbers on cards use bold Inter with fixed-width digits, so they don't jitter as they count.
- The frame-time graph is on by default for everyone who shows the frame rate on the overlay; it can be turned off with the other readings in the overlay's settings, where the preview shows a sample trace until a game runs.
- A game's own limit applies from its next start. When NVIDIA already has a profile for the game (most popular games), the limit is set there; otherwise Coreloom creates a profile named *Coreloom: game name*, and deletes it again when the limit is removed.
- The overlay knows a game is paced from the limits set in Coreloom (and the all-games limit, also when it was set in the NVIDIA Control Panel and the Gaming page has seen it since).
- With *Reduce motion* on, scrolling, the splash, the cards' edge light and the gauges move without animation.

### Feedback

Found a bug, or a game whose own limit doesn't take? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.4.0] - 2026-10-14

A new Gaming tab brings your games and the settings that make them run best into one place: your library as cards or covers, one-click boosts for Windows and the graphics card, a frame pacer for even frame times on high-refresh displays, and shader-cache care for fewer stutters.

### Highlights

- **Gaming tab.** A new tab above Graphics. The banner shows how many boosts are on, the game you're playing with its frame rate, your display's refresh rate, the frame limit and the graphics driver, and *Boost now* turns on everything that's off.
- **Your games, as cards or covers.** Installed games from Steam, Epic Games, GOG, Xbox, Ubisoft Connect, EA app, Battle.net and Riot, as a list of cards or a grid of covers. Search, sort by recently played, name or size, start a game with *Play*, or open its folder. Covers come from your launchers' own picture caches; games without one can download it from their store, only when you ask.
- **Performance boosts.** Switches for hardware-accelerated GPU scheduling (HAGS), the Ultimate Performance power plan, Game Mode, Windows 11's optimizations for windowed games, turning off Xbox Game Bar's background recording, and the NVIDIA driver's *Prefer maximum performance* mode. Each switch shows whether it's on and can be turned off again; switching Ultimate Performance off goes back to the plan you had.
- **Frame pacer.** A frame-rate limit for every game, set in the NVIDIA driver's own high-precision limiter, so nothing is added to games and it's safe with anti-cheat. *Automatic* picks a limit just under your refresh rate (138 FPS on 144 Hz, 224 on 240 Hz) so G-SYNC or FreeSync stays engaged and frames never queue up. While you play, the card shows the game's FPS, 1% low and how evenly its frames arrive.
- **Shader cache.** An *Unlimited shader cache* switch makes the NVIDIA driver keep every pipeline it compiles, so games don't compile the same shaders again mid-play. The card shows how much is cached and tells you when a new driver has reset the caches.

### In detail

- Settings › Updates moved to the bottom of the Settings list, below About.
- HAGS takes effect after a restart; the switch says *Restart to finish* until then.
- Games start through their own launcher as you, not as administrator, even though Coreloom runs elevated.
- The frame pacer and shader-cache switch need an NVIDIA graphics card. On AMD graphics the card explains where AMD Software has the same settings.
- Coreloom doesn't pre-compile shaders by injecting into games, as some tools do: that is exactly what anti-cheat systems ban for.

### Feedback

Found a bug or a game that's missing from your library? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.5] - 2026-10-14

Smart Optimize's cards now fit their content with no empty space, and the Devices page reads more clearly.

### Highlights

- **Smart Optimize cards fit their content.** The four cards stack in two columns, Cleanup over Free up memory and Protection over Speed up, each only as tall as what's in it. The bottoms of the two columns line up, and Speed up's list of startup apps uses the extra room. In a narrow window the cards drop to one column.
- **Smart Optimize moved up.** It now sits above Performance History in the sidebar.
- **Search starts where you'd expect.** The grey hint in the device search box disappears as soon as you click in it, so the blinking cursor sits plainly right after the magnifier, where your typing begins.
- **Clearer headings on the Devices page.** "Bluetooth devices" and "Wired and USB devices" are now larger section headings with a short subtitle, a step above the group names like "Keyboards and mice".

### Feedback

Found a bug or a device that's listed wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.4] - 2026-10-14

The Devices page lines everything up on one grid and sorts wired devices more sensibly, and the Smart Optimize banner gets a vivid accent gradient with a ring you can actually see.

### Highlights

- **Wired devices line up.** Each group of wired devices (keyboards and mice, audio, displays, lighting, storage…) is now a column on the same grid as the Bluetooth cards above, and groups stack under each other to fill the width instead of leaving most of the page empty.
- **Smarter grouping.** A device is only listed under *Controllers* when it's really a game controller, so RGB "LED controllers" go under the new *Lighting* group (with lights like a Litra Beam), a monitor's USB link goes under *Other devices*, audio interfaces like a Scarlett go under *Audio*, and USB controller cards aren't listed as devices at all. Devices that report a garbled name get a readable one.
- **Bluetooth switch and search.** The Bluetooth switch sits right next to the Bluetooth title. The search box is wider, the text you type starts right after the magnifier, and clicking anywhere outside the box (or pressing Esc) leaves it. The same goes for every text box in the app.
- **Smart Optimize banner.** The banner washes in your accent color as a gradient, and the ring is drawn as a glowing sweep from a lighter shade through your accent to a warmer one. The ring is lit before you scan, a bright comet circles it while working, and it turns green, orange or red with the result. The main button shares the gradient.

### In detail

- The gradients are made from the accent color you pick in Settings, so they follow it and the light and dark themes.
- *Scan again* steps back to a plain button when it sits next to *Clean up and optimize*.
- The word under "Ready when you are" in the ring is gone; it only repeated the headline.
- The Eject button on a drive is now a compact icon button (with a tooltip), leaving more room for the drive's name.

### Feedback

Found a bug or a device that's listed wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.3] - 2026-10-14

The Bluetooth cards on the Devices page are now compact, so more of your devices fit on screen at once.

### Highlights

- **Compact device cards.** Bluetooth cards are about half as wide and a little shorter. They keep the same width however many devices you have and wrap onto new rows, so a wide window now shows five or six devices in a row instead of three.
- **Status in one place.** The connected pill now sits in the card's status row next to the battery, instead of repeating *Connected* twice. Disconnected devices show *Last connected …* in the pill, and the pill reads *Connecting…* or *Disconnecting…* while a request is running.
- **Room for long names.** Device names use the card's full width, and hovering a name or the status shows it in full when it's cut short.
- **Wired devices match.** The wired and USB device tiles use the same compact width.

### Feedback

Found a bug or a device that's listed wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.2] - 2026-10-14

A new Devices page shows everything connected to your PC and lets you connect and disconnect Bluetooth devices with one click.

### Highlights

- **Devices page.** A new tab below Storage lists your Bluetooth devices as cards and your wired devices grouped by type: keyboards and mice, controllers, audio, displays, cameras, storage and more.
- **Connect and disconnect.** Every Bluetooth card shows what the device is, a live connected indicator, and a Connect or Disconnect button. Connect brings back headphones and speakers that switched to your phone or another computer.
- **Battery at a glance.** Devices that report their battery show it on the same green-to-red scale as the gauges, and a note warns when a connected device runs low.
- **Bluetooth switch and pairing.** Turn Bluetooth on or off right on the page; *Pair a new device* opens Windows' Bluetooth settings.
- **Safely remove drives.** USB drives get an Eject button, and wired devices with a driver problem are flagged.

### In detail

- Connect for headphones and speakers sends the same request as the Connect button in Windows' Bluetooth settings. Keyboards, mice and controllers are called too, though most reconnect by themselves when you turn them on or press a button.
- Cards update as soon as Windows reports a device connecting or disconnecting, and every few seconds while the page is open. Connected devices come first; others show when they were last connected.
- Search finds devices by name or type in both lists.
- Devices paired over both Bluetooth Classic and Bluetooth LE show as one card.
- If a device doesn't answer, the card says why and what to try. Ejecting a drive that's in use says which app is holding it when Windows tells.

### Feedback

Found a bug or a device that's listed wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.1] - 2026-10-14

Smart Optimize cleans up, protects and speeds up your PC in one click, the Storage and Network pages can test drive and internet speed, and every gauge now speaks the same colors.

### Highlights

- **Smart Optimize.** A new page below Performance History. *Smart Scan* finds junk files, checks Microsoft Defender's protection and threats, memory and startup apps; *Clean up and optimize* then frees the space, removes threats, trims memory and refreshes the network cache. Each part has its own card for more control.
- **One color scale for every gauge.** Green when idle or cool, blue in the normal range, orange when heavy and red at the limit, gliding from one to the next as the value moves. The memory and drive rings use it too.
- **Drive speed test.** On the Storage page: sequential and random read and write speeds, like CrystalDiskMark, with live gauges.
- **Internet speed test.** On the Network page: download, upload, ping and jitter, with a live gauge.
- **Health for memory and storage.** The Memory and Storage pages get health cards, and the Overview's *System health* card now shows four parts.

### In detail

- Cleanup looks at temporary files, Windows temporary files, browser caches (Chrome, Edge, Brave, Vivaldi, Opera, Firefox), crash dumps and error reports, the thumbnail cache, shader caches, Windows Update downloads and the Recycle Bin. Only those folders are touched: never through links, never temp files younger than a day, never files in use. The last four are off by default and say why.
- Protection uses Microsoft Defender itself: its status and threats, *Quick scan*, *Update definitions* and *Remove threats*. If another antivirus is in charge, the card names it.
- *Free up RAM* trims memory background apps aren't using (never the app in front), with an option to clear the standby cache too.
- *Speed up* lists your startup apps with switches (the same ones as Task Manager, so turning an app off doesn't uninstall it) and offers *Flush DNS cache* and *Optimize drives*.
- The drive test uses a temporary file of 256 MB, 1 GB or 4 GB that bypasses the file cache and is deleted afterwards, also if Coreloom closes mid-test. Results are colored by what's fast for that kind of test.
- The internet test uses Cloudflare's speed test servers and shows the server location and your provider. It's the only time Coreloom contacts a server other than GitHub, and only when you start it.
- Memory health checks memory use and how close virtual memory (the commit charge) is to its limit; storage health checks free space, drive wear and drive temperature.
- The Memory page's tiles now fill the height next to the memory donut, all the same size, and the cards line up.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.3.0] - 2026-10-13

A new in-game overlay shows your frame rate and sensors on top of games, and health cards tell you at a glance how your PC is doing.

### Highlights

- **In-game overlay.** See FPS, frame time and 1% lows next to GPU load, temperature, power and fan speed, CPU load and temperature, RAM and more, on top of your games, much like the NVIDIA or Steam overlay.
- **On from the Graphics page.** The overlay switch sits next to the clock limits. *Customize* picks what it shows, where it sits and how it looks: text size, thickness, color and opacity, background color and opacity, and rounded corners, with a live preview.
- **A hotkey.** Press End, or a key or combination of your choice, to show or hide the overlay, also in the middle of a game.
- **Health at a glance.** New health cards on the Overview, Graphics and Processor pages rate the graphics card, processor, and memory and drives as Excellent, Good or Needs attention, and say why.

### In detail

- Frame rates come from Windows' own graphics events, the way PresentMon and the Xbox Game Bar measure them, so nothing is injected into games and anti-cheat isn't involved. They work in DirectX 9 to 12 games, and in Vulkan and OpenGL games when the graphics driver presents them through DirectX (NVIDIA's default).
- Eight positions (corners, top and bottom center, left and right middle), stacked lines or a single line, labels on or off, distance from the edge, warning colors for temperatures and load, and a text shadow.
- The overlay appears on the screen of the game you're playing, lets clicks through to the game and never takes focus. It shows over windowed and borderless games and most fullscreen ones; if a game in true exclusive fullscreen hides it, switch the game to borderless.
- The hotkey starts working once you've turned the overlay on for the first time, so End does nothing for people who don't use it. The key still reaches the game.
- Health looks at the last minute, so a brief spike doesn't change it: temperatures against your alert levels, clock slowdowns from heat or power problems, hot spot and memory temperatures, fans that stop while warm, memory and disk space, and drive wear.
- The Overview's *System health* card can be moved, resized or hidden like the other cards.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.2.7] - 2026-10-13

Arrange the Overview your way: move and resize its cards right on the dashboard.

### Highlights

- **Drag cards into place.** Drag any card or panel on the Overview to move it. The others make room as you go, and it snaps into the nearest spot when you let go.
- **Resize cards.** Drag a card's bottom-right corner to make it wider or taller, one grid step at a time. Make a chart full width, a summary card twice as wide or the storage list taller.
- **A scroll bar you can grab.** The page scroll bar is wider and sits clear of the window's edge, so you no longer get the resize arrow. It widens further when you point at it and slims down again when you use the mouse wheel.
- **Hide the PC picture.** A new switch in *Customize* shows or hides the PC picture in the header. It's on by default.

### In detail

- Summary cards and panels now share one grid, so you can mix them: put the CPU temperature card next to the temperatures chart, for example. The header with your PC stays at the top.
- Right-click a card to make it wider, narrower, taller or shorter, reset its size or hide it.
- Esc cancels a move or resize. Hold a card near the top or bottom of the page to scroll while you drag.
- In a narrower window the grid has 4, 2 or 1 columns and wide cards fit the width; your sizes come back when the window is wide again.
- *Customize › Reset layout* now resets sizes too. With the picture hidden, its lighting colors are greyed out.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.2.6] - 2026-10-13

Customizing the Overview now happens right on the Overview.

### Highlights

- **Customize in place.** *Customize* opens a card over the Overview instead of taking you to Settings. Pick the PC's lighting, show, hide and reorder cards, and watch the dashboard change behind it.
- **Lighting moved into Customize.** The glow colors (blue, purple, red, green, rainbow or your accent) now sit in the *PC lighting* section of the Customize card, so the header is cleaner.

### In detail

- Close the card with its X, *Done*, Esc or a click outside it. Every change is saved as you make it.
- *Reset layout* brings back every card and panel in the default order.
- The *Dashboard* section in Settings is gone; everything it had is in the Customize card.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.2.5] - 2026-10-13

The PC on the Overview gets a premium new look: pick its glow color and watch its fans turn with yours.

### Highlights

- **A new PC picture.** The Overview header now shows a rendered PC with glass, mesh and lit fans, with your graphics card's model on the card and your CPU temperature on the pump screen.
- **Pick the glow.** Use the dots next to the PC to light it blue, purple, red or green, cycle through a rainbow, or match your accent color.
- **Fans that follow yours.** The PC's fans turn with your real fan speeds: the top fans follow your CPU fan, the bottom ones your case fans.

### In detail

- The fans speed up and slow down with the readings, blur as they go faster and stop when your fans stop. Hover the PC to see which readings they follow.
- Fan speeds come from the motherboard and need PawnIO. Without them, the fans turn at an idle pace.
- The fans only turn while the Overview is on screen and stand still with *Reduce motion* on, so Coreloom stays light in the background.

### Good to know

- A picture of your own build (`pc.png` in `%AppData%\Coreloom`) still replaces the render. It's shown as it is, without the color picker or turning fans.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.2.0] - 2026-10-13

Updating Coreloom now takes one click, and portable copies can update themselves too.

### Highlights

- **One-click updates.** When a new version is out, click *Install update* in *Settings › Updates* or the tray menu and Coreloom does the rest.
- **Portable copies update themselves.** Copies from the portable zip now update in place and keep their settings in the `Data` folder.

### In detail

- *Install update* downloads the new version, checks it against the release's SHA-256 checksums, closes Coreloom, installs the new version over the old one and opens it again. No more trips to GitHub.
- Automatic updates now work the same way for installed and portable copies: they download in the background and install the next time Coreloom starts or while your PC is idle.
- If an update can't replace a file, every change is undone and the previous version opens again.

### Good to know

- **Installed copies of 1.1.0** pick up this update on their own, or right away with *Check for updates*.
- **Portable copies of 1.1.0 or earlier need one last update by hand.** Replace the folder's files with the new portable zip below, keeping the `Data` folder. After that, *Install update* works for them too.
- Portable copies unpack updates into a hidden `.coreloom-update` folder next to `Coreloom.exe`, so keep yours in a folder you can write to.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report.

## [1.1.0] - 2026-10-13

Coreloom now keeps itself up to date, and the Overview opens with your PC and its specs at a glance.

### Added
- **Automatic updates.** Coreloom downloads new versions in the background, checks them against the release's SHA-256 checksums and installs them the next time it starts, while your PC is idle, or right away with *Restart to update*. You can turn this off in *Settings › Updates*.
- **Your PC at a glance.** The Overview opens with a header for this PC: the motherboard name, the graphics card and the key specs (processor, cores, memory, storage, graphics memory, driver, Windows and BIOS), next to a drawing of the build that follows your hardware (memory sticks, graphics card size and model) and your accent color, with the CPU temperature on the pump screen. You can show a render or photo of your own build instead: save it as `pc.png` in `%AppData%\Coreloom`.
- **What's new.** Every update comes with a short summary of the release: in *Settings › Updates*, in the notification, and in a banner after Coreloom has updated.
- **Update badge.** The sidebar, the *Updates* section in Settings and the tray menu show when a new version is available, downloading or ready to install.
- **Redesigned Settings › Updates** with *Check for updates*, download progress, *Restart to update*, *Skip this version* and the update preferences in one place.

### Security
- **Safer installs.** A downloaded installer only runs if its SHA-256 matches a hash that only administrators can change, it stays locked from that check until it starts, and downloads never write through links placed in the updates folder.

### Changed
- **Tidier Graphics page.** Specifications now sit next to the VRAM chart at the same height as the charts and scroll inside the card when the list is long.
- **Sensors in two columns.** Long sensor lists on the Graphics and Processor pages are split into two balanced columns instead of one long card, and cards fit their content instead of stretching to their neighbour.
- After a background update, Coreloom returns to the notification area and says it was updated. If an update can't finish, the installer rolls back and starts the previous version again, and Coreloom stops retrying that version on its own.
- Portable copies are told about new versions and link to the release page; they're never changed in place.
- Coreloom's own CPU use is no longer shown under Settings in the sidebar; it's in *Settings › Diagnostics*.

### Fixed
- The release workflow adds its installer, portable zip and checksums to a release that already exists (for example one created on GitHub's website) instead of failing, and can be re-run for an existing tag from the Actions tab.

## [1.0.0] - 2026-10-13

**The first release of Coreloom**: a native Windows 11 hardware monitor with a calm, modern dashboard for your GPU, CPU, memory, storage and network.

Coreloom only *reads* sensors. It never changes clocks, voltages, fan curves or firmware, never installs drivers or services, and never sends your data anywhere.

### Highlights

- **Overview dashboard.** Six live cards (GPU utilization, GPU temperature, CPU utilization, CPU temperature, RAM and GPU power), each with a radial gauge, a sparkline, threshold colors and min/max/avg. Below them sit large charts and memory, storage and network panels. Hide and reorder the cards; your layout is saved.
- **Detail pages** for the GPU, CPU, memory, storage and network:
  - GPU clocks, VRAM, power and power limit, fans, hot spot and memory junction temperatures, clock-limit reasons and video engine load, with multi-GPU selection;
  - per-thread CPU graphs, a per-core table and top processes;
  - installed memory modules;
  - per-disk activity, temperature and volumes;
  - per-adapter network traffic.
- **Performance History.** Compare up to six metrics on stacked, time-aligned charts with synchronized hover. Pick a 60 s, 5 min, 15 min or 1 h window and export to CSV.
- **Honest data.** Every value is labelled *measured* or *derived* and names its source (NVML, Windows performance counters or LibreHardwareMonitor). Missing sensors tell you why they're missing. Nothing is estimated or faked.
- **Smooth, sharp interface.** Inter and JetBrains Mono typography, animation that keeps up with your display's refresh rate (up to 240 Hz), and charts that never hide a peak. Dark and light themes with a custom accent color, Mica, Snap Layouts, a collapsible sidebar and a reduced-motion mode.
- **Startup splash** that fades into the dashboard the moment it's ready.
- **Alerts.** Per-metric rules with a sustain time, hysteresis and a cooldown, delivered as Windows notifications.
- **Tray and startup.** A tray icon with a live tooltip, minimize or close to tray, single instance, and *Start with Windows*.
- **In-app updates** from GitHub Releases. Downloads resume if interrupted and are SHA-256 verified before anything runs. You can skip a version or opt in to pre-releases.
- **Light on your system.** Sensors are polled on their own thread (every second by default, adjustable), nothing is drawn while Coreloom is minimized, and its own CPU and memory use is shown in the sidebar.
- **CoreloomDiag**, a command-line companion that writes a Markdown report of your hardware, every sensor and its source, and Coreloom's own overhead.

### Hardware support

- **NVIDIA GPUs** through NVML, which comes with the NVIDIA driver.
- **AMD and Intel GPUs** through LibreHardwareMonitor.
- **CPU temperatures, package power and motherboard sensors** need the free, open-source [PawnIO](https://pawnio.eu) driver. Coreloom never installs it for you: install it yourself, then restart Coreloom. Everything else works without it, and the affected cards explain what's missing.

### Requirements

- Windows 11 x64, version 23H2 or later.
- Nothing else. The installer and the portable build include the .NET runtime.

### Good to know

- **Coreloom runs as administrator** so it can read the sensor driver. Windows asks for approval when you start it by hand; with *Start with Windows* on, it starts at sign-in without a prompt. It still only reads sensors.
- **Windows SmartScreen may warn you on first run** ("Windows protected your PC") because this release isn't code-signed yet. Choose *More info* → *Run anyway*, and compare the file with `SHA256SUMS.txt` if you'd like to confirm it's genuine.
- **No telemetry.** The only network request Coreloom makes is the optional update check to GitHub.
- **Vendor logos aren't bundled**, since they're trademarks. The CPU and GPU names show a text badge, or the official logo if you add the file yourself (see `assets/vendors/README.md`).
- Alert thresholds are reminders, not safety limits. Modern CPUs and GPUs protect themselves by throttling.

### Feedback

Found a bug or a sensor that reads wrong? [Open an issue](https://github.com/jerryubah/Coreloom/issues) and attach a CoreloomDiag report. It's the fastest way to get it fixed:

```powershell
CoreloomDiag.exe --samples 30 --out coreloom-report.md
```
