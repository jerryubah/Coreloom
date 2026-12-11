# Coreloom macOS readings — X64, macOS Sequoia 15.8.3

Model: Mac mini (Macmini6,2); firmware 1.00; virtual machine: True
Sensors: SMC (1 fan, 13 temperature keys, system power, CPU power)

## Providers
- Coreloom process: Running —  (0.2 ms)
- Mac sensors: Running — Mac mini (Macmini6,2); 1 fan(s); 13 temperature groups; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power) (57.4 ms)
- macOS processor counters: Running — Intel Core i7-8700B: 4 threads; sensors: SMC (1 fan, 13 temperature keys, system power, CPU power) (0.1 ms)
- macOS memory: Running — 14 GB physical memory (0.1 ms)
- macOS storage: Running — 1 disk(s), 1 volume(s) (1.2 ms)
- macOS network: Running — 1 interface(s), primary en0 (11.8 ms)
- macOS graphics drivers: Running — Apple Paravirtualized Graphics Device (3.1 ms)

## Devices
- **system** sjc20-cw759-b1fd5e90-dac0-423b-ab77-3af51ea6d7f7-FE3DB9E16994 (Mac, Apple): Computer name = sjc20-cw759-b1fd5e90-dac0-423b-ab77-3af51ea6d7f7-FE3DB9E16994; Operating system = macOS Sequoia 15.8.3; Version = 15.8.3 (24H241); Model = Mac mini (Macmini6,2); Chip = Intel Core i7-8700B; Memory = 14 GB; Firmware = 1.00
- **board** Mac mini (Mac, Apple): Model = Mac mini; Model identifier = Macmini6,2; Firmware = 1.00; Fan range = 1700 – 5000 RPM
- **cpu** Intel Core i7-8700B (Processor, Intel): Cores = 4; Threads = 4; Base clock = 3.19 GHz; Architecture = x86-64; L2 cache = 256 KB; L3 cache = 12 MB; Instruction sets = FMA, SSE4.2, AES, AVX, AVX2
- **memory** Memory (System memory, ): Installed = 14 GB; Architecture = Separate system memory; Page size = 4 KB; Swap = Dynamic, encrypted
- **disk/0** VEERTU ANKA (SATA HDD, ): Capacity = 325 GB; Interface = SATA; Type = Rotational; Location = Internal; Disk number = 0; BSD name = disk0
- **vol/DISK1S5** Macintosh HD (Volume, ): Mount point = /; File system = APFS; Device = disk1s5s1; Disk number = 0
- **net/en0** Ethernet (Ethernet, ): Interface = en0; Type = Ethernet; Status = Connected; Route = Primary (default route); IPv4 address = 192.168.64.6; Hardware address = fe:3d:b9:e1:69:94
- **gpu/0** Apple Paravirtualized Graphics Device (Virtual GPU, Apple): Memory = Dedicated; Graphics API = Metal; Driver = AppleParavirtAccelerator

## Readings
- `app/cpu` Coreloom CPU usage [Load]: 4.838
- `app/managed` Coreloom managed heap [Data]: 15023776
- `app/memory` Coreloom working set [Data]: 71684096
- `app/private` Coreloom private memory [Data]: 42024960
- `board/fan/fan` Fan [Fan]: 0
- `board/temp/cpu-core-1` CPU core 1 [Temperature]: 61
- `board/temp/cpu-core-2` CPU core 2 [Temperature]: 96
- `board/temp/cpu-core-3` CPU core 3 [Temperature]: 63
- `board/temp/cpu-core-4` CPU core 4 [Temperature]: 94
- `board/temp/cpu-core-5` CPU core 5 [Temperature]: 59
- `board/temp/cpu-core-6` CPU core 6 [Temperature]: 86
- `board/temp/cpu-die-peci` CPU die (PECI) [Temperature]: 97.52
- `board/temp/cpu-peci` CPU PECI [Temperature]: 93.313
- `board/temp/cpu-proximity` CPU proximity [Temperature]: 39.438
- `board/temp/memory-proximity` Memory proximity [Temperature]: 32.375
- `board/temp/platform-controller-hub` Platform controller hub [Temperature]: 41
- `board/temp/ssd` SSD [Temperature]: 33.75
- `board/temp/wi-fi` Wi-Fi [Temperature]: 24.688
- `cpu/load` CPU utilization [Load]: 100
- `cpu/load/max-thread` Busiest thread [Load]: 100
- `cpu/power` CPU power [Power]: 52.922
- `cpu/temp` CPU temperature [Temperature]: 97.52
- `cpu/thread/0/load` Thread 1 [Load]: 100
- `cpu/thread/1/load` Thread 2 [Load]: 100
- `cpu/thread/2/load` Thread 3 [Load]: 100
- `cpu/thread/3/load` Thread 4 [Load]: 100
- `disk/0/active` Active time [Load]: 1.509
- `disk/0/read` Read speed [Throughput]: 3377.366
- `disk/0/write` Write speed [Throughput]: 317472.385
- `disk/total/read` Total disk read [Throughput]: 3377.366
- `disk/total/write` Total disk write [Throughput]: 317472.385
- `gpu/0/vram/used` VRAM used [Data]: 33990080
- `mem/app` App memory [Data]: 2804441088
- `mem/available` Available [Data]: 10710827008
- `mem/cache` Cached files [Data]: 7872770048
- `mem/compressed` Compressed [Data]: 0
- `mem/load` Memory utilization [Load]: 28.748
- `mem/pressure` Memory pressure [State]: 1
- `mem/swap/total` Swap size [Data]: 0
- `mem/swap/used` Swap used [Data]: 0
- `mem/total` Physical memory [Data]: 15032385536
- `mem/used` Memory used [Data]: 4321558528
- `mem/wired` Wired memory [Data]: 1517117440
- `net/active/down` Download [Throughput]: 0
- `net/active/rx-session` Received this session [Data]: 0
- `net/active/tx-session` Sent this session [Data]: 0
- `net/active/up` Upload [Throughput]: 0
- `net/en0/down` Ethernet download [Throughput]: 0
- `net/en0/rx-session` Ethernet received [Data]: 0
- `net/en0/tx-session` Ethernet sent [Data]: 0
- `net/en0/up` Ethernet upload [Throughput]: 0
- `sys/power` System power [Power]: 68.414
- `sys/uptime` System uptime [Duration]: 239.729
- `vol/DISK1S5/free` Macintosh HD: available [Data]: 111904238338
- `vol/DISK1S5/load` Macintosh HD: used % [Load]: 67.901
- `vol/DISK1S5/total` Macintosh HD: capacity [Data]: 348622118912
- `vol/DISK1S5/used` Macintosh HD: used [Data]: 236717880574
