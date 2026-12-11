# In-game overlay check (1.9.5)

Windows 10.0.26100.0, 4 logical processors, elevated: True. The game is tools/Coreloom.FrameProbe: Direct3D 11 on WARP (this machine has no graphics card), a flip-model swap chain.

## What counting frames costs the game

The game presents as fast as it can for 6 s, 3 rounds of each, taken in turn: no frame counter; the 1.9.4 session (DXGI and Direct3D 9 asked for every keyword); the 1.9.5 session (Coreloom's own EtwFrameRateSource: present events only, keyword and event-id filter). The game counts its own frames.

| Frame counter | Game FPS (median) | Each round | Change | Events delivered per second | Of them presents |
|---|---|---|---|---|---|
| none | 4729.8 | 4750, 4730, 4668 | — | — | — |
| 1.9.4 | 4759.5 | 4660, 4795, 4760 | +0.6 % | 18607 | 4607 |
| 1.9.5 | 4581.8 | 4675, 4582, 4567 | -3.1 % | 4542 | 4542 |

## PresentMon by itself

- The game: process 8828, 2× frame generation markers, vsync.
- Coreloom's command line: ran 8 s, 0 bytes on standard output (0 NUL), 0 lines, 0 frames Coreloom could read.
- Coreloom's command line with --no_track_display: ran 8 s, 71208 bytes on standard output (0 NUL), 406 lines, 405 frames Coreloom could read.
  - first line: `Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,FrameType,TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsInPresentAPI,MsRenderPresentLatency,CPUStartTimeInMs,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAllInputToPhotonLatency,MsClickToPhotonLatency`
  - a frame: `Coreloom.FrameProbe.exe,8828,0x19914D88C20,DXGI,1,0,Application,110.2398,NA,15.87650000000000,15.82400000000000,0.00000000000000,NA,110.2108,15.8530,0.0290,15.8240,NA,NA`
- only the game and standard output: ran 8 s, 0 bytes on standard output (0 NUL), 0 lines, 0 frames Coreloom could read.

## The overlay over a game with 2× frame generation that keeps itself on top

- Hotkey listens with: **raw input**; PresentMon: found next to the app
- The game (process 7732) in front; Windows' notification state: 6 (3 would be exclusive fullscreen, when the overlay steps aside).
- After 12 s: overlay FPS line **48  20.7 ms  25 real · 2× FG  20 ms lag**; PresentMon following process 7732, without display tracking (no display events here).
- PresentMon's sums: shown 49.4 FPS, rendered 24.9 FPS (ReflexMarkers), frame generation 2×, PC latency none, input to photon 19.7 ms.
- After 12 clicks and key presses: overlay FPS line **54  18.4 ms  27 real · 2× FG  19 ms lag**; input to photon 19.0 ms, PC latency none.
- End pressed in the game: overlay off **True**, pressed again: on **True**.
- The game put its window back on top 5 times in 40 s (it checks every 100 ms); the overlay claimed the top **4** times and stayed under it 71 times (1.9.4 claimed it at every half-second check it found itself covered). The game measured 51.8 FPS.
- A Reflex game without frame generation, after 11 s: overlay FPS line **54  18.4 ms  48 real  20 ms lag**; PresentMon: shown 48.4, rendered 47.9 (ReflexMarkers), frame generation not seen.
- Real FPS and input latency turned off: PresentMon processes left 0; its trace session gone.

## The log during the overlay check

```
2026-12-11 21:31:41.324 INF [Overlay] Overlay hotkey listening (raw input).
2026-12-11 21:31:41.325 INF [Overlay] Frame-rate tracing started.
2026-12-11 21:31:41.353 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-11 21:31:41.360 INF [Overlay] Overlay shown.
2026-12-11 21:31:42.375 INF [PresentMon] PresentMon started for process 804.
2026-12-11 21:31:43.913 INF [PresentMon] PresentMon started for process 7732.
2026-12-11 21:31:43.914 INF [Overlay] Overlay stays under Coreloom.FrameProbe.exe: it keeps putting itself on top, and taking turns with it would disturb the game.
2026-12-11 21:31:47.915 INF [PresentMon] PresentMon wrote no frames in 4 s while the game was drawing: this PC sends no display events, so it now runs without display tracking.
2026-12-11 21:31:47.924 INF [PresentMon] PresentMon started for process 7732 (without display tracking).
2026-12-11 21:32:01.912 INF [Overlay] Frame-rate tracing stopped (1939 frames seen).
2026-12-11 21:32:01.919 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-11 21:32:01.919 INF [Overlay] Overlay hidden.
2026-12-11 21:32:03.439 INF [Overlay] Frame-rate tracing started.
2026-12-11 21:32:03.441 INF [Overlay] Overlay shown.
2026-12-11 21:32:03.447 INF [Overlay] Frame-time graph drawing on its own thread (precise timer).
2026-12-11 21:32:04.462 INF [PresentMon] PresentMon started for process 7732 (without display tracking).
2026-12-11 21:32:24.136 INF [PresentMon] PresentMon started for process 7064 (without display tracking).
2026-12-11 21:32:36.756 INF [PresentMon] PresentMon stopped (no reading needs it).
2026-12-11 21:32:38.805 INF [Overlay] Frame-rate tracing stopped (3332 frames seen).
(19 lines)
```

