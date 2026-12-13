## MODIFIED Requirements

### Requirement: Disk list
The system SHALL list every disk reported by Windows, showing for each its disk number, friendly name, total size, bus type (for example USB, NVMe, SATA, Virtual), media type (SSD or HDD, when Windows reports it), partition style (GPT, MBR or uninitialized), operational status and health status.

#### Scenario: Disks shown at startup
- **WHEN** the application starts on a computer with an internal NVMe disk and a USB stick
- **THEN** both disks are listed with number, name, size, bus type, partition style, status and health

#### Scenario: Uninitialized disk
- **WHEN** a disk has no partition table
- **THEN** it is listed with partition style "Not initialized"

#### Scenario: Unhealthy disk
- **WHEN** Windows reports a disk's health as Warning or Unhealthy
- **THEN** the disk is shown with a visible warning state and the reported health text

#### Scenario: Media type known
- **WHEN** Windows reports a disk as an SSD
- **THEN** the disk's details show "SSD" as its media type

#### Scenario: Media type unknown
- **WHEN** Windows doesn't report a disk's media type (for example some USB sticks and virtual disks)
- **THEN** no media type is shown for that disk, rather than a guess
