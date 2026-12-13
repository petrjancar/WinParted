# Tasks

## 1. Spike (developer runs it elevated)

- [x] 1.1 Add a read-only `reliability` command to the spike tool (`spikes/WinParted.Spikes`). For every physical disk, plus a temporary VHDX it creates and removes, it prints every `MSFT_StorageReliabilityCounter` property and the call's duration, and calls it twice to see whether the second call is faster. Verify the spike project builds and `spikes/README.md` describes the command and that it changes nothing except the temporary VHDX.
- [x] 1.2 Record the results in `docs/spikes/smp-behavior.md`:
  - which properties the NVMe disk, a USB stick (if available) and the VHDX report;
  - placeholder zeros;
  - what `Wear` means, compared with Settings › Disks & volumes;
  - call duration;
  - behaviour for an offline disk.
  Then update design D2/D3 if the results differ. Verify `openspec validate disk-health-details --strict` still passes.

## 2. Core

- [x] 2.1 Add `DiskReliability` (nullable values, D2), a reliability state (`Loading`, `Loaded`, `Failed`) and `IStorageProvider.GetReliabilityAsync`. Implement it in the sample provider (D7, with a short delay) and in the test fakes. Verify the solution builds with warnings as errors.
- [x] 2.2 Show the health detail rows in `Presenter.DiskDetails` from the state (D3, D5), with texts in `Texts.resx`. Verify with `PresenterTests` for each scenario of "Disk health details" and "Reading health details":
  - SSD with full counters;
  - hard drive without wear;
  - drive reports nothing;
  - still being read;
  - can't be read;
  - drive without media;
  - healthy with uncorrected errors.

## 3. Storage, App and docs

- [x] 3.1 Write the wording in `docs/design/mvp-features.md` section 3.5 (Disk details) first: rows, the three states, no own verdict. Verify every spec scenario with visible text maps to wording in the brief.
- [x] 3.2 Implement `GetReliabilityAsync` in `SmpStorageProvider`: match the physical disk and follow the association (D4), ignore the media type of virtual disks (D4a), apply the null mapping from the spike, use a 10 s timeout, and give `Failed` on errors (D6). Add a read-only integration test that reads the system disk and checks values are in plausible ranges or null (developer runs it elevated).
- [x] 3.3 App: load the details for the selected disk, cache them per disk, clear the cache on Refresh, and drop entries for removed or reconnected disks (D1). Re-render only when the result is for the still-selected disk. Verify in sample mode that "Reading…" is replaced by values, a USB disk shows "Not reported by this drive", and Refresh reads again.
- [x] 3.4 Update README Features (health details). Retake the README screenshots only if the selected-disk view they show changed (`pwsh docs/images/make-screenshots.ps1`). Verify the README describes the feature.

## 4. Verification

- [x] 4.1 Run the unit tests and the CI build (Release), and the integration tests in Terminal (Admin) (developer). Verify all pass, sample mode matches the brief for every sample disk, and the system disk's Estimated remaining life matches Settings › Disks & volumes.

## Workflow follow-up

- Archive the change after the pull request is merged.
