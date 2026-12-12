# Coreloom 1.9.6 on macOS 15.8.3 (arm64): a run

- Running after 80 s and 12 pages:
```
  PID    RSS      VSZ  %CPU ELAPSED COMMAND
 4823 437696 413775376  10.9   01:19 /Applications/Coreloom.app/Contents/MacOS/Coreloom
```
- Other Coreloom processes left (the page launches must hand over and quit): 0
- Quit cleanly on SIGTERM

## Connect
- `GET /api/info`: `{"app":"Coreloom","version":"1.9.6","platform":"macos","name":"sjc22-bt146-09e2e735-dff9-4575-8c39-5f7df1b181d8-3623EDA75D77","pc":"m7BNg4C5w9I6g_xGjgCQMQ","pairing":{"link":false,"code":false,"paused":false}}`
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
- With Settings › Connect showing: `{"app":"Coreloom","version":"1.9.6","platform":"macos","name":"sjc22-bt146-09e2e735-dff9-4575-8c39-5f7df1b181d8-3623EDA75D77","pc":"m7BNg4C5w9I6g_xGjgCQMQ","pairing":{"link":true,"code":true,"paused":false}}`
- Quit cleanly on SIGTERM with Connect on

## Backgrounds
- Image (aurora): 2026-12-12 16:20:53.212 INF [Appearance] Background: Image aurora drawn at 943×634 (frost 236×159) in 161 ms.
- SeeThrough: 2026-12-12 16:21:01.241 INF [Appearance] Background: See-through.

## Readings window
- Shown (log); picture: 95-readings-window.png

## Log (errors and warnings)
```
2026-12-12 16:19:37.544 WRN [Updates] Update check failed.
```

## Log (first 60 lines)
```
2026-12-12 16:19:15.035 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 4823; Apple silicon: True; virtual machine: True).
2026-12-12 16:19:15.284 INF [App] First launch: Mac defaults applied.
2026-12-12 16:19:16.909 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:19:16.937 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-12 16:19:17.913 INF [Telemetry] Coreloom process: Running in 3 ms
2026-12-12 16:19:17.914 INF [Telemetry] Mac sensors: Running in 40 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-12 16:19:17.914 INF [Telemetry] macOS processor counters: Running in 24 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-12 16:19:17.914 INF [Telemetry] macOS memory: Running in 23 ms — 7 GB physical memory
2026-12-12 16:19:17.914 INF [Telemetry] macOS storage: Running in 56 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:19:17.914 INF [Telemetry] macOS network: Running in 52 ms — 2 interface(s), primary en0
2026-12-12 16:19:17.914 INF [Telemetry] macOS graphics drivers: Running in 7 ms — Apple Paravirtual GPU
2026-12-12 16:19:23.185 INF [Appearance] Background: Gradient coreloom drawn at 943×631 (frost 236×158) in 125 ms.
2026-12-12 16:19:25.010 INF [Window] Title bar: glass 10,10 76×611; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-12 16:19:36.460 INF [Gaming] Found 0 installed games in 717 ms.
2026-12-12 16:19:37.544 WRN [Updates] Update check failed.
    Coreloom.Core.Updates.UpdateException: GitHub rate limit reached. Try again later.
   at Coreloom.Core.Updates.GitHubReleaseClient.ThrowIfRateLimited(HttpResponseMessage response)
   at Coreloom.Core.Updates.GitHubReleaseClient.GetLatestAsync(Boolean includePreReleases, CancellationToken cancellationToken)
   at Coreloom.ViewModels.UpdatesViewModel.<>c__DisplayClass143_0.<<CheckAsync>b__1>d.MoveNext()
--- End of stack trace from previous location ---
   at Coreloom.Core.Updates.UpdateChecker.CheckAsync(Boolean includePreReleases, String skippedVersion, CancellationToken cancellationToken)
2026-12-12 16:20:34.267 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6345; Apple silicon: True; virtual machine: True).
2026-12-12 16:20:35.166 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:20:35.189 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:20:35.326 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:20:35.343 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-12 16:20:36.330 INF [Telemetry] Coreloom process: Running in 3 ms
2026-12-12 16:20:36.331 INF [Telemetry] Mac sensors: Running in 29 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-12 16:20:36.331 INF [Telemetry] macOS processor counters: Running in 18 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-12 16:20:36.331 INF [Telemetry] macOS memory: Running in 15 ms — 7 GB physical memory
2026-12-12 16:20:36.331 INF [Telemetry] macOS storage: Running in 39 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:20:36.331 INF [Telemetry] macOS network: Running in 30 ms — 2 interface(s), primary en0
2026-12-12 16:20:36.331 INF [Telemetry] macOS graphics drivers: Running in 4 ms — Apple Paravirtual GPU
2026-12-12 16:20:36.556 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-12 16:20:36.738 INF [Appearance] Background: Gradient coreloom drawn at 943×634 (frost 236×159) in 95 ms.
2026-12-12 16:20:38.623 INF [Window] Title bar: glass 10,10 76×614; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-12 16:20:50.583 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6713; Apple silicon: True; virtual machine: True).
2026-12-12 16:20:51.587 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:20:51.638 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:20:51.852 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:20:51.872 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-12 16:20:52.848 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-12 16:20:52.848 INF [Telemetry] Mac sensors: Running in 20 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-12 16:20:52.848 INF [Telemetry] macOS processor counters: Running in 17 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-12 16:20:52.848 INF [Telemetry] macOS memory: Running in 6 ms — 7 GB physical memory
2026-12-12 16:20:52.848 INF [Telemetry] macOS storage: Running in 30 ms — 1 disk(s), 1 volume(s)
2026-12-12 16:20:52.848 INF [Telemetry] macOS network: Running in 31 ms — 2 interface(s), primary en0
2026-12-12 16:20:52.848 INF [Telemetry] macOS graphics drivers: Running in 6 ms — Apple Paravirtual GPU
2026-12-12 16:20:52.986 INF [MenuBar] Readings in the menu bar: cpu, memory, network.
2026-12-12 16:20:53.212 INF [Appearance] Background: Image aurora drawn at 943×634 (frost 236×159) in 161 ms.
2026-12-12 16:20:55.041 INF [Window] Title bar: glass 10,10 76×614; close 21,22 14×16; minimize 41,22 14×16; zoom 61,22 14×16; first page (48,163) → AvnView; range (784,57) → AvnView; freeze (898,57) → AvnView; glass top (48,14) → AvnView
2026-12-12 16:20:58.947 INF [App] Coreloom 1.9.6+d530e94ae42e0d405be07a73e95883d82288d40b starting (args: ; bundle: /Applications/Coreloom.app; macOS 15.8.3, Arm64, .NET 10.0.16, PID 6948; Apple silicon: True; virtual machine: True).
2026-12-12 16:20:59.817 INF [Connect] Listening on port 47101 (20 app files).
2026-12-12 16:20:59.849 INF [Notifications] Notifications aren't allowed (System Settings › Notifications › Coreloom).
2026-12-12 16:20:59.996 INF [Telemetry] Telemetry started (7 providers, interval 1000 ms).
2026-12-12 16:21:00.024 INF [Sensors] Sensors: no hardware sensors (virtual machine).
2026-12-12 16:21:00.993 INF [Telemetry] Coreloom process: Running in 1 ms
2026-12-12 16:21:00.994 INF [Telemetry] Mac sensors: Running in 56 ms — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine)
2026-12-12 16:21:00.994 INF [Telemetry] macOS processor counters: Running in 31 ms — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine)
2026-12-12 16:21:00.994 INF [Telemetry] macOS memory: Running in 29 ms — 7 GB physical memory
```
