# Proposal

## Why

WinParted shows only Windows' one-word health status (Healthy, Warning, Unhealthy). Users who want to know how worn their SSD is, how hot a drive runs or whether a disk has had uncorrected errors have to use a separate SMART tool. Windows already exposes these counters through the same Storage Management API (`MSFT_StorageReliabilityCounter`), so showing them fits WinParted's "what Windows supports" scope. It also builds on the media type added in volume-maintenance, and it only reads, so the risk is low.

## What Changes

- The disk's details panel gets **health details** under the existing Health row:
  - Temperature.
  - Estimated remaining life (SSDs that report wear), worded like Windows Settings.
  - Powered-on time.
  - Uncorrected read errors and uncorrected write errors.
- Only values the drive reports are shown. A drive that reports none (most USB sticks, card readers, virtual disks) shows "Not reported by this drive" rather than empty or made-up values.
- Health details are read when the disk's details are shown, not with every snapshot, because the call can be slow. While they are being read the panel says so. They are read again on Refresh.
- WinParted doesn't add its own verdict: Windows' health status stays the only judgement, and the details are shown as facts.
- Sample mode shows example health details for its disks.

## Capabilities

### New Capabilities
<!-- none -->

### Modified Capabilities
- `disk-inventory`: adds the requirements "Disk health details" (what the details panel shows) and "Reading health details" (when they are read, and what is shown while reading or after a failure).

## Impact

- **Core:** a new `DiskReliability` model with nullable values; Presenter rows and texts for the disk details; sample data.
- **Storage:** reads the disk's `MSFT_StorageReliabilityCounter` through its association with `MSFT_PhysicalDisk`, matched by disk number and serial number as media type is (volume-maintenance D5). Also stops showing Windows' media type for virtual disks: it always reports SSD there, which the existing "Media type unknown" scenario already rules out. A new on-demand `IStorageProvider` method (internal API change; implemented by the SMP provider, the sample provider and test fakes).
- **App:** loads the details asynchronously for the selected disk, caches them, and clears the cache on Refresh.
- **Docs:** design brief section 3.5 (Disk details), README features.
- A spike (run elevated by the developer) showed which counters an NVMe disk and a VHDX report and how long the read takes (`docs/spikes/smp-behavior.md`). On NVMe, Windows reports only temperature and wear.
- No changes to disk operations or protection.
