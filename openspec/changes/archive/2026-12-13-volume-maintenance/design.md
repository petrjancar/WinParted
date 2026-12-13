# Design

## Context

See proposal.md (Why) and the delta specs for behavior.

- Partition actions come from `ActionAvailability.PartitionActions`, are checked in `CheckPartition` (busy, whole-disk locks, offline, partition protection, then per-action rules) and are grouped for display by `Presenter.PartitionGroups`. `MainWindow.OpenActionAsync` maps each `ActionKind` to a dialog that returns an `OperationRequest`.
- `OperationRunner` re-reads the snapshot, re-checks fingerprint and availability, calls `IStorageProvider.ExecuteAsync(request, progress)` and refreshes. Operations can't be cancelled today, and `ExecuteAsync` returns nothing.
- `Smp.InvokeWithProgress` runs a CIM method asynchronously with `WriteProgress` callbacks; Format already uses it. For Repair and Optimize, Windows reports 0 % and then 100 % every 2.5 s, and during a defrag the percentage restarts with each pass (spike).
- `Disk` has `Bus` but no media type. `Volume` has `FileSystem`, `BitLocker`, `IsWindowsVolume`, `HasPagefileOrDump`.
- `UpdateService.OpenInBrowser` starts `explorer.exe` with the URL, which hands it to the running unelevated shell.

## Goals / Non-Goals

**Goals:**
- Three partition actions (Check for errors, Optimize, Open in File Explorer) built on the existing availability, dialog and runner pipeline.
- A way for an operation to report a result beyond success or failure (the check's findings).

**Non-Goals:**
- Stopping a running check or optimization: SMP can't (spike, `docs/spikes/smp-behavior.md`).
- Optimizing FAT32 and exFAT volumes.
- Scheduled or automatic maintenance, last-optimized dates, fragmentation analysis (`Optimize -Analyze`).
- ReFS integrity scrubbing, Storage Spaces tier optimization, slab consolidation as a separate choice.
- A full `chkdsk /r` surface scan for bad sectors.
- Opening volumes without a drive letter (mount paths, `\\?\Volume{…}`) in Explorer.

## Decisions

The spike's results are in `docs/spikes/smp-behavior.md`, section "Check, repair and optimize".

### D1. Check and repair with `MSFT_Volume.Repair`
- **NTFS check:** `Repair(Scan=true)`, the online scan behind `Repair-Volume -Scan`. The volume stays mounted. The scan **fixes what it can online** (spike: a torn MFT record was fixed, `Output = 5`), so the dialog says so and doesn't promise that nothing changes.
- **Result (D4):** `Output = 0` → no errors. Otherwise, if `Output` has bit 8 set (spike: 13 = "must be fixed offline") or the volume is dirty afterwards (`FSCTL_IS_VOLUME_DIRTY`) → errors need a repair. Any other non-zero `Output` → errors fixed. The dirty check is there as a backup in case the `Output` bits mean something other than they seem.
- **Repair (all file systems):** `Repair(OfflineScanAndFix=true)`, like `chkdsk /f`. The spike showed it clears the dirty bit on NTFS, FAT32 and exFAT. It dismounts the volume, so it gets the same "programs will lose access" warning as Format. **SpotFix isn't used:** it fixed nothing, returned success with `Output = null`, and still dismounted the volume.
- **FAT32/exFAT check:** `Scan` and `SpotFix` do nothing there (spike), so Check runs `OfflineScanAndFix` directly, with the lock warning shown before it starts. `Output = 0` → no errors, otherwise → errors fixed.
- **Volumes Windows can't lock** (`IsWindowsVolume`, `HasPagefileOrDump != false`): Repair now marks the volume dirty (`FSCTL_MARK_VOLUME_DIRTY`, as `fsutil dirty set` does), so autochk checks and fixes it at the next boot. The spike confirmed that the mark sticks and that a scan then reports an offline repair as needed. The boot repair itself is standard Windows behavior and isn't tested on the developer's C:.
- **ReFS:** not offered (no manual check exists; ReFS repairs itself). Not testable here: Windows 11 Pro can't format ReFS (43001).
- **Alternatives:** running `chkdsk.exe` and parsing its localized text output (fragile, language-dependent); Win32 `IFSUTIL` callbacks (undocumented).

### D2. Optimize with `MSFT_Volume.Optimize` and Windows' default, NTFS and ReFS only
- Call `Optimize` with no method flags, which is what `Optimize-Volume` without parameters does: Windows picks ReTrim for SSDs, slab consolidation and trim for thin-provisioned virtual disks (spike) and Defrag for hard drives. WinParted doesn't force a method, so it never defragments an SSD by mistake.
- The dialog wording comes from `Disk.MediaType` (D5): SSD → trim, HDD → defragment, virtual disk → trim (can shrink the VHDX file), unknown → "the method that suits the drive".
- Offered for NTFS and ReFS, also on the Windows volume (Windows optimizes it weekly itself). FAT32 and exFAT are disabled with `ReasonCode.OptimizeUnsupportedFileSystem`: on a VHDX the default failed with 4 and 43025 (spike). These codes and any other failure map to "Windows couldn't optimize this volume" through `StorageErrorMapper`, with nothing changed.

### D3. No Stop
- The spike showed that SMP can't stop `Optimize` or `Repair`. Disposing the CIM subscription didn't stop a defrag (progress kept coming and it finished normally after 20 s). `MSFT_StorageJob.RequestStateChange(Terminate)` returned "not supported".
- So maintenance runs to the end like every other operation. Instead of a Stop button, the dialogs set expectations: trim usually takes under a minute, while a defragmentation can take a long time and can't be stopped. The existing close-while-running dialog (spec operation-execution) applies unchanged.
- **Alternatives rejected:** running `defrag.exe` and sending it Ctrl+C (a second tool, console signalling from an elevated GUI process); killing the defrag service (unsafe).

### D4. Operations can return a result
- `IStorageProvider.ExecuteAsync` returns `Task<OperationOutput?>`, null for every existing operation. `CheckResult` (NoErrors, ErrorsFixed, ErrorsNeedRepair, RepairScheduled) is the first `OperationOutput`. `OperationResult` carries it to the UI.
- After a check with `ErrorsNeedRepair`, the window shows the "Windows found errors" dialog (Repair now / Not now) instead of the success notification. Repair now builds a `RepairVolumeRequest` from a fresh snapshot and goes through the runner like any other operation.

### D5. Media type from `MSFT_PhysicalDisk`
- `Disk.MediaType` (`Unknown`, `Hdd`, `Ssd`) comes from `MSFT_PhysicalDisk.MediaType` (3 = HDD, 4 = SSD). For basic disks, `MSFT_PhysicalDisk.DeviceId` equals the disk number. The reader matches on that and also checks serial number when both report one, so a renumbering between the two queries can't mismatch. Anything else is `Unknown`, and no media type is shown.
- Virtual disks report `Unknown` (or 0) and are recognized by `Bus == Virtual` for the Optimize wording.
- Shown as a chip or detail line next to the bus type ("NVMe · SSD"); the exact placement goes into the design brief (task 3.1).

### D6. Availability rules
- New `ActionKind`s: `CheckVolume`, `OptimizeVolume`, `OpenInExplorer` (`RepairVolume` exists as a request and kind but isn't listed in the actions area; it's only reached from the check result). `Presenter.PartitionGroups` adds `"Ui.Group.Maintenance"` with the three listed kinds.
- `CheckVolume` and `OptimizeVolume` follow `CheckPartition`'s usual order (busy, whole-disk locks, offline, partition protection with `restrictedApplies = false`), then: readable volume; for Check, not ReFS (`ReasonCode.RefsSelfHealing`); for Optimize, NTFS or ReFS (`ReasonCode.OptimizeUnsupportedFileSystem` otherwise).
- `RepairVolume` uses `restrictedApplies = false` too. The Windows volume and pagefile volume aren't blocked; they take the restart path (D1).
- `OpenInExplorer` is checked **before** the busy and whole-disk lock checks: it changes nothing, so busy, read-only, dynamic and Storage Spaces don't apply. It still needs a readable volume, not BitLocker-locked, with a drive letter (`ReasonCode.NoDriveLetter`, which points to Change drive letter). It isn't an `OperationRequest`: the window calls `Ui.OpenInExplorer(letter)` directly.

### D7. Open Explorer unelevated
- Generalize `UpdateService.OpenInBrowser`'s mechanism into `Ui.OpenInExplorer(char letter)`, which runs `explorer.exe "D:\"` with `UseShellExecute = false`. Explorer passes the folder to the running shell, so the window opens unelevated, like the browser. The argument is built only from a validated drive letter, never from text that came from Windows.

### D8. Texts and dialogs
- Dialog models in Core (`CheckDialogModel`, `RepairDialogModel`, `OptimizeDialogModel`, `CheckFoundErrorsDialogModel`) with title, identity line, body and primary button, like `OfflineDialogModel`. The Repair and FAT/exFAT check confirmations reuse the "programs using … will lose access" sentence from Format/Delete.
- The progress text is "Checking Data (D:)", "Repairing Data (D:)", "Optimizing Data (D:)". The provider doesn't forward Windows' percentages for these operations, so the progress indicator stays indeterminate.
- All strings go in `Texts.resx`. The wording is written into the design brief first (task 3.1).

## Risks / Trade-offs

- [Defragmenting a large hard drive takes hours, can't be stopped, and blocks other WinParted operations meanwhile] → The dialog says so before it starts. Trim, the common case on SSDs, takes seconds to minutes.
- [Repair dismounts a volume programs are using] → Same warning as Format. On NTFS the check runs first, so the user repairs only when there's something left to fix.
- [The `Output` bit meanings aren't documented] → The dirty-bit check (D1) backs them up. An unknown non-zero value counts as "errors fixed" only when the volume isn't dirty.
- [The repair at restart can't be tested on a real Windows volume] → It uses Windows' own dirty-bit mechanism. The spike verified the mark on a VHDX, and the developer may check the boot repair manually.
- [ReFS can't be tested on this Windows edition] → Check is disabled for ReFS. Optimize failures go through the generic error mapping.
- [Media type is wrong or missing for some USB bridges] → Wording falls back to "the method that suits the drive". Windows still picks the method itself, so a wrong label never means a wrong action.
- [Testing on real disks] → Integration tests use VHD/VHDX only. Corruption is written into a detached fixed VHD file, never to a physical disk.

## Migration Plan

None. Existing operations behave as before: `ExecuteAsync` returns null for them.

## Open Questions

None. The spike settled them (D1–D3).
