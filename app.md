# Coreloom 1.9.6 on macOS 15.8.3 (x64): a run

- Running after 80 s and 12 pages:
```
  PID    RSS      VSZ  %CPU ELAPSED COMMAND
 6681 275752 37644900  13.8   01:20 /Applications/Coreloom.app/Contents/MacOS/Coreloom
```
- Other Coreloom processes left (the page launches must hand over and quit): 0
- Quit cleanly on SIGTERM

## Connect
- `GET /api/info`: `{"app":"Coreloom","version":"1.9.6","platform":"macos","name":"sat12-jr307-72bb77ec-ef76-4a66-a564-12e2943d47b6-722F907F8900","pc":"RWKR2PcRjTbPHL37GKOUTw","pairing":{"link":false,"code":false,"paused":false}}`
- `GET /`: 200
- `GET /app.js`: 200
- `GET /app.css`: 200
- `GET /connect.js`: 200
- `GET /gauge.js`: 200
- `GET /chart.js`: 200
- `GET /vendor/crypto.js`: 200
- `GET /manifest.webmanifest`: 200
- `GET /icons/apple-touch-icon.png`: 200
- `GET /fonts/Inter-SemiBold.woff2`: 200
- Another host name (`Host: evil.example.com`): 421
- From this Mac's network address 192.168.64.3: 200 (answered only when the address is a private one)
- Menu bar readings: cpu, memory, network shown (log)
- With Settings › Connect showing: `{"app":"Coreloom","version":"1.9.6","platform":"macos","name":"sat12-jr307-72bb77ec-ef76-4a66-a564-12e2943d47b6-722F907F8900","pc":"RWKR2PcRjTbPHL37GKOUTw","pairing":{"link":true,"code":true,"paused":false}}`
- Quit cleanly on SIGTERM with Connect on

## Backgrounds
- Image (aurora): 2026-12-12 16:23:27.792 INF [Appearance] Background: Image aurora drawn at 1360×880 (frost 340×220) in 449 ms.
- SeeThrough: 2026-12-12 16:23:36.321 INF [Appearance] Background: See-through.

## Readings window
- Shown (log); picture: 95-readings-window.png

## Log (errors and warnings)
```
```

## Log (first 60 lines)
```
2026-12-12 16:21:46.042 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 6681; Apple silicon: False; virtual machine: True).
2026-12-12 16:21:46.433 INF [App] First launch: Mac defaults applied.
2026-12-12 16:21:49.182 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:21:49.283 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-12 16:21:50.193 INF [Telemetry] Coreloom process: Running in 3 ms
2026-12-12 16:21:50.193 INF [Telemetry] Mac sensors: Running in 152 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:21:50.193 INF [Telemetry] macOS processor counters: Running in 137 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:21:50.193 INF [Telemetry] macOS memory: Running in 92 ms — 14 GB physical memory
2026-12-12 16:21:50.193 INF [Telemetry] macOS storage: Running in 166 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:21:50.193 INF [Telemetry] macOS network: Running in 52 ms — 1 interface(s), primary en0
2026-12-12 16:21:50.193 INF [Telemetry] macOS graphics drivers: Running in 5 ms — Apple Paravirtualized Graphics Device
2026-12-12 16:21:58.621 INF [Appearance] Background: Gradient coreloom drawn at 1360×880 (frost 340×220) in 98 ms.
2026-12-12 16:22:00.483 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-12 16:22:06.653 INF [Gaming] Found 0 installed games in 256 ms.
2026-12-12 16:23:06.876 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 8411; Apple silicon: False; virtual machine: True).
2026-12-12 16:23:09.534 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:23:09.587 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:23:09.746 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:23:09.753 INF [Telemetry] Coreloom process: Running in 2 ms
2026-12-12 16:23:09.831 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-12 16:23:10.600 INF [Appearance] Background: Gradient coreloom drawn at 1360×880 (frost 340×220) in 70 ms.
2026-12-12 16:23:10.753 INF [Telemetry] Mac sensors: Running in 143 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:10.753 INF [Telemetry] macOS processor counters: Running in 126 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:10.753 INF [Telemetry] macOS memory: Running in 80 ms — 14 GB physical memory
2026-12-12 16:23:10.753 INF [Telemetry] macOS storage: Running in 148 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:23:10.753 INF [Telemetry] macOS network: Running in 25 ms — 1 interface(s), primary en0
2026-12-12 16:23:10.753 INF [Telemetry] macOS graphics drivers: Running in 25 ms — Apple Paravirtualized Graphics Device
2026-12-12 16:23:10.815 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-12 16:23:12.496 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-12 16:23:24.072 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 8942; Apple silicon: False; virtual machine: True).
2026-12-12 16:23:26.379 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:23:26.436 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:23:26.592 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:23:26.599 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-12 16:23:26.679 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-12 16:23:27.617 INF [Telemetry] Mac sensors: Running in 143 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:27.617 INF [Telemetry] macOS processor counters: Running in 127 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:27.617 INF [Telemetry] macOS memory: Running in 127 ms — 14 GB physical memory
2026-12-12 16:23:27.617 INF [Telemetry] macOS storage: Running in 149 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:23:27.617 INF [Telemetry] macOS network: Running in 21 ms — 1 interface(s), primary en0
2026-12-12 16:23:27.617 INF [Telemetry] macOS graphics drivers: Running in 7 ms — Apple Paravirtualized Graphics Device
2026-12-12 16:23:27.697 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-12 16:23:27.792 INF [Appearance] Background: Image aurora drawn at 1360×880 (frost 340×220) in 449 ms.
2026-12-12 16:23:32.825 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 9111; Apple silicon: False; virtual machine: True).
2026-12-12 16:23:35.304 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:23:35.364 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:23:35.546 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:23:35.552 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-12 16:23:35.634 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-12 16:23:36.321 INF [Appearance] Background: See-through.
2026-12-12 16:23:36.554 INF [Telemetry] Mac sensors: Running in 141 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:36.554 INF [Telemetry] macOS processor counters: Running in 126 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-12 16:23:36.554 INF [Telemetry] macOS memory: Running in 82 ms — 14 GB physical memory
2026-12-12 16:23:36.554 INF [Telemetry] macOS storage: Running in 169 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:23:36.554 INF [Telemetry] macOS network: Running in 23 ms — 1 interface(s), primary en0
2026-12-12 16:23:36.554 INF [Telemetry] macOS graphics drivers: Running in 25 ms — Apple Paravirtualized Graphics Device
2026-12-12 16:23:36.613 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-12 16:23:38.279 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-12 16:23:46.128 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 9457; Apple silicon: False; virtual machine: True).
2026-12-12 16:23:48.328 INF [Connect] Listening on port 47101 (20 app files).
```
