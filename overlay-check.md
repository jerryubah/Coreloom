# In-game overlay check (1.9.6)

Windows 10.0.26100.0, 4 logical processors, elevated: True. The game is tools/Coreloom.FrameProbe: Direct3D 11 on WARP (this machine has no graphics card), a flip-model swap chain.

## What counting frames costs the game

The game presents as fast as it can for 6 s, 3 rounds of each, taken in turn: no frame counter; the 1.9.4 session (DXGI and Direct3D 9 asked for every keyword); the 1.9.5 session (Coreloom's own EtwFrameRateSource: present events only, keyword and event-id filter). The game counts its own frames.

| Frame counter | Game FPS (median) | Each round | Change | Events delivered per second | Of them presents |
|---|---|---|---|---|---|
| none | 6441.5 | 6447, 6442, 6076 | — | — | — |
| 1.9.4 | 6263.8 | 6446, 6264, 5858 | -2.8 % | 25164 | 6249 |
| 1.9.5 | 6246.5 | 6493, 6247, 5986 | -3.0 % | 6082 | 6082 |

## PresentMon by itself

- The game: process 6372, 2× frame generation markers, vsync.
- Coreloom's command line: ran 8 s, 0 bytes on standard output (0 NUL), 0 lines, 0 frames Coreloom could read.
- Coreloom's command line with --no_track_display: ran 8 s, 77326 bytes on standard output (0 NUL), 441 lines, 440 frames Coreloom could read.
  - first line: `Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,FrameType,TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsInPresentAPI,MsRenderPresentLatency,CPUStartTimeInMs,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAllInputToPhotonLatency,MsClickToPhotonLatency`
  - a frame: `Coreloom.FrameProbe.exe,6372,0x2A392E3F4F0,DXGI,1,0,Application,102.0373,31.6503,15.79770000000000,15.75860000000000,0.00000000000000,NA,101.9825,15.8134,0.0548,15.7586,NA,NA`
- only the game and standard output: ran 8 s, 0 bytes on standard output (0 NUL), 0 lines, 0 frames Coreloom could read.

## Drawn inside the game (1.9.6)

- The overlay DLL next to the app: 128 KB.
- The probe, copied as a game: `C:\Users\runneradmin\AppData\Local\Temp\coreloom-check\steamapps\common\Frame Probe\Coreloom.FrameProbe.exe`.
- **Direct3D 11**, after 11 s: drawn inside **True**; the DLL reports state 2 (2 = drawing), Direct3D 11, 960×540, 311 frames drawn, error 0x00000000; overlay line **48  21 ms lag**; on the Gaming page: "Drawing inside Coreloom.FrameProbe.exe: no window over it, so it costs no frames.".
  - The game: 51.7 FPS, 1339 presents; picture overlay-inside-d3d11.png.
- **Direct3D 12**, after 10 s: drawn inside **True**; the DLL reports state 2 (2 = drawing), Direct3D 12, 960×540, 384 frames drawn, error 0x00000000; overlay line **59  0 ms lag**; on the Gaming page: "Drawing inside Coreloom.FrameProbe.exe: no window over it, so it costs no frames.".
  - The game: 59.0 FPS, 1526 presents; picture overlay-inside-d3d12.png.

What each way costs the game (Direct3D 11, presenting as fast as it can, 7 s a round, 3 rounds in turn):

| The overlay | Game FPS (median) | Each round | Change | Time it adds to each frame |
|---|---|---|---|---|
| no overlay | 6409.6 | 6436, 6410, 6386 | — | — |
| its window over the game | 5964.2 | 5932, 5964, 5978 | -6.9 % | 12 µs |
| drawn inside the game | 4844.4 | 4840, 4918, 4844 | -24.4 % | 50 µs |

Drawn inside in each "inside" round: True, True, True. This machine draws with WARP (the processor), in a 960×540 window, so Windows composes the game either way: the frames a window costs on a real graphics card (it stops the game being shown directly) can't happen here. Drawn inside, the processor also draws the overlay's pixels into every frame here, which a graphics card does in a few microseconds; the time per frame is what matters (at 120 FPS a frame has 8,333 µs).

## The overlay over a game with 2× frame generation that keeps itself on top

- Hotkey listens with: **raw input**; PresentMon: found next to the app
- The game (process 2388) in front; Windows' notification state: 6 (3 would be exclusive fullscreen, when the overlay steps aside).
- After 12 s: overlay FPS line **56  17.7 ms  19 ms lag**; PresentMon following process 2388, without display tracking (no display events here).
- PresentMon's sums: shown 56.4 FPS, rendered 28.2 FPS (ReflexMarkers), frame generation 2×, PC latency none, input to photon 18.5 ms.
- After 12 clicks and key presses: overlay FPS line **55  18.1 ms  19 ms lag**; input to photon 19.1 ms, PC latency none.
- End pressed in the game: overlay off **True**, pressed again: on **True**.
- The game put its window back on top 5 times in 40 s (it checks every 100 ms); the overlay claimed the top **4** times and stayed under it 71 times (1.9.4 claimed it at every half-second check it found itself covered). The game measured 53.1 FPS.
- A game making a test present before every frame, after 11 s: overlay FPS line **51  19.5 ms  20 ms lag**; the game measured 53.1 FPS and made 737 test presents. Since it started (all programs): 2170 present calls, 1434 counted as frames, 736 test presents left out, 0 presents inside other presents left out in this session; present stops seen.
- Input latency turned off: PresentMon processes left 0; its trace session gone.

## The log during the overlay check

```
2026-12-12 20:49:59.870 INF [Overlay] Overlay hotkey listening (raw input).
2026-12-12 20:49:59.872 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:49:59.899 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:49:59.905 INF [Overlay] Overlay shown.
2026-12-12 20:50:00.434 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 7 frames from 7 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:50:00.930 INF [PresentMon] PresentMon started for process 8876.
2026-12-12 20:50:02.469 INF [PresentMon] PresentMon started for process 3236.
2026-12-12 20:50:04.542 INF [Overlay] Overlay DLL loaded into Coreloom.FrameProbe.exe (process 3236) with a window hook.
2026-12-12 20:50:05.493 INF [Overlay] Overlay drawn inside Coreloom.FrameProbe.exe (Direct3D 11, 960x540); its window is hidden, so nothing sits over the game.
2026-12-12 20:50:06.499 INF [PresentMon] PresentMon wrote no frames in 4 s while the game was drawing: this PC sends no display events, so it now runs without display tracking.
2026-12-12 20:50:06.509 INF [PresentMon] PresentMon started for process 3236 (without display tracking).
2026-12-12 20:50:15.560 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 53.3 (18.8 ms), main swap chain. Since the last line, all programs: 1402 frames from 1402 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:50:29.668 INF [PresentMon] PresentMon started for process 6640 (without display tracking).
2026-12-12 20:50:30.684 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 50.3 (19.9 ms), main swap chain. Since the last line, all programs: 1503 frames from 1503 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:50:31.748 INF [Overlay] Overlay DLL loaded into Coreloom.FrameProbe.exe (process 6640) with a window hook.
2026-12-12 20:50:45.754 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 60.8 (16.5 ms), main swap chain. Since the last line, all programs: 1748 frames from 1748 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:50:55.947 INF [Overlay] Frame-rate tracing stopped (5783 frames from 5783 present calls; 0 test presents and 0 presents inside other presents left out).
2026-12-12 20:50:55.954 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:50:55.954 INF [Overlay] Overlay hidden.
2026-12-12 20:51:03.811 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:51:03.812 INF [Overlay] Overlay shown.
2026-12-12 20:51:03.814 INF [PresentMon] PresentMon started for process 8876 (without display tracking).
2026-12-12 20:51:03.824 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:51:04.313 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 9 frames from 9 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:51:06.341 INF [PresentMon] PresentMon started for process 5976 (without display tracking).
2026-12-12 20:51:11.705 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:51:13.398 INF [PresentMon] PresentMon started for process 1336 (without display tracking).
2026-12-12 20:51:15.462 INF [Overlay] Overlay DLL loaded into Coreloom.FrameProbe.exe (process 1336) with a window hook.
2026-12-12 20:51:19.415 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 76213 frames from 76213 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:51:19.452 INF [Overlay] Frame-rate tracing stopped (76224 frames from 76224 present calls; 0 test presents and 0 presents inside other presents left out).
2026-12-12 20:51:19.459 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:51:19.459 INF [Overlay] Overlay hidden.
2026-12-12 20:51:27.357 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:51:27.358 INF [Overlay] Overlay shown.
2026-12-12 20:51:27.360 INF [PresentMon] PresentMon started for process 8876 (without display tracking).
2026-12-12 20:51:27.369 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:51:29.421 INF [PresentMon] PresentMon started for process 1492 (without display tracking).
2026-12-12 20:51:34.466 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 6008.2 (0.2 ms), main swap chain. Since the last line, all programs: 39049 frames from 39049 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:51:35.235 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:51:37.019 INF [PresentMon] PresentMon started for process 7112 (without display tracking).
2026-12-12 20:51:39.097 INF [Overlay] Overlay DLL loaded into Coreloom.FrameProbe.exe (process 7112) with a window hook.
2026-12-12 20:51:42.971 INF [Overlay] Frame-rate tracing stopped (76728 frames from 76728 present calls; 0 test presents and 0 presents inside other presents left out).
2026-12-12 20:51:42.977 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:51:50.822 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:51:50.823 INF [Overlay] Overlay shown.
2026-12-12 20:51:50.831 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:51:51.325 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 6 frames from 6 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:51:53.329 INF [PresentMon] PresentMon started for process 1296 (without display tracking).
2026-12-12 20:51:58.749 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:52:00.415 INF [PresentMon] PresentMon started for process 5528 (without display tracking).
2026-12-12 20:52:02.521 INF [Overlay] Overlay DLL loaded into Coreloom.FrameProbe.exe (process 5528) with a window hook.
2026-12-12 20:52:06.515 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 76673 frames from 76673 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:52:06.524 INF [Overlay] Frame-rate tracing stopped (76679 frames from 76679 present calls; 0 test presents and 0 presents inside other presents left out).
2026-12-12 20:52:06.530 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:52:06.540 INF [Overlay] Overlay hotkey listening (raw input).
2026-12-12 20:52:06.540 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:52:06.554 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:52:06.558 INF [Overlay] Overlay shown.
2026-12-12 20:52:07.052 INF [Overlay] FPS in WindowsTerminal.exe: 1.0 (1000.0 ms), main swap chain. Since the last line, all programs: 8 frames from 8 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:52:09.053 INF [PresentMon] PresentMon started for process 2388.
2026-12-12 20:52:09.054 INF [Overlay] Overlay stays under Coreloom.FrameProbe.exe: it keeps putting itself on top, and taking turns with it would disturb the game.
2026-12-12 20:52:13.090 INF [PresentMon] PresentMon wrote no frames in 4 s while the game was drawing: this PC sends no display events, so it now runs without display tracking.
2026-12-12 20:52:13.099 INF [PresentMon] PresentMon started for process 2388 (without display tracking).
2026-12-12 20:52:22.147 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 51.4 (19.5 ms), main swap chain. Since the last line, all programs: 1484 frames from 1484 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:52:27.028 INF [Overlay] Frame-rate tracing stopped (2005 frames from 2005 present calls; 0 test presents and 0 presents inside other presents left out).
2026-12-12 20:52:27.034 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:52:27.035 INF [Overlay] Overlay hidden.
2026-12-12 20:52:28.592 INF [Overlay] Frame-rate tracing started.
2026-12-12 20:52:28.594 INF [Overlay] Overlay shown.
2026-12-12 20:52:28.599 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-12 20:52:29.603 INF [PresentMon] PresentMon started for process 2388 (without display tracking).
2026-12-12 20:52:37.654 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 56.3 (17.8 ms), main swap chain. Since the last line, all programs: 917 frames from 917 present calls; 0 test presents and 0 presents inside other presents left out.
2026-12-12 20:52:49.256 INF [PresentMon] PresentMon started for process 5196 (without display tracking).
2026-12-12 20:52:52.752 INF [Overlay] FPS in Coreloom.FrameProbe.exe: 56.2 (17.8 ms), main swap chain. Since the last line, all programs: 1551 frames from 1818 present calls; 267 test presents and 0 presents inside other presents left out.
2026-12-12 20:53:01.879 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-12 20:53:03.981 INF [Overlay] Frame-rate tracing stopped (3395 frames from 4132 present calls; 737 test presents and 0 presents inside other presents left out).
(76 lines)
```

