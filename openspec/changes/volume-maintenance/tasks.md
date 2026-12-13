# Tasks

## 1. Spike

- [x] 1.1 Add a `maintenance` command to `spikes/WinParted.Spikes` (VHDX only, same safety checks as `behavior`): on an NTFS VHDX run `Repair(Scan)` on a clean volume, then on one with corrupted metadata (raw writes to the detached VHDX file), then `Repair(SpotFix)`; run `Repair(OfflineScanAndFix)` on FAT32 and exFAT; run `SpotFix` while a file handle holds the volume open, and record whether Windows schedules the fix or fails (D1 fallback); record return values, `Output`, `ExtendedStatus` and progress callbacks in `docs/spikes/smp-behavior.md`; verify by running it in Terminal (Admin) (developer) and reading the recorded results
- [x] 1.2 In the same command (and a longer `maintenance-cancel` run), run `Optimize` with no flags on an NTFS and a ReFS VHDX and on FAT32/exFAT, record the method Windows picked, progress callbacks and the code for "can't optimize"; cancel `Optimize` and `Repair(Scan)` by disposing the CIM subscription and record how long it takes to stop and that the volume stays consistent (a `Repair(Scan)` afterwards finds no errors); read `MSFT_PhysicalDisk.MediaType` and `DeviceId` for the VHDX and the developer's disks (read only); verify the results are in `docs/spikes/smp-behavior.md` and D1–D3, D5 still hold (update design.md if not)

## 2. Core: model, availability and requests

- [x] 2.1 Add `MediaType` (`Unknown`, `Hdd`, `Ssd`) to `Disk`, show it in `Presenter.Disk` next to the bus type and give sample disks media types; verify `PresenterTests` for SSD, HDD and unknown (nothing shown)
- [x] 2.2 Add `ActionKind.CheckVolume`, `RepairVolume`, `OptimizeVolume`, `OpenInExplorer`, the "Maintenance" group in `Presenter.PartitionGroups` (Check, Optimize, Open in File Explorer) and the availability rules of D6, with new reason codes (`RefsSelfHealing`, `NoDriveLetter`, `OptimizeUnsupportedFileSystem`) and texts; verify `ActionAvailabilityTests`/`PreconditionTests` for every `Maintenance actions`, `Check for errors` (ReFS), `Optimize` (FAT32/exFAT) and `Open in File Explorer` availability scenario, including busy, read-only disk and BitLocker locked
- [x] 2.3 Add `CheckVolumeRequest`, `RepairVolumeRequest` (with an at-restart flag for volumes Windows can't lock), `OptimizeVolumeRequest`, `OperationOutput`/`CheckResult` with the result rule of D1 (`Output` and dirty bit) as a pure function, and `ExecuteAsync` returning `OperationOutput?`; update `SampleStorageProvider` and existing callers; verify unit tests for the result rule (0, 5, 13, unknown values, dirty or not, FAT) and that the solution builds with warnings as errors and existing tests pass
- [x] 2.4 Pass the output through `OperationRunner` into `OperationResult`; verify `OperationRunnerTests` for each check result and that existing operations still return no output
- [x] 2.5 Add dialog models (`CheckDialogModel` for NTFS and FAT/exFAT, `CheckFoundErrorsDialogModel`, `RepairDialogModel` incl. the restart variant, `OptimizeDialogModel` with wording by media type and virtual disk, "can't be stopped" for hard drives), progress texts, done messages, and error mapping for "can't optimize" (4, 43025 and others); verify `DialogModelTests` and `StorageErrorMapperTests` for each scenario with visible text in `Check for errors`, `Repair after a check`, `Optimize` and `Maintenance progress`

## 3. Storage and App

- [x] 3.1 Write the wording first in `docs/design/mvp-features.md`: actions table (3.6) with the Maintenance group, media type in the disk list (3.2), new dialogs (Check, Found errors, Repair, Repair at restart, Optimize), indeterminate progress, reasons and errors; verify every spec scenario with visible text maps to wording in the brief
- [x] 3.2 Read `MediaType` in `SnapshotReader` from `MSFT_PhysicalDisk` matched as in D5; verify a `ReadingTests` integration test that a VHDX gets `Unknown` and the reader doesn't fail when `MSFT_PhysicalDisk` returns nothing (developer, Terminal (Admin))
- [x] 3.3 Execute check (`Scan` on NTFS, `OfflineScanAndFix` on FAT), repair (`OfflineScanAndFix`, or `FSCTL_MARK_VOLUME_DIRTY` for volumes Windows can't lock) and optimize (no flags) in `SmpStorageProvider`, without forwarding percentages; verify `OperationTests` integration tests on VHD/VHDX: clean NTFS check, corrupted NTFS check (fixed online), dirty NTFS check then repair, FAT32/exFAT check, NTFS optimize, FAT32 optimize refused by availability, and the dirty mark on a VHDX (developer, Terminal (Admin))
- [x] 3.4 Add `Ui.OpenInExplorer(char)` (unelevated via `explorer.exe`, D7) and wire Open in File Explorer; verify in a Release build run elevated that the Explorer window runs without administrator rights (Task Manager, "Elevated" column), and in sample mode that it's enabled during another operation and disabled without a drive letter
- [x] 3.5 Wire the dialogs, the "Windows found errors" follow-up and indeterminate progress for maintenance with the brief's wording; verify in sample mode (sample provider simulating each check result) in light and dark: each dialog, Enter/Escape, and texts matching the brief
- [x] 3.6 Update README (Features: maintenance actions) and retake the README screenshots if the actions area of the selected volume changed (`pwsh docs/images/make-screenshots.ps1`); verify the README lists the new actions and the images show the current UI

## 4. Integration check

- [x] 4.1 Run the full unit test suite and the CI build, and the integration tests in Terminal (Admin) (developer); verify all pass and sample mode shows the Maintenance group for every volume type in the sample data with the expected enabled and disabled states

## Workflow follow-up

- Archive the change after the pull request is merged.
