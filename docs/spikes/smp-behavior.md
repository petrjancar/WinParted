# Spike 2.3: SMP behavior and status codes

Run on 2026-11-10, Windows 11 Pro (build 26300), elevated, on throwaway VHDX files
(`spikes/WinParted.Spikes`, commands `facts` and `behavior`). Raw logs stay local in `spikes/output/`.

## Reading disks

| Finding | Consequence |
|---|---|
| `MSFT_Partition.DiskId` equals `MSFT_Disk.Path`, **not** `MSFT_Disk.ObjectId`. | Storage must join partitions to disks on `Path`. |
| Listing `MSFT_Disk`, `MSFT_Partition`, `MSFT_Volume` works without admin rights. `GetSupportedSize` and `Win32_EncryptableVolume` need admin. | None (the app always runs elevated). |
| `GetSupportedSize` on a 476 GB system volume took **21.9 s**. On a 4 GB test volume it took 75 ms. | Never call it during a snapshot read. Call it only when the Shrink dialog opens, with a loading state. `Partition.MinimumSize` stays null in snapshots. |
| An unformatted partition's volume reports `FileSystem = ""` (empty string). | Map `""` and `"RAW"` to `FileSystemKind.None`. |
| `GetSupportedFileSystems` returned only `["NTFS"]`, both for the NTFS system volume and for a new 40 GB RAW volume, which was then formatted as FAT32 and exFAT without error. | **Format options can't come from SMP.** Design D6/D8 must use a fixed list (NTFS, exFAT, FAT32, ReFS) instead. |
| `GetSupportedClusterSizes("NTFS")` returns `4096 … 2097152`. | Usable for the allocation-unit list. |
| BitLocker: `Win32_EncryptableVolume.GetLockStatus` works elevated (C: has `ProtectionStatus=1`, `LockStatus=0`, i.e. encrypted and unlocked). | Approach in D6 confirmed. |
| Storage Spaces: only the primordial pool exists. `MSFT_PhysicalDisk.CannotPoolReason` returns reason codes (7 = insufficient capacity on this PC). | Membership = `CannotPoolReason` contains 2 ("In a pool"). |
| SAN policy is 1 (Online All). Attached VHDX files arrive online and writable. | Offline + read-only disks are rare on this PC. Option B stays a safety net. |

## Layout facts

- **GPT `Initialize` creates a 16 MB Microsoft Reserved partition** at offset 17,408 (hidden). A new GPT disk is therefore "MSR + unallocated", not "one unallocated region". The first data partition then starts at 16 MB.
- MBR partitions created by SMP start at **64 KB** on a 1 GB disk (not 1 MB) and get MBR type **0x06** before formatting.
- **MBR: SMP creates an extended partition automatically.** Three `CreatePartition` calls made three primaries. The fourth created an extended container (`MbrType=5`, `PartitionNumber=0`) spanning **all remaining space**, plus a logical partition inside it. The fifth and sixth were more logicals in the container, about 64 KB apart. SMP never refused. Core's rule (free space inside a container is always usable, and the 4-entry limit applies only outside it) matches this behavior. The limit only shows up on disks partitioned by other tools.
- Logical partitions inside the container are listed as normal partitions, and the gaps between them are under 1 MB. `LayoutBuilder` (container skipped, gaps of 1 MB or less ignored) shows them correctly.

## SMP does not protect anything

- `DeleteObject` on the **Microsoft Reserved** partition succeeded.
- `CreatePartition` on an **offline** disk succeeded.
- `DeleteObject` called a second time on an **already deleted** partition returned 0 (success).
- **`Format` succeeded while a file on the volume was held open** (no `Force`), and so did `DeleteObject`. SMP dismounts the volume, so open handles in other programs are cut off.

So every safety rule has to live in WinParted, and the "volume in use" failure the design anticipated does **not** happen. The user should be warned before the operation instead.

## Drive letters

- `CreatePartition(AssignDriveLetter=false)` still **briefly mounted the new partition as D:** (a volume arrival, then a removal about 1 s later).
- A partition created while the disk was offline **received D: automatically** when the disk came back online.

Consequence: after Create with "No drive letter", re-read the partition and remove any letter Windows assigned. Also be aware that Explorer may briefly show its "format this disk" prompt for a RAW partition.

## Return codes observed

| Code | Situation | Meaning / message |
|---|---|---|
| 0 | Success | |
| 1 | `Format(Full=true)` on an expandable VHDX | Not supported. Still open: does this happen on fixed VHDX or real disks? (See smp-progress.md.) |
| 5 | `SetFileSystemLabel` with 16 characters on exFAT | Invalid parameter |
| 4096 | `Format(RunAsJob=true)` | Job started |
| 4097 | `Resize` below the minimum; `Resize` to the current size | Size not supported. `ExtendedStatus.Message` carries the text, e.g. "The specified shrink size is too big and will cause the volume to be smaller than the minimum volume size." or "The partition is already the requested size." (MessageID 8030) |
| 40000 | `CreatePartition` larger than the free space; `Resize` above the maximum | Not enough available capacity |
| 41001 | `Initialize` on an initialized disk | The disk has already been initialized |
| 41002 | `CreatePartition` on a read-only disk | The disk is read-only |
| CimException `NotFound` (0x80041002) | Unknown method parameter (`Resize(RunAsJob)`) | Programming error, not a user error |

`ExtendedStatus` is an embedded `MSFT_StorageExtendedStatus` with an English `Message` and a `MessageID`. It should go into "Technical details".

## Option B check

`Online()` on an offline **and** read-only disk succeeded, and the disk stayed read-only afterwards, which confirms the spec's "Offline and read-only disk" scenario.

## Clear disk on a removable USB stick (2026-11-11)

On the Kingston USB stick, `Clear(RemoveData, RemoveOEM)` returned 0, but the disk **stayed
initialized as MBR** (empty) instead of becoming "not initialized". The following
`Initialize(GPT)` then returned **41001** (already initialized). This happened twice. Windows keeps
an MBR partition table on removable media.

Consequences:
- After Clear disk, show whatever state Windows reports: "Not initialized" (fixed disks) or an
  empty MBR disk with only unallocated space (USB sticks).
- Offer "Initialize now" only if the disk really ended up not initialized. Otherwise offer
  "Create partition" for the free space.
- A USB stick can't be switched to GPT through Clear + Initialize. Not needed for the MVP.

## Read-only flag (turn-off-disk-read-only, 2026-11-15)

`readonly` spike on temporary VHDX files (log `readonly-20261115-133008.log`):

| Case | `SetAttributes(IsReadOnly=false)` | `IsReadOnly` afterwards |
|---|---|---|
| Online disk made read-only with `SetAttributes(IsReadOnly=true)` | 0 | False: writable again |
| Same, called again on the now writable disk | 0 | False (no-op, no error) |
| Read-only **and offline** disk | 0 | False; the disk stays offline, `Online()` then works |
| VHDX attached read-only (`attach vdisk readonly`) | **0** | **True**: Windows reports success, the disk stays read-only |

- A write on a read-only disk (`CreatePartition`) returns **41002**, as already mapped.
- Consequences: Turn off read-only is available on offline disks too, and the result must come from re-reading the disk, never from the return code (design D2). The read-only attach is the case that proves it.

`readonly-card` (task 1.2): with an SD card whose lock switch was on, Windows reported **no** read-only removable disk, so the card wasn't read-only to Windows at all (many card readers don't pass the switch on, or the switch is broken). Not tested on real locked hardware; the read-only attach above covers the same "still read-only" path.

## Drive without media (empty-card-reader-slots, 2026-11-17)

Two-slot USB card reader, card only in the microSD slot. Read-only queries (`Get-Disk`, `Get-Volume`, `Get-Partition`, `MSFT_Disk`, `DriveInfo`):

| | Empty SD slot | microSD card |
|---|---|---|
| `MSFT_Disk` | `Size` 0, `PartitionStyle` 0 (RAW), `IsOffline` true, `OfflineReason` 0, `HealthStatus` 0 (Healthy), `LogicalSectorSize` 0, `OperationalStatus` {53266 = 0xD012 "No Media"} | 62 GB, MBR, online |
| `MSFT_PhysicalDisk` | not listed | listed |
| `MSFT_Partition` | none | partition 1, E: |
| `MSFT_Volume` | `DriveLetter` D, `Size` 0, file system Unknown, no partition | E:, FAT32 |
| `DriveInfo` | D:, Removable, not ready | E:, Removable, ready |

- The empty slot **holds a drive letter** through a volume that has no partition. `MSFT_Volume` has no disk reference, so the letter can't be linked to the slot.
- Return code **42002** from `CreatePartition` / `AddAccessPath`: "The requested access path is already in use." WinParted offered D: because it counted only partition letters and non-removable `DriveInfo` letters as used.
- Consequences: count every `MSFT_Volume.DriveLetter` as used, and treat `OperationalStatus` 0xD012 (or size 0) as "No media".

Card insert and removal (task 6.1, a read-only script subscribed to the five events below and polling `MSFT_Disk`, elevated, card inserted and removed five times):

- **No event fired**: not `MSFT_StorageArrivalEvent`, `MSFT_StorageDepartureEvent`, `MSFT_StorageModificationEvent`, `Win32_VolumeChangeEvent` or `Win32_DeviceChangeEvent`. The slot's volume exists with or without a card, so no volume arrives.
- `MSFT_Disk` of the slot changed within about a second each time: size 0 → 1 GB, `OperationalStatus` 53266 (No Media) → 53264 (OK), `IsOffline` true → false, and back on removal.
- Consequence: WinParted checks those values for removable drives and empty slots every 2 seconds (design D8 of the change).

## Check, repair and optimize (volume-maintenance, 2026-12-12)

Command `maintenance`, on throwaway VHD/VHDX files. To give the check something to find, the spike
broke the update sequence of one file's MFT record in a detached fixed VHD.

| Finding | Consequence |
|---|---|
| Every `Repair` and `Optimize` call reports progress `0` at the start and `100` about 2.5 s later, nothing in between. On these small volumes every call took about 2.6 s. | The progress bar is effectively indeterminate. Show it as indeterminate, not as a percentage. |
| NTFS `Repair(Scan)` on a clean volume returns `Output = 0` ("found no problems"). | `Output = 0` means no errors. |
| NTFS `Repair(Scan)` on the corrupted record returned `Output = 5` ("found problems and they were all fixed online"). The scan **fixes** what it can online, and the volume stays mounted. | A check is not read-only. The dialog must not say "nothing is changed". |
| NTFS `Repair(Scan)` on a volume marked dirty (`FSCTL_MARK_VOLUME_DIRTY`) returned `Output = 13` ("found problems that must be fixed offline. Please run chkdsk /f"). The dirty bit stays set. | A repair is needed when `Output` has bit 8 set or the volume is dirty. |
| `Repair(SpotFix)` returned 0 with `Output = null` and "Windows could not fix all issues… run chkdsk /f", both on a clean volume and on a dirty one. It did not clear the dirty bit. It dismounted the volume ("All opened handles to this volume are now invalid"), and a file held open by the spike was cut off. | SpotFix fixes only what a scan logged, and it gives no usable result. Use `OfflineScanAndFix` for the repair. |
| `Repair(OfflineScanAndFix)` on NTFS, FAT32 and exFAT returned `Output = 0` and cleared the dirty bit. | This is the repair for every file system. It dismounts the volume. |
| FAT32 and exFAT: `Repair(Scan)` and `Repair(SpotFix)` return 0 with `Output = null` after about 60 ms, without doing anything. | Only `OfflineScanAndFix` works on FAT, so check and fix there are one step. |
| `Optimize()` with no flags on NTFS on a VHDX ran slab consolidation and trim (thin-provisioned disk). `Optimize(ReTrim)` worked too. | Windows' default suits virtual disks. |
| `Optimize()` with no flags failed on FAT32 (`ReturnValue = 4`) and exFAT (`43025`), both with "Invoking slab consolidation" on a VHDX. | Offer Optimize only for NTFS and ReFS. |
| ReFS `Format` returned `43001` on a 4 GB and on a 64 GB VHDX (`maintenance-cancel`). This edition of Windows (Pro) can't create ReFS volumes, so `Repair` and `Optimize` on ReFS weren't tested. | ReFS: Check stays disabled (no manual check exists). Optimize stays offered, and a failure goes through the generic error mapping. |
| **Stopping doesn't work.** On a fragmented 64 GB VHDX (`maintenance-cancel`), the defrag subscription was disposed after 3 s: progress callbacks kept arriving and the defrag finished normally (`ReturnValue = 0`) after 20 s, the same as uncancelled. `Optimize(RunAsJob=true)` returns a job (4096), but `MSFT_StorageJob.RequestStateChange(RequestedState=4, Terminate)` returned `1` (not supported), and the job ran to completion. A cancelled scan also finished normally. | SMP can't stop Optimize or Repair. No Stop button: the dialog says how long it may take and that it can't be stopped. |
| During a defrag, `percent` goes 0, 19, 34, **3**, 100: it restarts with each pass (defrag, free space consolidation, retrim). The text messages carry per-pass percentages. A scan of 40,000 files took under 0.6 s. | Show indeterminate progress for maintenance operations. |
| `MSFT_PhysicalDisk.DeviceId` `"0"` matches `MSFT_Disk.Number` 0, with the same serial number. The NVMe SSD reports `MediaType = 4` (SSD) and `SpindleSpeed = 0`. | D5 confirmed for an internal NVMe disk. |

## Reliability counters (disk-health-details, 2026-12-13)

Command `reliability`, elevated. It read the internal NVMe SSD (Micron 2500, 512 GB) and a temporary 256 MB VHDX, online and offline. No USB stick was connected.

| Finding | Consequence |
|---|---|
| `MSFT_PhysicalDisk` has **no `GetReliabilityCounter` method** (`0x80041002`, "method not found"). The counters come through the association `MSFT_PhysicalDiskToStorageReliabilityCounter`, which is what `Get-StorageReliabilityCounter` uses. `SELECT * FROM MSFT_StorageReliabilityCounter` returns 0 instances. | Read them with `EnumerateAssociatedInstances` from the physical disk. |
| Unelevated, the read fails with "access denied". | Fine: WinParted runs elevated. Sample mode doesn't read them. |
| One read takes 70 to 100 ms, and the second read isn't faster. | Fast enough to read on demand, but too slow for every snapshot (several disks, every 2 s for removable drives). |
| NVMe SSD: `Temperature = 37`, `TemperatureMax = 83`, `Wear = 0`, and latencies (`ReadLatencyMax = 444`, `WriteLatencyMax = 90`, `FlushLatencyMax = 77`). `PowerOnHours`, all error counts, `StartStopCycleCount` and `ManufactureDate` are **null**. | On NVMe, Windows reports only temperature and wear. Powered-on time and errors are shown only for drives that report them, such as SATA drives. |
| `TemperatureMax = 83` on the NVMe disk is a fixed threshold (the drive's warning temperature), not the highest temperature reached. | Don't show it as "highest temperature". |
| VHDX: one counter object with `Temperature = 0`, `TemperatureMax = 0`, `Wear = 0`, `ReadLatencyMax = 0`, and everything else null. It is the same offline. | Zeros are placeholders: temperature 0 means not reported. `Wear = 0` can't be told apart from a new SSD, so wear is shown only for an SSD that isn't a virtual disk. |
| The VHDX's `MSFT_PhysicalDisk.MediaType` is **4 (SSD)**. | Every virtual disk would be shown as "Virtual SSD". That contradicts the disk-inventory scenario "Media type unknown" (no media type for virtual disks). Ignore the media type for the Virtual bus. |
| Offline disk: the counters read the same as online. | Health details work for offline disks too. |
