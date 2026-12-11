# Coreloom 1.9.5 on macOS 15.8.3 (arm64): a run

- Running after 78 s and 12 pages:
```
  PID    RSS      VSZ  %CPU ELAPSED COMMAND
 4638 432096 413769104   7.7   01:18 /Applications/Coreloom.app/Contents/MacOS/Coreloom
```
- Other Coreloom processes left (the page launches must hand over and quit): 0
- Quit cleanly on SIGTERM

## Connect
- `GET /api/info`: `{"app":"Coreloom","version":"1.9.5","platform":"macos","name":"sjc20-cw712-1307742f-366c-4727-8430-e060db4d22a2-EAFAEF0B6BD6","pc":"z5khDizCejKJYFohFNR7Qg","pairing":{"link":false,"code":false,"paused":false}}`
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
- With Settings › Connect showing: `{"app":"Coreloom","version":"1.9.5","platform":"macos","name":"sjc20-cw712-1307742f-366c-4727-8430-e060db4d22a2-EAFAEF0B6BD6","pc":"z5khDizCejKJYFohFNR7Qg","pairing":{"link":true,"code":true,"paused":false}}`
- Quit cleanly on SIGTERM with Connect on

## Backgrounds
- Image (aurora): 2026-12-11 21:28:36.486 INF [Appearance] Background: Image aurora drawn at 943×634 (frost 236×159) in 153 ms.
- SeeThrough: 2026-12-11 21:28:44.211 INF [Appearance] Background: See-through.

## Readings window
- Shown (log); picture: 95-readings-window.png

## Log (errors and warnings)
```
```

## Log (first 60 lines)
```
2026-12-11 21:26:59.288 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 4638; Apple silicon: True; virtual machine: True).
2026-12-11 21:26:59.483 INF [App] First launch: Mac defaults applied.
2026-12-11 21:27:00.452 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:27:00.462 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-11 21:27:01.452 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-11 21:27:01.452 INF [Telemetry] Mac sensors: Running in 16 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-11 21:27:01.452 INF [Telemetry] macOS processor counters: Running in 12 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-11 21:27:01.452 INF [Telemetry] macOS memory: Running in 7 ms — 7 GB physical memory
2026-12-11 21:27:01.452 INF [Telemetry] macOS storage: Running in 40 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:27:01.452 INF [Telemetry] macOS network: Running in 58 ms — 2 interface(s), primary en0
2026-12-11 21:27:01.452 INF [Telemetry] macOS graphics drivers: Running in 2 ms — Apple Paravirtual GPU
2026-12-11 21:27:06.345 INF [Appearance] Background: Gradient coreloom drawn at 943×631 (frost 236×158) in 51 ms.
2026-12-11 21:27:08.258 INF [Window] Title bar: glass 10,10 76×611; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-11 21:27:19.935 INF [Gaming] Found 0 installed games in 484 ms.
2026-12-11 21:28:17.384 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6254; Apple silicon: True; virtual machine: True).
2026-12-11 21:28:18.078 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:28:18.100 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:28:18.198 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:28:18.205 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-11 21:28:18.218 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-11 21:28:18.991 INF [Appearance] Background: Gradient coreloom drawn at 943×634 (frost 236×159) in 20 ms.
2026-12-11 21:28:19.206 INF [Telemetry] Mac sensors: Running in 25 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:19.206 INF [Telemetry] macOS processor counters: Running in 18 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:19.206 INF [Telemetry] macOS memory: Running in 14 ms — 7 GB physical memory
2026-12-11 21:28:19.206 INF [Telemetry] macOS storage: Running in 17 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:28:19.206 INF [Telemetry] macOS network: Running in 20 ms — 2 interface(s), primary en0
2026-12-11 21:28:19.206 INF [Telemetry] macOS graphics drivers: Running in 4 ms — Apple Paravirtual GPU
2026-12-11 21:28:19.213 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:28:20.935 INF [Window] Title bar: glass 10,10 76×614; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-11 21:28:33.751 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6536; Apple silicon: True; virtual machine: True).
2026-12-11 21:28:34.818 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:28:34.861 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:28:35.048 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:28:35.063 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-11 21:28:36.041 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-11 21:28:36.041 INF [Telemetry] Mac sensors: Running in 17 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:36.041 INF [Telemetry] macOS processor counters: Running in 16 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:36.041 INF [Telemetry] macOS memory: Running in 15 ms — 7 GB physical memory
2026-12-11 21:28:36.041 INF [Telemetry] macOS storage: Running in 31 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:28:36.041 INF [Telemetry] macOS network: Running in 31 ms — 2 interface(s), primary en0
2026-12-11 21:28:36.041 INF [Telemetry] macOS graphics drivers: Running in 3 ms — Apple Paravirtual GPU
2026-12-11 21:28:36.244 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:28:36.486 INF [Appearance] Background: Image aurora drawn at 943×634 (frost 236×159) in 153 ms.
2026-12-11 21:28:38.313 INF [Window] Title bar: glass 10,10 76×614; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-11 21:28:41.865 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6783; Apple silicon: True; virtual machine: True).
2026-12-11 21:28:42.795 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:28:42.833 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:28:42.998 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:28:43.024 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-11 21:28:44.002 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-11 21:28:44.002 INF [Telemetry] Mac sensors: Running in 29 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:44.002 INF [Telemetry] macOS processor counters: Running in 25 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-11 21:28:44.002 INF [Telemetry] macOS memory: Running in 20 ms — 7 GB physical memory
2026-12-11 21:28:44.002 INF [Telemetry] macOS storage: Running in 43 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:28:44.002 INF [Telemetry] macOS network: Running in 42 ms — 2 interface(s), primary en0
2026-12-11 21:28:44.002 INF [Telemetry] macOS graphics drivers: Running in 5 ms — Apple Paravirtual GPU
2026-12-11 21:28:44.112 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:28:44.211 INF [Appearance] Background: See-through.
2026-12-11 21:28:46.176 INF [Window] Title bar: glass 10,10 76×614; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-11 21:28:54.350 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 7125; Apple silicon: True; virtual machine: True).
```
