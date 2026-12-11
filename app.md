# Coreloom 1.9.5 on macOS 15.8.3 (x64): a run

- Running after 82 s and 12 pages:
```
  PID    RSS      VSZ  %CPU ELAPSED COMMAND
 6121 273740 37478408  17.7   01:22 /Applications/Coreloom.app/Contents/MacOS/Coreloom
```
- Other Coreloom processes left (the page launches must hand over and quit): 0
- Quit cleanly on SIGTERM

## Connect
- `GET /api/info`: `{"app":"Coreloom","version":"1.9.5","platform":"macos","name":"sjc20-cw759-b1fd5e90-dac0-423b-ab77-3af51ea6d7f7-FE3DB9E16994","pc":"1-HzbYecucEk7evUcVezlg","pairing":{"link":false,"code":false,"paused":false}}`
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
- From this Mac's network address 192.168.64.6: 200 (answered only when the address is a private one)
- Menu bar readings: cpu, memory, network shown (log)
- With Settings › Connect showing: `{"app":"Coreloom","version":"1.9.5","platform":"macos","name":"sjc20-cw759-b1fd5e90-dac0-423b-ab77-3af51ea6d7f7-FE3DB9E16994","pc":"1-HzbYecucEk7evUcVezlg","pairing":{"link":true,"code":true,"paused":false}}`
- Quit cleanly on SIGTERM with Connect on

## Backgrounds
- Image (aurora): 2026-12-11 21:30:26.155 INF [Appearance] Background: Image aurora drawn at 1360×880 (frost 340×220) in 488 ms.
- SeeThrough: 2026-12-11 21:30:34.285 INF [Appearance] Background: See-through.

## Readings window
- Shown (log); picture: 95-readings-window.png

## Log (errors and warnings)
```
```

## Log (first 60 lines)
```
2026-12-11 21:28:43.281 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 6121; Apple silicon: False; virtual machine: True).
2026-12-11 21:28:43.857 INF [App] First launch: Mac defaults applied.
2026-12-11 21:28:47.908 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:28:48.008 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-11 21:28:48.922 INF [Telemetry] Coreloom process: Running in 7 ms
2026-12-11 21:28:48.922 INF [Telemetry] Mac sensors: Running in 177 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:28:48.922 INF [Telemetry] macOS processor counters: Running in 154 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:28:48.922 INF [Telemetry] macOS memory: Running in 89 ms — 14 GB physical memory
2026-12-11 21:28:48.922 INF [Telemetry] macOS storage: Running in 311 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:28:48.922 INF [Telemetry] macOS network: Running in 191 ms — 1 interface(s), primary en0
2026-12-11 21:28:48.922 INF [Telemetry] macOS graphics drivers: Running in 8 ms — Apple Paravirtualized Graphics Device
2026-12-11 21:29:00.045 INF [Alerts] CPU temperature: CPU temperature is 97 °C — above your 97 °C threshold for 10 s.
2026-12-11 21:29:01.048 INF [Appearance] Background: Gradient coreloom drawn at 1360×880 (frost 340×220) in 226 ms.
2026-12-11 21:29:02.557 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-11 21:29:03.136 INF [Gaming] Found 0 installed games in 323 ms.
2026-12-11 21:30:04.516 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 7906; Apple silicon: False; virtual machine: True).
2026-12-11 21:30:07.706 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:30:07.769 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:30:07.951 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:30:07.959 INF [Telemetry] Coreloom process: Running in 3 ms
2026-12-11 21:30:08.049 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-11 21:30:08.859 INF [Appearance] Background: Gradient coreloom drawn at 1360×880 (frost 340×220) in 74 ms.
2026-12-11 21:30:08.959 INF [Telemetry] Mac sensors: Running in 163 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:08.959 INF [Telemetry] macOS processor counters: Running in 146 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:08.959 INF [Telemetry] macOS memory: Running in 93 ms — 14 GB physical memory
2026-12-11 21:30:08.959 INF [Telemetry] macOS storage: Running in 183 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:30:08.959 INF [Telemetry] macOS network: Running in 27 ms — 1 interface(s), primary en0
2026-12-11 21:30:08.959 INF [Telemetry] macOS graphics drivers: Running in 31 ms — Apple Paravirtualized Graphics Device
2026-12-11 21:30:09.024 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:30:10.754 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-11 21:30:21.953 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 8249; Apple silicon: False; virtual machine: True).
2026-12-11 21:30:24.519 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:30:24.585 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:30:24.786 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:30:24.797 INF [Telemetry] Coreloom process: Running in 3 ms
2026-12-11 21:30:24.880 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-11 21:30:25.798 INF [Telemetry] Mac sensors: Running in 154 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:25.798 INF [Telemetry] macOS processor counters: Running in 130 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:25.798 INF [Telemetry] macOS memory: Running in 132 ms — 14 GB physical memory
2026-12-11 21:30:25.798 INF [Telemetry] macOS storage: Running in 160 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:30:25.798 INF [Telemetry] macOS network: Running in 26 ms — 1 interface(s), primary en0
2026-12-11 21:30:25.798 INF [Telemetry] macOS graphics drivers: Running in 6 ms — Apple Paravirtualized Graphics Device
2026-12-11 21:30:25.900 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:30:26.155 INF [Appearance] Background: Image aurora drawn at 1360×880 (frost 340×220) in 488 ms.
2026-12-11 21:30:30.501 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 8526; Apple silicon: False; virtual machine: True).
2026-12-11 21:30:33.224 INF [Connect] Listening on port 47101 (20 app files).
2026-12-11 21:30:33.276 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-11 21:30:33.429 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-11 21:30:33.525 INF [Sensors] Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power).
2026-12-11 21:30:34.285 INF [Appearance] Background: See-through.
2026-12-11 21:30:34.436 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-11 21:30:34.436 INF [Telemetry] Mac sensors: Running in 145 ms — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:34.436 INF [Telemetry] macOS processor counters: Running in 62 ms — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)
2026-12-11 21:30:34.436 INF [Telemetry] macOS memory: Running in 61 ms — 14 GB physical memory
2026-12-11 21:30:34.436 INF [Telemetry] macOS storage: Running in 84 ms — 1 disk(s), 1 volume(s)
2026-12-11 21:30:34.436 INF [Telemetry] macOS network: Running in 29 ms — 1 interface(s), primary en0
2026-12-11 21:30:34.436 INF [Telemetry] macOS graphics drivers: Running in 4 ms — Apple Paravirtualized Graphics Device
2026-12-11 21:30:34.496 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-11 21:30:36.250 INF [Window] Title bar: glass 10,10 232×860; close 26,22 14×16; minimize 46,22 14×16; zoom 66,22 14×16; collapse (220,31) → AvnView; first page (126,121) → AvnView; range (1201,57) → AvnView; freeze (1315,57) → AvnView; glass top (126,14) → AvnView
2026-12-11 21:30:43.716 INF [App] Coreloom 1.9.5+28704c5a4887c7bad718f686f83ace0b58d7faa1 starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, X64, .NET 10.0.16, PID 8806; Apple silicon: False; virtual machine: True).
```
