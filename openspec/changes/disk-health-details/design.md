# Design

## Context

- The disk details come from `Presenter.DiskDetails` (Core). It builds plain rows from the `Disk` model, which `SnapshotReader` fills in one pass over `MSFT_Disk`, `MSFT_Partition` and `MSFT_Volume`.
- Health today is `MSFT_Disk.HealthStatus` only. Media type comes from `MSFT_PhysicalDisk`, matched to the disk by `DeviceId` = disk number and the serial number (volume-maintenance D5).
- Snapshots are re-read often: after every operation, on device events, and when removable drives are polled every 2 seconds. Anything slow must stay out of them.
- The counters are an `MSFT_StorageReliabilityCounter` associated with the `MSFT_PhysicalDisk` (`MSFT_PhysicalDiskToStorageReliabilityCounter`). `MSFT_PhysicalDisk` has no `GetReliabilityCounter` method, and a direct query of the class returns nothing (spike, 2026-12-13).
- Reading them needs administrator rights: unelevated it fails with "access denied". WinParted runs elevated. Debug builds in sample mode don't, but they use sample data.
- One read takes 70 to 100 ms. An NVMe SSD reports only temperature and wear. A VHDX reports a placeholder object (zeros and nulls) and `MediaType = 4`.
- Slow, on-demand reads already exist: `GetSupportedSizeAsync` and `GetSupportedClusterSizesAsync` on `IStorageProvider`.

## Goals / Non-Goals

**Goals:**
- Show the counters Windows reports, honestly: no estimates, no gaps filled in.
- Never slow down the disk list, the layout or snapshot refreshes.

**Non-Goals:**
- WinParted's own warnings or thresholds (for example "remaining life below 10%"). Windows' health status stays the only verdict. Thresholds could come later as their own change.
- History or charts of the values, and live updating while the panel is open.
- Raw SMART attributes, vendor tools, or counters for drives behind RAID controllers or in Storage Spaces pools beyond what Windows reports.
- Health details in the disk list or the header chips.

## Decisions

### D1 Read on demand, per disk, outside the snapshot
`IStorageProvider.GetReliabilityAsync(DiskId, CancellationToken)` returns `DiskReliability?` (null = Windows returned no counter object). The app calls it when a disk's details are shown and caches the result per `DiskId` for the session. It clears the cache on manual Refresh and drops the entry when the disk disappears or reconnects.
- *Alternative:* read in `SnapshotReader`. Rejected because it would run on every 2-second removable poll and after every operation, and one read takes 70 to 100 ms per disk (spike).
- *Alternative:* re-read every time the disk is selected. Rejected because it costs more for no real gain: temperature changes slowly, and Refresh exists.

### D2 Model: every value nullable
`DiskReliability(int? TemperatureC, int? WearPercent, ulong? PowerOnHours, ulong? ReadErrorsUncorrected, ulong? WriteErrorsUncorrected)`.
- A property that is null maps to null.
- Temperature 0 maps to null: the VHDX reports 0, and a running drive is never at 0 °C.
- Wear maps to null unless the disk is an SSD on a bus other than Virtual. A VHDX reports `Wear = 0`, which can't be told apart from a new SSD, and wear means nothing for a hard drive.
- Rows are built only for values that aren't null. When all are null, the panel shows "Not reported by this drive".
- `TemperatureMax`, total (corrected) errors, latency and start/stop counts are read in the spike but not shown. Corrected errors are normal on hard drives and would only alarm users.

### D3 Wording
- Temperature: "41 °C".
- Estimated remaining life: `100 − Wear` as "97%". `Wear` is the drive's "percentage used" (NVMe Percentage Used), which Windows Settings' Disks & volumes shows as "Estimated remaining life". The spike's NVMe disk reports 0, so the exact match with Settings is still to be confirmed by hand (Risks).
- Powered on: "1,234 hours" (invariant-culture grouping as elsewhere; the app is English-only).
- Uncorrected read errors and Uncorrected write errors as counts.
- States: "Reading…", "Not reported by this drive" and "Couldn't be read".
- All texts go in `Texts.resx`.

### D4 Matching the physical disk
- Reuse the volume-maintenance D5 rule: `MSFT_PhysicalDisk.DeviceId` equals the disk number, and the serial numbers match when both are present.
- Then `EnumerateAssociatedInstances(physicalDisk, "MSFT_PhysicalDiskToStorageReliabilityCounter", "MSFT_StorageReliabilityCounter")`.
- If no physical disk or no counter object is found, the method returns null, and the panel shows "Not reported by this drive".

### D4a Media type of virtual disks
`SystemFacts.MediaTypeOf` returns `Unknown` for disks on the Virtual bus, because every VHDX reports `MediaType = 4` (spike). This makes the existing disk-inventory scenario "Media type unknown" (virtual disks) true on real hardware, not only in sample data.

### D5 Presentation stays in Core
`Presenter` gets the disk's reliability state (`Loading`, `Loaded(DiskReliability?)` or `Failed`) as an input and builds the rows, so every wording is unit tested. The App only triggers the load and re-renders the details when it completes. If the selection has moved on by then, the result is cached but nothing is re-rendered.

### D6 Failures
- Any `CimException` or timeout gives `Failed`, and the panel shows "Couldn't be read". It's logged, with no toast or dialog, because it doesn't block anything.
- The read has a timeout (10 s) so a hung drive can't leave "Reading…" forever.

### D7 Sample mode
- Disk 0 (NVMe SSD): every value.
- Disk 1 (SATA HDD): no wear, and 2 uncorrected read errors, to show the "no own verdict" rule.
- Disk 5 (SATA SSD): every value.
- USB, SD and virtual disks: nothing reported.
- Sample results arrive after a short delay so "Reading…" can be seen.

## Risks / Trade-offs

- [Drives report zeros instead of "unsupported"] → seen on the VHDX. Temperature 0 becomes null, and wear is shown only for real SSDs (D2). No USB stick was tested: its values follow the same rules, so the worst case is "Not reported".
- [The call is slow or spins up a sleeping hard drive] → it runs only on demand for the selected disk, never in polling. The spike measures how long it takes.
- [`Wear` semantics differ from Windows Settings] → the NVMe disk reports 0, which is consistent with a nearly new drive. The developer compares it with Settings › Disks & volumes before review (task 4.1).
- [Stale temperature while the panel stays open] → accepted; Refresh reads it again. Live updating is a non-goal.
- [Only one machine for the spike] → the absent-value behaviour is defined by the spec ("Not reported" or a missing row), so other hardware degrades safely.
