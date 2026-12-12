# Coreloom macOS readings — X64, macOS Sequoia 15.8.3

Model: Mac mini (Macmini6,2); firmware 1.00; virtual machine: True
Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)

## Providers
- Coreloom process: Running —  (1.2 ms)
- Mac sensors: Running — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power) (40.5 ms)
- macOS processor counters: Running — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power) (0.1 ms)
- macOS memory: Running — 14 GB physical memory (0.1 ms)
- macOS storage: Running — 1 disk(s), 1 volume(s) (0.2 ms)
- macOS network: Running — 1 interface(s), primary en0 (0.2 ms)
- macOS graphics drivers: Running — Apple Paravirtualized Graphics Device (0.9 ms)

## Devices
- **system** sat12-jr307-72bb77ec-ef76-4a66-a564-12e2943d47b6-722F907F8900 (Mac, Apple): Computer name = sat12-jr307-72bb77ec-ef76-4a66-a564-12e2943d47b6-722F907F8900; Operating system = macOS Sequoia 15.8.3; Version = 15.8.3 (24H241); Model = Mac mini (Macmini6,2); Chip = Intel Core i7-8700B; Memory = 14 GB; Firmware = 1.00
- **board** Mac mini (Mac, Apple): Model = Mac mini; Model identifier = Macmini6,2; Firmware = 1.00; Fan range = 1700 – 5000 RPM
- **cpu** Intel Core i7-8700B (Processor, Intel): Cores = 4; Threads = 4; Base clock = 3.19 GHz; Architecture = x86-64; L2 cache = 256 KB; L3 cache = 12 MB; Instruction sets = FMA, SSE4.2, AES, AVX, AVX2
- **memory** Memory (System memory, ): Installed = 14 GB; Architecture = Separate system memory; Page size = 4 KB; Swap = Dynamic, encrypted
- **disk/0** VEERTU ANKA (SATA HDD, ): Capacity = 325 GB; Interface = SATA; Type = Rotational; Location = Internal; Disk number = 0; BSD name = disk0
- **vol/DISK1S5** Macintosh HD (Volume, ): Mount point = /; File system = APFS; Device = disk1s5s1; Disk number = 0
- **net/en0** Ethernet (Ethernet, ): Interface = en0; Type = Ethernet; Status = Connected; Route = Primary (default route); IPv4 address = 192.168.64.3; Hardware address = 72:2f:90:7f:89:00
- **gpu/0** Apple Paravirtualized Graphics Device (Virtual GPU, Apple): Memory = Dedicated; Graphics API = Metal; Driver = AppleParavirtAccelerator

## Readings
- `app/cpu` Coreloom CPU usage [Load]: 1.787
- `app/managed` Coreloom managed heap [Data]: 13741432
- `app/memory` Coreloom working set [Data]: 72564736
- `app/private` Coreloom private memory [Data]: 42635264
- `board/fan/fan` Fan [Fan]: 0
- `board/temp/cpu-core-1` CPU core 1 [Temperature]: 81
- `board/temp/cpu-core-2` CPU core 2 [Temperature]: 82
- `board/temp/cpu-core-3` CPU core 3 [Temperature]: 76
- `board/temp/cpu-core-4` CPU core 4 [Temperature]: 84
- `board/temp/cpu-core-5` CPU core 5 [Temperature]: 78
- `board/temp/cpu-core-6` CPU core 6 [Temperature]: 78
- `board/temp/cpu-die-peci` CPU die (PECI) [Temperature]: 92.418
- `board/temp/cpu-peci` CPU PECI [Temperature]: 84.609
- `board/temp/cpu-proximity` CPU proximity [Temperature]: 47.313
- `board/temp/memory-proximity` Memory proximity [Temperature]: 34.125
- `board/temp/platform-controller-hub` Platform controller hub [Temperature]: 45
- `board/temp/ssd` SSD [Temperature]: 37.938
- `board/temp/wi-fi` Wi-Fi [Temperature]: 25.25
- `cpu/load` CPU utilization [Load]: 98.965
- `cpu/load/max-thread` Busiest thread [Load]: 99.174
- `cpu/power` CPU power [Power]: 78.648
- `cpu/temp` CPU temperature [Temperature]: 92.418
- `cpu/thread/0/load` Thread 1 [Load]: 99.174
- `cpu/thread/1/load` Thread 2 [Load]: 99.167
- `cpu/thread/2/load` Thread 3 [Load]: 99.174
- `cpu/thread/3/load` Thread 4 [Load]: 98.347
- `disk/0/active` Active time [Load]: 72.753
- `disk/0/read` Read speed [Throughput]: 32800182.495
- `disk/0/write` Write speed [Throughput]: 39215682.75
- `disk/total/read` Total disk read [Throughput]: 32800182.495
- `disk/total/write` Total disk write [Throughput]: 39215682.75
- `gpu/0/vram/used` VRAM used [Data]: 33990080
- `mem/app` App memory [Data]: 2663755776
- `mem/available` Available [Data]: 10879414272
- `mem/cache` Cached files [Data]: 7792218112
- `mem/compressed` Compressed [Data]: 0
- `mem/load` Memory utilization [Load]: 27.627
- `mem/pressure` Memory pressure [State]: 1
- `mem/swap/total` Swap size [Data]: 0
- `mem/swap/used` Swap used [Data]: 0
- `mem/total` Physical memory [Data]: 15032385536
- `mem/used` Memory used [Data]: 4152971264
- `mem/wired` Wired memory [Data]: 1489215488
- `net/active/down` Download [Throughput]: 0
- `net/active/rx-session` Received this session [Data]: 0
- `net/active/tx-session` Sent this session [Data]: 0
- `net/active/up` Upload [Throughput]: 0
- `net/en0/down` Ethernet download [Throughput]: 0
- `net/en0/rx-session` Ethernet received [Data]: 0
- `net/en0/tx-session` Ethernet sent [Data]: 0
- `net/en0/up` Ethernet upload [Throughput]: 0
- `sys/power` System power [Power]: 98.57
- `sys/uptime` System uptime [Duration]: 168.818
- `vol/DISK1S5/free` Macintosh HD: available [Data]: 111667161282
- `vol/DISK1S5/load` Macintosh HD: used % [Load]: 67.969
- `vol/DISK1S5/total` Macintosh HD: capacity [Data]: 348622118912
- `vol/DISK1S5/used` Macintosh HD: used [Data]: 236954957630
