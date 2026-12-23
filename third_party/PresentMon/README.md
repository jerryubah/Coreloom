# Intel PresentMon (console application)

`PresentMon.exe` is Intel's PresentMon 2.6.0 console application, unchanged:

- Source and license: https://github.com/GameTechDev/PresentMon (MIT, `LICENSE.txt` here)
- Download: https://github.com/GameTechDev/PresentMon/releases/download/v2.6.0/PresentMon-2.6.0-x64.exe
- SHA-256: `b2a706bc6ad475749e3b7e3409263aa1e6906d45bdcf993f6dbc0f660188f1af`
- Signed by Intel Corporation (Authenticode); statically linked (it imports only kernel32.dll).

Coreloom (Windows) ships it as `PresentMon\PresentMon.exe` next to the app and runs it only while the in-game overlay
shows *Input latency*, or the real frame rate of a game that ships FSR or XeSS frame generation (or on an AMD card, for
Fluid Motion Frames), for the game in front only, with GPU tracking off:

```
PresentMon.exe --process_id <game> --output_stdout --no_console_stats --no_track_gpu
               --track_frame_type --track_pc_latency --session_name Coreloom-PresentMon
               --stop_existing_session --terminate_on_proc_exit
```

On a PC whose graphics kernel sends no display events (seen on virtual machines without a graphics card) PresentMon
writes no rows at all in that mode; when none come within 4 s while Coreloom's own frame counter sees the game draw,
Coreloom starts it again with `--no_track_display` for the rest of its run (the frames as presented, without the time
on screen, PC Latency or input-to-photon latency).

Coreloom reads its CSV rows (`PresentMonCsv`, `FrameInsightTracker` in Coreloom.Core). It is kept in the repository
rather than downloaded at build time because PresentMon's older release downloads have been withdrawn before.
