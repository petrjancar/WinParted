# Proposal

## Why

WinParted can change partitions but can't help with the everyday care of a volume. To check a drive for errors, trim an SSD or just open the drive, users have to leave the app for Explorer's Properties, the Optimize Drives tool or `chkdsk` in a terminal. All three are things Windows supports through the same Storage Management API WinParted already uses, so they fit the app's "what Windows supports, safely" scope and give quick value at low risk.

## What Changes

- New partition action **Check for errors**: Windows checks the file system and reports the result. On NTFS the check runs while the volume stays usable and fixes simple errors right away. If errors remain that need the volume offline, the user can repair them, which takes the volume offline for the repair. On FAT32 and exFAT, check and repair happen in one step that takes the volume offline. If the volume can't be taken offline (the Windows volume, a volume with the pagefile), the repair is scheduled for the next restart. ReFS checks and repairs itself, so the action is disabled for it with a reason.
- New partition action **Optimize** for NTFS and ReFS volumes: Windows does what suits the drive: trim on SSDs and virtual disks, defragmentation on hard drives. The dialog says which one will happen. Windows can't stop a running check or optimization (spike), so the dialog says how long it may take and that it can't be stopped.
- New partition action **Open in File Explorer** for volumes with a drive letter. It's available while another operation runs, and Explorer opens without administrator rights.
- The actions area gets a **Maintenance** group with these actions.
- The disk list and details show the **media type** (SSD or HDD) when Windows reports it, because Optimize depends on it.

## Capabilities

### New Capabilities
- `volume-maintenance`: checking and repairing a volume's file system, optimizing it (trim or defragment), and opening a volume in File Explorer.

### Modified Capabilities
- `disk-inventory`: the disk list shows the media type (SSD or HDD) when Windows reports it.

## Impact

- **Core:** new `ActionKind` values and availability rules in `ActionAvailability`, a "Maintenance" group in `Presenter`, new request types, dialog models, a check result that operations can return, new reason codes, error mapping and texts in `Texts.resx`, `MediaType` on `Disk`, sample data for the new actions.
- **Storage:** `SmpStorageProvider` calls `MSFT_Volume.Repair` and `MSFT_Volume.Optimize`, marks a volume dirty (`FSCTL_MARK_VOLUME_DIRTY`) for a repair at restart, and reads the media type from `MSFT_PhysicalDisk`. `IStorageProvider.ExecuteAsync` can return a result (**internal API change**, no user-facing break).
- **App:** new dialogs in `DialogService`, opening Explorer through the existing unelevated `explorer.exe` route.
- **Docs:** README features, `docs/design/mvp-features.md` (actions table, new dialogs), README screenshots if the actions area changes visibly.
- **Tests:** unit tests for availability, dialogs and operation results; integration tests on VHDX for check, repair and optimize.
