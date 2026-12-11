# Coreloom macOS readings — Arm64, macOS Sequoia 15.8.3

Model: Apple Virtual Machine 1 (VirtualMac2,1); firmware mBoot-20457.41.3; virtual machine: True
Sensors: no hardware sensors (virtual machine)

## Providers
- Coreloom process: Running —  (1.0 ms)
- Mac sensors: Running — Apple Virtual Machine 1 (VirtualMac2,1); no fans reported; 0 temperature groups; sensors: no hardware sensors (virtual machine) (0.1 ms)
- macOS processor counters: Running — Apple M1 (Virtual): 3 threads; sensors: no hardware sensors (virtual machine) (0.4 ms)
- macOS memory: Running — 7 GB physical memory (0.1 ms)
- macOS storage: Running — 1 disk(s), 1 volume(s) (0.3 ms)
- macOS network: Running — 2 interface(s), primary en0 (0.3 ms)
- macOS graphics drivers: Running — Apple Paravirtual GPU (0.1 ms)

## Devices
- **system** sjc20-cw712-1307742f-366c-4727-8430-e060db4d22a2-EAFAEF0B6BD6 (Mac, Apple): Computer name = sjc20-cw712-1307742f-366c-4727-8430-e060db4d22a2-EAFAEF0B6BD6; Operating system = macOS Sequoia 15.8.3; Version = 15.8.3 (24H241); Model = Apple Virtual Machine 1 (VirtualMac2,1); Chip = Apple M1 (Virtual); Memory = 7 GB; Firmware = mBoot-20457.41.3
- **board** Apple Virtual Machine 1 (Mac, Apple): Model = Apple Virtual Machine 1; Model identifier = VirtualMac2,1; Firmware = mBoot-20457.41.3
- **cpu** Apple M1 (Virtual) (Processor, Apple): Cores = 3; Threads = 3; Architecture = Apple silicon (arm64); L2 cache (P-cores) = 4 MB
- **memory** Unified memory (Unified memory, Apple): Installed = 7 GB; Architecture = Unified memory (shared by the processor, GPU and Neural Engine); Page size = 16 KB; Swap = Dynamic, encrypted
- **disk/0** Internal disk (SSD, ): Capacity = 325 GB; Interface = Unknown; Type = Solid state; Location = Internal; Disk number = 0; BSD name = disk0
- **vol/DISK2S1** Macintosh HD (Volume, ): Mount point = /; File system = APFS; Device = disk2s1s1; Disk number = 0
- **net/en1** Ethernet Adapter (en1) (Ethernet, ): Interface = en1; Type = Ethernet; Status = Not connected; Hardware address = a2:c6:95:fb:02:74
- **net/en0** Ethernet (Ethernet, ): Interface = en0; Type = Ethernet; Status = Connected; Route = Primary (default route); IPv4 address = 192.168.64.3; Hardware address = ea:fa:ef:0b:6b:d6
- **gpu/0** Apple Paravirtual GPU (Virtual GPU, Apple): Memory = Unified (shared with the processor); Graphics API = Metal; Driver = AppleParavirtGPU

## Readings
- `app/cpu` Coreloom CPU usage [Load]: 0.377
- `app/managed` Coreloom managed heap [Data]: 11495560
- `app/memory` Coreloom working set [Data]: 109854720
- `app/private` Coreloom private memory [Data]: 79873920
- `cpu/clock/avg` Average clock [Clock]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/clock/e-cores` Efficiency cores clock [Clock]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/clock/p-cores` Performance cores clock [Clock]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/load` CPU utilization [Load]: 94.93
- `cpu/load/max-thread` Busiest thread [Load]: 99.153
- `cpu/power` CPU power [Power]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/power/ane` Neural Engine power [Power]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/temp` CPU temperature [Temperature]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `cpu/thread/0/load` Thread 1 [Load]: 99.153
- `cpu/thread/1/load` Thread 2 [Load]: 94.915
- `cpu/thread/2/load` Thread 3 [Load]: 90.756
- `disk/0/active` Active time [Load]: 24.193
- `disk/0/read` Read speed [Throughput]: 5873357.095
- `disk/0/write` Write speed [Throughput]: 2745533.79
- `disk/total/read` Total disk read [Throughput]: 5873357.095
- `disk/total/write` Total disk write [Throughput]: 2745533.79
- `gpu/0/clock/core` GPU clock [Clock]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `gpu/0/power` GPU power [Power]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `gpu/0/temp` GPU temperature [Temperature]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `gpu/0/vram/used` Memory in use (unified) [Data]: 33491968
- `mem/app` App memory [Data]: 2740060160
- `mem/available` Available [Data]: 3655221248
- `mem/cache` Cached files [Data]: 3284025344
- `mem/compressed` Compressed [Data]: 288112640
- `mem/load` Memory utilization [Load]: 51.369
- `mem/power` Memory power [Power]: — Not available in a virtual machine: macOS gives virtual Macs no hardware sensors.
- `mem/pressure` Memory pressure [State]: 1
- `mem/swap/total` Swap size [Data]: 0
- `mem/swap/used` Swap used [Data]: 0
- `mem/total` Physical memory [Data]: 7516192768
- `mem/used` Memory used [Data]: 3860971520
- `mem/wired` Wired memory [Data]: 832798720
- `net/active/down` Download [Throughput]: 0
- `net/active/rx-session` Received this session [Data]: 0
- `net/active/tx-session` Sent this session [Data]: 0
- `net/active/up` Upload [Throughput]: 0
- `net/en0/down` Ethernet download [Throughput]: 0
- `net/en0/rx-session` Ethernet received [Data]: 0
- `net/en0/tx-session` Ethernet sent [Data]: 0
- `net/en0/up` Ethernet upload [Throughput]: 0
- `net/en1/down` Ethernet Adapter (en1) download [Throughput]: 0
- `net/en1/rx-session` Ethernet Adapter (en1) received [Data]: 0
- `net/en1/tx-session` Ethernet Adapter (en1) sent [Data]: 0
- `net/en1/up` Ethernet Adapter (en1) upload [Throughput]: 0
- `sys/uptime` System uptime [Duration]: 122.738
- `vol/DISK2S1/free` Macintosh HD: available [Data]: 47342826624
- `vol/DISK2S1/load` Macintosh HD: used % [Load]: 86.2
- `vol/DISK2S1/total` Macintosh HD: capacity [Data]: 343073095680
- `vol/DISK2S1/used` Macintosh HD: used [Data]: 295730269056
